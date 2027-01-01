import { Injectable, inject, signal } from '@angular/core';
import { App } from '@capacitor/app';
import type { PluginListenerHandle } from '@capacitor/core';
import { Filesystem } from '@capacitor/filesystem';
import { base64ToBlob } from '../../shared/util/binary-codec';
import { PlatformService } from './platform.service';
import { ShareIntent, type PendingShareFile } from './share-intent.plugin';

/**
 * Android-port M4.2 (08-android-port-terv-full.md) — a natív share-target (SEND/
 * SEND_MULTIPLE) által átadott fájlokat teszi elérhetővé az Angular-rétegnek.
 *
 * Folyamat: `init()` app-indításkor ÉS minden `resume`-nál (a `@capacitor/app`
 * `resume` eseményén) lekérdezi a `ShareIntentPlugin`-t; a talált fájlokat `File`-lá
 * alakítja és a `pendingFiles` signalba teszi. A `document-upload.page.ts`
 * (`AppComponent`-en keresztül navigálva ide) a `consume()`-mal veszi át őket — a
 * felhasználó itt erősíti meg a feltöltést (NEM automatikus).
 *
 * Weben minden metódus no-op (a `@capacitor/app`/`@capacitor/filesystem`/
 * `ShareIntentPlugin` natív implementációja nincs jelen) — nulla web-regresszió.
 */
@Injectable({ providedIn: 'root' })
export class ShareIntentService {
  private readonly platform = inject(PlatformService);
  private resumeHandle: PluginListenerHandle | undefined;

  readonly pendingFiles = signal<File[]>([]);

  /** `provideAppInitializer`-ből hívandó (app.config.ts) — egyszeri lekérdezés indításkor
   * + feliratkozás a `resume` eseményre, hogy háttérből visszatérve (pl. a felhasználó
   * megosztott egy fájlt, amíg az app háttérben volt) is frissüljön a lista. */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    await this.refresh();
    this.resumeHandle = await App.addListener('resume', () => {
      void this.refresh();
    });
  }

  /** Lekérdezi a natív pluginból a várakozó megosztásokat, `File`-lá alakítja, a
   * signalhoz fűzi, majd kiüríti a natív oldali várólistát (`clear()`). Best-effort —
   * egy sikertelen beolvasás nem dob, csak kimarad a listából. */
  async refresh(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    try {
      const { files } = await ShareIntent.getPendingShares();
      if (!files.length) {
        return;
      }
      const loaded = await Promise.all(files.map(f => this.toFile(f)));
      const ready = loaded.filter((f): f is File => f !== null);
      if (ready.length) {
        this.pendingFiles.update(current => [...current, ...ready]);
      }
      await ShareIntent.clear();
    } catch {
      // Best-effort — a megosztás-előtöltés hiánya nem akadályozza a normál feltöltést.
    }
  }

  /** A felhasználó döntése (megerősítés/elvetés) után hívandó — kiüríti a signalt, hogy
   * az `AppComponent` navigáció-effektje ne induljon újra ugyanazokkal a fájlokkal. */
  consume(): File[] {
    const files = this.pendingFiles();
    this.pendingFiles.set([]);
    return files;
  }

  private async toFile(meta: PendingShareFile): Promise<File | null> {
    try {
      // Encoding nélküli Filesystem.readFile natívon mindig base64 stringet ad vissza
      // bináris tartalomra (a Blob-ág csak webes Capacitor-mock/teszt esetén fordulhat
      // elő — itt nincs rá hívó, mert ez a service csak natívon fut, `init()`/`refresh()`
      // a `PlatformService.isNative()` mögé zárja).
      const { data } = await Filesystem.readFile({ path: meta.path });
      if (typeof data !== 'string') {
        return null;
      }
      const blob = base64ToBlob(data, meta.mimeType);
      return new File([blob], meta.name, { type: meta.mimeType });
    } catch {
      return null;
    }
  }

  /** Tesztekhez / a plugin-listener leállításához (komponens-destroy nem jellemző app-root
   * szinten, de a teljesség kedvéért elérhető). */
  async dispose(): Promise<void> {
    await this.resumeHandle?.remove();
    this.resumeHandle = undefined;
  }
}
