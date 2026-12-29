import { Injectable, inject } from '@angular/core';
import { StatusBar, Style } from '@capacitor/status-bar';
import { PlatformService } from './platform.service';

/**
 * Android-port M6.2 (08-android-port-terv-full.md): a natív státuszsor (status bar) színét
 * a webes témához (`styles/theme.css` --color-bg) igazítja.
 *
 * Kizárólag natívon aktiválódik (`PlatformService.isNative()` mögé zárva — M1 kötöttség:
 * platform-elágazás csakis szerviz mögött). Weben a `@capacitor/status-bar` hívásai no-op-ok
 * lennének a Capacitor web-shimje miatt is, de itt explicit `isNative()`-ellenőrzéssel zárjuk
 * ki — konzisztensen a `BackButtonService`-szel.
 *
 * A téma `darkMode: 'media'` (tailwind.config.ts) — tehát KIZÁRÓLAG az OS-beállítás dönt,
 * nincs manuális téma-váltó a UI-ban. A `prefers-color-scheme` változását figyeljük, hogy a
 * státuszsor szinkronban maradjon, ha a felhasználó app-futás közben vált rendszer-témát.
 *
 * `capacitor.config.ts`-hez NEM nyúlunk (tiltott fájl ebben a kártyában) — a plugin ennek
 * konfigurálása NÉLKÜL is működik: targetSdk 35 (Android 15) miatt a `overlaysWebView`
 * mindig true-ra kényszerül (a plugin dokumentációja szerint), tehát a `setBackgroundColor`
 * vizuálisan nem fest (a WebView a sajat háttere "látszik át" a rendszersávon) — a tényleges
 * illeszkedést a shell `env(safe-area-inset-top/bottom)` paddingjei adják (navbar/bottom-nav,
 * lásd M6.2 1-2. pont), amik ugyanazt a `--color-bg`-t festik ki a kivágás alá/fölé. A
 * `setBackgroundColor` hívás changatlanul megmarad (ártalmatlan, jövőbiztos, ha valaki
 * mégis kikapcsolja az edge-to-edge-et) — de a ténylegesen MINDIG ható hívás a `setStyle`,
 * ami a rendszer-ikonok (óra, akkumulátor) sötét/világos színét állítja a háttérhez illő
 * kontraszthoz.
 */
@Injectable({ providedIn: 'root' })
export class StatusBarService {
  private readonly platform = inject(PlatformService);

  /** App-indításkor hívandó (app.config.ts). Weben no-op. */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    await this.applyForColorScheme(this.prefersDark());
    this.watchColorSchemeChanges();
  }

  /** A döntési logika külön metódusban (unit-tesztelhető natív plugin nélkül is). */
  async applyForColorScheme(isDark: boolean): Promise<void> {
    // theme.css: light --color-bg: #ffffff (sötét szöveg -> Style.Light); dark --color-bg:
    // #111827 (világos szöveg -> Style.Dark).
    await StatusBar.setBackgroundColor({ color: isDark ? '#111827' : '#ffffff' });
    await StatusBar.setStyle({ style: isDark ? Style.Dark : Style.Light });
  }

  private prefersDark(): boolean {
    return typeof window !== 'undefined' && !!window.matchMedia
      ? window.matchMedia('(prefers-color-scheme: dark)').matches
      : false;
  }

  private watchColorSchemeChanges(): void {
    if (typeof window === 'undefined' || !window.matchMedia) {
      return;
    }
    const media = window.matchMedia('(prefers-color-scheme: dark)');
    media.addEventListener('change', (e) => {
      void this.applyForColorScheme(e.matches);
    });
  }
}
