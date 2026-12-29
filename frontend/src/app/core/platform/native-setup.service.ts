import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '@capacitor/preferences';
import { PlatformService } from './platform.service';
import { NetworkDiscovery } from './network-discovery.plugin';

const STORAGE_KEY = 'familyos.native.baseUrl';

/** A "Kapcsolat ellenőrzése" gomb diagnosztikus eredménye (08-android-port-terv-full.md,
 * M3-kártya "Szerver címe képernyő" — pontos ok a felhasználónak, nem csak igen/nem). */
export type HealthCheckResult =
  | { kind: 'ok' }
  | { kind: 'not-ready' }
  | { kind: 'tls-error' }
  | { kind: 'unreachable' }
  | { kind: 'not-family-os' };

/**
 * Android-port M3.3 (08-android-port-terv-full.md) — a natív "Szerver címe" beállító
 * képernyő (`first-run-wizard.page.ts`) ezt a service-t hívja: opcionális mDNS-felderítés
 * → kézi URL-normalizálás → `checkHealth()` (diagnosztikus kapcsolat-teszt) → `commit()`
 * (a base-URL élesítése és perzisztálása).
 *
 * A base-URL-t KIZÁRÓLAG a `PlatformService.getApiBaseUrl()`/`setNativeBaseUrl()` páron
 * keresztül állítjuk (M1 kötöttség) — ez a service a választott URL-t a
 * `@capacitor/preferences`-ben tartja meg (NEM localStorage — a Preferences natívon a
 * SharedPreferences-re épül, megbízhatóbb, mint a WebView-saját localStorage-a, amit pl.
 * egy "App adatok törlése" simán kiürít), hogy a következő appindításkor a beállító
 * képernyő ne induljon újra feleslegesen.
 */
@Injectable({ providedIn: 'root' })
export class NativeSetupService {
  private readonly platform = inject(PlatformService);
  private readonly http = inject(HttpClient);

  /** true, ha natívon már van elmentett/aktív base-URL — a beállító képernyőnek nincs
   * dolga. Weben mindig true (a képernyő weben irreleváns, nincs mit beállítani). */
  isConfigured(): boolean {
    if (!this.platform.isNative()) {
      return true;
    }
    return !!this.platform.getApiBaseUrl();
  }

  /**
   * App-indításkor hívandó (app.config.ts APP_INITIALIZER, AWAIT-elve, MIELŐTT a router
   * route-olna): a korábban elmentett base-URL-t visszaírja a PlatformService-be. Weben
   * no-op.
   */
  async applyPersistedBaseUrl(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    const saved = await this.readPersisted();
    if (saved) {
      this.platform.setNativeBaseUrl(saved);
    }
  }

  private async readPersisted(): Promise<string | null> {
    try {
      const { value } = await Preferences.get({ key: STORAGE_KEY });
      return value;
    } catch {
      return null;
    }
  }

  /**
   * mDNS-felderítés a `_familyos._tcp` szolgáltatásra — a "Keresés a hálózaton" gomb
   * (opcionális, M3 kártya 2. pont) hívja. `null`-lal tér vissza (NEM dob), ha nincs
   * találat/timeout — ez normál, várt ág (AP-izoláció/mesh), a felhasználó kézzel adja meg
   * a címet.
   */
  async discoverViaMdns(timeoutMs = 8000): Promise<string | null> {
    if (!this.platform.isNative()) {
      return null;
    }
    try {
      const result = await NetworkDiscovery.discover({ timeoutMs });
      return this.buildCandidateUrl(result.host, result.port);
    } catch {
      return null;
    }
  }

  /** Egy `host[:port]` alakú kézi bevitelt (vagy már teljes URL-t) tesztelhető `https://`
   * bázis-URL-lé normalizál. Ha a felhasználó már `https://`-vel (vagy más sémával) írta
   * be, változatlanul hagyja (csak a záró perjelet vágja le). */
  buildCandidateUrl(host: string, port?: number): string {
    const trimmed = host.trim();
    if (/^[a-z][a-z0-9+.-]*:\/\//i.test(trimmed)) {
      return trimmed.replace(/\/+$/, '');
    }
    const portSuffix = port && port !== 443 ? `:${port}` : '';
    return `https://${trimmed}${portSuffix}`;
  }

  /**
   * A "Kapcsolat ellenőrzése" gomb logikája: a `GET <url>/healthz/ready` (anonim, backend
   * NEM módosítva) hívásával PONTOS okot ad, miért nem sikerült, nem csak igen/nem-et:
   * - 200 → `ok` (zöld pipa).
   * - 503 (a health-check Unhealthy-t jelez) → `not-ready`: válaszol, Family OS-nek tűnik,
   *   de nem áll készen (pl. DB-kapcsolat hiányzik).
   * - hálózati szintű hiba (status 0) a hibaüzenetben TLS/cert/SSL-utalással → `tls-error`.
   * - egyéb hálózati szintű hiba (status 0) → `unreachable` (nincs útvonal/timeout/DNS).
   * - bármilyen más HTTP-státusz (pl. 404 — egy router admin-oldala válaszolt erre a
   *   címre) → `not-family-os`.
   *
   * MEGJEGYZÉS: a `tls-error` ág heurisztikus — a böngésző/WebView biztonsági okból
   * jellemzően NEM ad vissza részletes hibaszöveget TLS-hibánál, a legtöbb esetben ez is
   * `status: 0`-val, generikus üzenettel fut be, tehát a gyakorlatban `unreachable`-ként
   * jelenhet meg akkor is, ha valójában a CA-tanúsítvány hiányzik az eszközről. A
   * felhasználói útmutató (docs/android/eszkozos-proba.md) ezért MINDKÉT ágnál említi a
   * CA-telepítést mint lehetséges okot.
   *
   * Abszolút URL-lel hívunk (a `baseUrlInterceptor`/`withCredentialsInterceptor` csak a
   * relatív `/api/`/`/healthz`-prefixre kapcsol — itt szándékosan nem, ez egy MÁSIK
   * (még nem élesített) kandidátus-URL tesztelése, nem a jelenleg aktív base-URL hívása).
   */
  async checkHealth(baseUrl: string): Promise<HealthCheckResult> {
    try {
      await firstValueFrom(this.http.get(`${baseUrl}/healthz/ready`, { responseType: 'text' }));
      return { kind: 'ok' };
    } catch (err) {
      return this.classifyError(err);
    }
  }

  private classifyError(err: unknown): HealthCheckResult {
    if (!(err instanceof HttpErrorResponse)) {
      return { kind: 'unreachable' };
    }
    if (err.status === 503) {
      return { kind: 'not-ready' };
    }
    if (err.status === 0) {
      const message = `${err.message ?? ''}`.toLowerCase();
      if (message.includes('cert') || message.includes('ssl') || message.includes('tls')) {
        return { kind: 'tls-error' };
      }
      return { kind: 'unreachable' };
    }
    // Válaszolt valaki (pl. 404), de nem a healthz/ready végpont várt alakjában.
    return { kind: 'not-family-os' };
  }

  /** A beállító képernyő záró lépése ("Mentés" gomb): a validált base-URL-t élesíti
   * (PlatformService) és a Preferences-be menti a következő appindításhoz. */
  async commit(baseUrl: string): Promise<void> {
    const normalized = baseUrl.replace(/\/+$/, '');
    this.platform.setNativeBaseUrl(normalized);
    try {
      await Preferences.set({ key: STORAGE_KEY, value: normalized });
    } catch {
      // A perzisztálás elbukhat (pl. korlátozott storage) — a base-URL az aktuális
      // futásban így is aktív, csak a következő appindításkor kell újra beállítani.
    }
  }
}
