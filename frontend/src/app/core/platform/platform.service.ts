import { Injectable } from '@angular/core';
import { Capacitor } from '@capacitor/core';

/**
 * Egyetlen hely a web/natív platform-elágazásra (08-android-port-terv-full.md, M1.2).
 *
 * Kötöttség: platform-elágazás a kódbázisban KIZÁRÓLAG ezen a servicen keresztül
 * történhet (login, upload, back-gomb, base-URL — lásd a későbbi M2–M6 mérföldköveket).
 * Máshol tilos közvetlenül `Capacitor.isNativePlatform()`-ot hívni.
 */
@Injectable({ providedIn: 'root' })
export class PlatformService {
  private nativeBaseUrl = '';

  /** true, ha az app a natív (Android/Capacitor) shellben fut; false a webes böngészőben. */
  isNative(): boolean {
    return Capacitor.isNativePlatform();
  }

  /**
   * Az összes relatív API/hub-hívás (`/api/...`, `/hubs/...`, `/healthz`) elé illesztendő
   * alap-URL. FUTÁSIDEJŰ — szándékosan nem build-időben beégetett konstans, mert:
   * - Weben mindig üres string ('') — same-origin, a meglévő relatív URL-ek változatlanul
   *   mennek az nginx-en át (nulla web-regresszió).
   * - Natívon a családi szerver LAN-címe, amelyet a hálózat-felderítési flow (M3: mDNS/
   *   kézi IP/QR) állít be futásidőben `setNativeBaseUrl()`-lel — build-időben ez nem
   *   ismert, minden család más LAN-on van.
   *
   * Az X5 döntés (08-android-port-terv-full.md §5) szerint az abszolutizálást a
   * HTTP-interceptor-lánc VÉGÉN egy külön interceptor végzi (lásd `base-url.interceptor.ts`),
   * hogy a korábbi interceptorok (`withCredentialsInterceptor` stb.) még a relatív URL-en
   * futó prefix-ellenőrzéseket lássák.
   */
  getApiBaseUrl(): string {
    if (!this.isNative()) {
      return '';
    }
    return this.nativeBaseUrl;
  }

  /**
   * A natív base-URL futásidejű beállítása. Az M3 hálózat-felderítési flow hívja majd,
   * amint a szerver LAN-címe ismertté válik (mDNS-találat / kézi megadás / QR).
   * M1 scope-ban nincs hívó — a metódus és a rá épülő interceptor-huzalozás itt készül el,
   * a tényleges felderítő UI az M3 kártya feladata.
   */
  setNativeBaseUrl(url: string): void {
    this.nativeBaseUrl = url.replace(/\/+$/, '');
  }
}
