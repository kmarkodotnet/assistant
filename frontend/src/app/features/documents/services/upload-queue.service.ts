import { Injectable, inject, signal } from '@angular/core';
import { HttpEventType } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { filter } from 'rxjs/operators';
import { Preferences } from '@capacitor/preferences';
import { Filesystem, Directory } from '@capacitor/filesystem';
import { Network } from '@capacitor/network';
import type { PluginListenerHandle } from '@capacitor/core';
import { PlatformService } from '../../../core/platform/platform.service';
import { base64ToBlob, blobToBase64, computeSha256Hex } from '../../../shared/util/binary-codec';
import { DocumentsApiService } from './documents.api';
import type { AppError } from '../../../core/api/app-error.model';

const STORAGE_KEY = 'familyos.upload-queue.v1';
const CACHE_SUBDIR = 'upload-queue';

export interface QueuedUpload {
  id: string;
  fileName: string;
  mimeType: string;
  cachePath: string;
  idempotencyKey: string;
  sha256: string;
  queuedAt: string;
  attempts: number;
  lastError?: string;
}

function isConflictError(err: unknown): boolean {
  const code = (err as Partial<AppError> | undefined)?.code;
  return typeof code === 'string' && code.includes('conflict');
}

/**
 * Android-port M4.4 (08-android-port-terv-full.md, "M4-a" döntés) — feltöltési sor
 * offline/hálózat-hiányos esetre.
 *
 * **Döntés (A5):** a hosszú offline-retry duplikáció elleni VALÓDI védelme a szerver
 * `Sha256`-dedupja (`DuplicateDocumentChecker`) — az `Idempotency-Key` az
 * `IdempotencyMiddleware` `IMemoryCache`-ében él (per-process, órák múlva kiürül), tehát
 * az csak a RÖVID TÁVÚ (retry-vihar) védelem. Emiatt a 409 Conflict ("már feltöltve")
 * választ ez a service SIKERKÉNT kezeli, és kiveszi a sorból — NEM hibaként.
 *
 * A fájl tartalma a Capacitor Filesystem cache-ében (`Directory.Cache/upload-queue/…`)
 * él, a metaadatok (sha256, Idempotency-Key, próbálkozás-számláló) a Preferences-ben —
 * mindkettő túléli az app újraindítását, amíg a felhasználó törli a sorból vagy sikerül
 * a feltöltés.
 */
@Injectable({ providedIn: 'root' })
export class UploadQueueService {
  private readonly platform = inject(PlatformService);
  private readonly api = inject(DocumentsApiService);
  private networkHandle?: PluginListenerHandle;
  private draining = false;

  readonly queue = signal<QueuedUpload[]>([]);

  /** App-indításkor hívandó: betölti a korábban perzisztált sort, feliratkozik a
   * `networkStatusChange`-re (LAN-visszatéréskor automatikus retry), és rögtön
   * megpróbálja leüríteni a sort (ha már van hálózat). Weben no-op. */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    await this.loadPersisted();
    this.networkHandle = await Network.addListener('networkStatusChange', status => {
      if (status.connected) {
        void this.drainQueue();
      }
    });
    void this.drainQueue();
  }

  /** Egy sikertelen (hálózati) feltöltést sorol be — a hívó fél (`DocumentsFacade`)
   * akkor hívja, ha a `POST /api/v1/documents` hálózati szinten bukott (nem alkalmazás-
   * szintű hiba, pl. validáció vagy jogosultság — azt a felhasználónak AZONNAL jeleznünk
   * kell, nem sorba állítani). */
  async enqueue(file: File, idempotencyKey: string): Promise<void> {
    const sha256 = await computeSha256Hex(file);
    const base64 = await blobToBase64(file);
    const cachePath = `${CACHE_SUBDIR}/${idempotencyKey}-${file.name}`;
    await Filesystem.writeFile({
      path: cachePath,
      data: base64,
      directory: Directory.Cache,
      recursive: true,
    });
    const item: QueuedUpload = {
      id: idempotencyKey,
      fileName: file.name,
      mimeType: file.type || 'application/octet-stream',
      cachePath,
      idempotencyKey,
      sha256,
      queuedAt: new Date().toISOString(),
      attempts: 0,
    };
    this.queue.update(q => [...q, item]);
    await this.persist();
  }

  /** A sor-UI "Törlés" gombja hívja — a felhasználó szándékosan elveti a feltöltést. */
  async removeFromQueue(id: string): Promise<void> {
    const item = this.queue().find(q => q.id === id);
    this.queue.update(q => q.filter(x => x.id !== id));
    await this.persist();
    if (item) {
      try {
        await Filesystem.deleteFile({ path: item.cachePath, directory: Directory.Cache });
      } catch {
        // Best-effort — egy árva cache-fájl nem akadályozza a működést.
      }
    }
  }

  /** Végigmegy a sor összes elemén és megpróbálja újraküldeni. Párhuzamos hívás ellen
   * védett (`draining` flag) — a `networkStatusChange` és az `init()` is hívhatja egy
   * időben. */
  async drainQueue(): Promise<void> {
    if (this.draining || !this.platform.isNative()) {
      return;
    }
    this.draining = true;
    try {
      for (const item of [...this.queue()]) {
        await this.retryOne(item);
      }
    } finally {
      this.draining = false;
    }
  }

  private async retryOne(item: QueuedUpload): Promise<void> {
    try {
      const { data } = await Filesystem.readFile({ path: item.cachePath, directory: Directory.Cache });
      if (typeof data !== 'string') {
        return;
      }
      const blob = base64ToBlob(data, item.mimeType);
      const formData = new FormData();
      formData.append('file', blob, item.fileName);
      await firstValueFrom(
        this.api.upload(formData, item.idempotencyKey).pipe(filter(e => e.type === HttpEventType.Response))
      );
      await this.removeFromQueue(item.id);
    } catch (err) {
      // Döntés (A5/M4.4): a 409 Conflict ("már feltöltve" — szerver Sha256-dedup)
      // SIKERKÉNT kezelendő, kikerül a sorból. Minden más hiba (még offline is) a sorban
      // marad, a próbálkozás-számláló nő — a következő `networkStatusChange`/app-indítás
      // újra megpróbálja.
      if (isConflictError(err)) {
        await this.removeFromQueue(item.id);
        return;
      }
      this.queue.update(q =>
        q.map(x => (x.id === item.id ? { ...x, attempts: x.attempts + 1, lastError: this.describeError(err) } : x))
      );
      await this.persist();
    }
  }

  private describeError(err: unknown): string {
    const message = (err as Partial<AppError> | undefined)?.message;
    return message ?? 'Ismeretlen hiba a feltöltési sorban.';
  }

  private async persist(): Promise<void> {
    try {
      await Preferences.set({ key: STORAGE_KEY, value: JSON.stringify(this.queue()) });
    } catch {
      // Best-effort — a sor az aktuális futásban így is helyes marad, csak a következő
      // appindításkor veszhet el (ritka, korlátozott storage esetén).
    }
  }

  private async loadPersisted(): Promise<void> {
    try {
      const { value } = await Preferences.get({ key: STORAGE_KEY });
      this.queue.set(value ? (JSON.parse(value) as QueuedUpload[]) : []);
    } catch {
      this.queue.set([]);
    }
  }
}
