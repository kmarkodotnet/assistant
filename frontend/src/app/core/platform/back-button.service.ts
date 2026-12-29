import { Injectable, inject } from '@angular/core';
import { App } from '@capacitor/app';
import type { PluginListenerHandle } from '@capacitor/core';
import { PlatformService } from './platform.service';

/**
 * Android-port M3/M6 (08-android-port-terv-full.md, M6.1 előrehozva — lásd a kártya
 * záróriportját): a hardveres Vissza gomb `@capacitor/app` `backButton` eseménye.
 *
 * Kizárólag natívon aktiválódik (`PlatformService.isNative()` mögé zárva — M1 kötöttség:
 * platform-elágazás csakis itt). A Capacitor a `canGoBack` mezőt a WebView natív
 * history-jából számolja; mivel az Angular Router `pushState`-tel navigál, ez a WebView
 * history-t is bővíti, tehát `canGoBack` helyesen tükrözi, van-e hova visszalépni a
 * router-előzményekben.
 *
 * - Ha van router-history (`canGoBack === true`): `window.history.back()` — az Angular
 *   Router erre reagálva navigál vissza (`popstate`).
 * - A gyökéren (`canGoBack === false`): `App.minimizeApp()` — háttérbe küldi az appot
 *   megerősítés NÉLKÜL (NEM `App.exitApp()` — a kötöttség szerint "kilépés-megerősítés
 *   nélkül háttérbe", ami a szokásos Android-viselkedés a launcher-alkalmazásoknál).
 */
@Injectable({ providedIn: 'root' })
export class BackButtonService {
  private readonly platform = inject(PlatformService);
  private listenerHandle: PluginListenerHandle | undefined;

  /** App-indításkor hívandó (app.config.ts). Weben no-op. */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    this.listenerHandle = await App.addListener('backButton', ({ canGoBack }) => {
      this.handleBackButton(canGoBack);
    });
  }

  /** A döntési logika külön metódusban (unit-tesztelhető a natív plugin-esemény nélkül is). */
  handleBackButton(canGoBack: boolean): void {
    if (canGoBack) {
      window.history.back();
    } else {
      void App.minimizeApp();
    }
  }

  /** Teszt/cleanup segéd — a valós appéletciklusban nincs explicit hívó (a listener az
   * app teljes élettartamára szól). */
  async destroy(): Promise<void> {
    await this.listenerHandle?.remove();
    this.listenerHandle = undefined;
  }
}
