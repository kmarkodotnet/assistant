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

/**
 * SÚLYOS #6 (code review 2027-01-01) — retry-vihar-védelem: exponenciális backoff
 * (30 s, 1, 5, 15, 60 perc), az N. hibás próbálkozás után ennyit vár a sor, mielőtt
 * újra megpróbálná. Az 5. hiba után az elem `failed` állapotba kerül, és leáll az
 * automatikus retry (a felhasználó dönt: "Újra" / "Törlés").
 */
const BACKOFF_SCHEDULE_MS = [30_000, 60_000, 5 * 60_000, 15 * 60_000, 60 * 60_000] as const;
const MAX_ATTEMPTS = BACKOFF_SCHEDULE_MS.length;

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
  /** `queued`: várakozik/retry-zik automatikusan. `failed`: elérte a MAX_ATTEMPTS-et,
   * az automatikus retry leállt — a UI "Sikertelen — Újra / Törlés"-t mutat. */
  status: 'queued' | 'failed';
  /** Epoch ms — `drainQueue()` ennél korábban kihagyja az elemet (exponenciális
   * backoff). `undefined` = azonnal próbálható (még nem volt hibás kísérlet, vagy a
   * felhasználó kézzel indított egy "Újra"-t). (`| undefined` expliciten is kiírva —
   * `exactOptionalPropertyTypes: true` a tsconfigban.) */
  nextRetryAt?: number | undefined;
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
   * megpróbálja leüríteni a sort (ha már van hálózat). Weben no-op.
   *
   * SÚLYOS #6 (code review 2027-01-01): a `networkStatusChange`-re induló retry
   * SZÁNDÉKOSAN figyelmen kívül hagyja a backoff-időzítőt (`respectBackoff: false`)
   * — a hálózat VISSZATÉRÉSE önmagában egy új, érvényes indok az azonnali próbára,
   * a korábbi backoff a "még mindig nincs net" feltételezésen alapult. A `failed`
   * elemeket ez is kihagyja (lásd `drainQueue`). */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    await this.loadPersisted();
    this.networkHandle = await Network.addListener('networkStatusChange', status => {
      if (status.connected) {
        void this.drainQueue({ respectBackoff: false });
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
    // BLOKKOLÓ #3 (code review 2027-01-01): a cache-fájlnév MINDIG a generált (uuid)
    // `idempotencyKey`, SOHA nem a felhasználó által adott `file.name` — az korábban
    // szanitizálás nélkül került a Filesystem-útvonalba (ugyanaz a path-traversal
    // hibaosztály, mint a Kotlin-oldali ShareIntentPlugin.kt-ben). Az eredeti fájlnév
    // csak metaadatként (`fileName`) él tovább, sosem kerül fájlrendszer-útvonalba.
    const cachePath = `${CACHE_SUBDIR}/${idempotencyKey}`;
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
      status: 'queued',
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
   * időben.
   *
   * SÚLYOS #6 (code review 2027-01-01): KIHAGYJA a `failed` állapotú elemeket
   * (azokat a felhasználónak kell kézzel újraindítania [retryNow]-val). Alapból
   * (`respectBackoff: true`, pl. app-indításkor) az exponenciális backoff alatt álló
   * elemeket (`nextRetryAt` a jövőben van) is kihagyja; `respectBackoff: false`-szal
   * (hálózat-visszatéréskor, lásd [init]) a backoff-időzítőt figyelmen kívül hagyja. */
  async drainQueue(opts: { respectBackoff?: boolean } = {}): Promise<void> {
    if (this.draining || !this.platform.isNative()) {
      return;
    }
    const respectBackoff = opts.respectBackoff ?? true;
    this.draining = true;
    try {
      const now = Date.now();
      for (const item of [...this.queue()]) {
        if (item.status === 'failed') {
          continue;
        }
        if (respectBackoff && item.nextRetryAt !== undefined && item.nextRetryAt > now) {
          continue;
        }
        await this.retryOne(item);
      }
    } finally {
      this.draining = false;
    }
  }

  /** A sor-UI "Újra" gombja hívja egy `failed` elemen — visszaállítja `queued`-re és
   * törli a backoff-időzítőt, majd azonnal megpróbálja. A próbálkozás-számlálót
   * szándékosan NEM nullázza (a `lastError`/`attempts` történeti infó marad, amíg
   * sikerül vagy a felhasználó törli). */
  async retryNow(id: string): Promise<void> {
    this.queue.update(q =>
      q.map(x => (x.id === id ? { ...x, status: 'queued' as const, nextRetryAt: undefined } : x))
    );
    await this.persist();
    await this.drainQueue();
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
      // SIKERKÉNT kezelendő, kikerül a sorból.
      if (isConflictError(err)) {
        await this.removeFromQueue(item.id);
        return;
      }
      // SÚLYOS #6 (code review 2027-01-01): minden más hiba (még offline is) a sorban
      // marad, a próbálkozás-számláló nő, és exponenciális backoffot kap (30 s, 1, 5,
      // 15, 60 perc) — a `drainQueue()` csak a `nextRetryAt` letelte után próbálja
      // újra. MAX_ATTEMPTS (5) elérésekor az elem `failed`-re vált, az automatikus
      // retry leáll (egy nem-újrapróbálható 4xx — 400/413/415 — máskülönben ÖRÖKRE a
      // sorban maradt volna, minden hálózatváltásnál/appindításnál újraküldve).
      const attempts = item.attempts + 1;
      const hasFailed = attempts >= MAX_ATTEMPTS;
      const backoffMs = BACKOFF_SCHEDULE_MS[Math.min(attempts - 1, BACKOFF_SCHEDULE_MS.length - 1)]!;
      this.queue.update(q =>
        q.map(x =>
          x.id === item.id
            ? {
                ...x,
                attempts,
                lastError: this.describeError(err),
                status: hasFailed ? ('failed' as const) : ('queued' as const),
                nextRetryAt: hasFailed ? undefined : Date.now() + backoffMs,
              }
            : x
        )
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
      const parsed = value ? (JSON.parse(value) as Partial<QueuedUpload>[]) : [];
      // Visszafelé kompatibilitás: egy a SÚLYOS #6 javítás ELŐTT perzisztált sornak
      // nincs `status` mezője — azt `queued`-ként kezeljük (a korábbi viselkedésnek
      // megfelelően megpróbáljuk újraküldeni).
      this.queue.set(parsed.map(item => ({ ...item, status: item.status ?? 'queued' }) as QueuedUpload));
    } catch {
      this.queue.set([]);
    }
  }
}
