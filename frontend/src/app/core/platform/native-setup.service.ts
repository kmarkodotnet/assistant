import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { PlatformService } from './platform.service';
import { NetworkDiscovery } from './network-discovery.plugin';

const STORAGE_KEY = 'familyos.native.baseUrl';

/**
 * Android-port M3.3 (08-android-port-terv-full.md) — a natív első-indítás varázsló
 * (`first-run-wizard.page.ts`) teljes fallback-láncát ez a service szolgálja ki:
 * mDNS-felderítés → az NSD IP-jére csatlakozás → kézi IP-megadás → QR. A varázsló
 * MINDEGYIK lépése ide vezet vissza egy `testConnection()` hívással, és a siker esetén
 * `commit()`-tel zárja le a lépést.
 *
 * A base-URL-t KIZÁRÓLAG a `PlatformService.getApiBaseUrl()`/`setNativeBaseUrl()` páron
 * keresztül állítjuk (M1 kötöttség) — ez a service csak localStorage-ban tartja meg a
 * választott URL-t, hogy a következő appindításkor a varázsló ne induljon újra feleslegesen.
 */
@Injectable({ providedIn: 'root' })
export class NativeSetupService {
  private readonly platform = inject(PlatformService);
  private readonly http = inject(HttpClient);

  /** true, ha natívon már van elmentett/aktív base-URL — a varázslónak nincs dolga.
   * Weben mindig true (a varázsló weben irreleváns, nincs mit felderíteni). */
  isConfigured(): boolean {
    if (!this.platform.isNative()) {
      return true;
    }
    return !!this.platform.getApiBaseUrl();
  }

  /** App-indításkor hívandó (app.config.ts APP_INITIALIZER): a korábban elmentett
   * base-URL-t visszaírja a PlatformService-be, mielőtt a router route-olna. */
  applyPersistedBaseUrl(): void {
    if (!this.platform.isNative()) {
      return;
    }
    const saved = this.readPersisted();
    if (saved) {
      this.platform.setNativeBaseUrl(saved);
    }
  }

  private readPersisted(): string | null {
    try {
      return localStorage.getItem(STORAGE_KEY);
    } catch {
      return null;
    }
  }

  /**
   * mDNS-felderítés a `_familyos._tcp` szolgáltatásra (M3.3, 1. lépés). `null`-lal tér
   * vissza (NEM dob), ha nincs találat/timeout — ez a fallback-lánc normál, várt ága
   * (AP-izoláció/mesh), a hívó a kézi IP-megadásra lép.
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

  /** Egy `host[:port]` alakú kézi bevitelt (vagy IP-t) tesztelhető `https://` bázis-URL-lé
   * alakít. Ha a felhasználó már `https://`-vel írta be, változatlanul hagyja. */
  buildCandidateUrl(host: string, port?: number): string {
    const trimmed = host.trim();
    if (/^[a-z][a-z0-9+.-]*:\/\//i.test(trimmed)) {
      return trimmed.replace(/\/+$/, '');
    }
    const portSuffix = port && port !== 443 ? `:${port}` : '';
    return `https://${trimmed}${portSuffix}`;
  }

  /**
   * A `GET /api/v1/system/heartbeat` (anonim, backend NEM módosítva — A7/olvasás-only)
   * hívásával ellenőrzi, hogy a kandidátus URL éles family-os szervert szolgál-e ki.
   * Abszolút URL-lel hívunk (a `baseUrlInterceptor`/`withCredentialsInterceptor` csak a
   * relatív `/api/`-prefixre kapcsol — itt szándékosan nem, a heartbeat anonim végpont).
   */
  async testConnection(baseUrl: string): Promise<boolean> {
    try {
      await firstValueFrom(this.http.get(`${baseUrl}/api/v1/system/heartbeat`));
      return true;
    } catch {
      return false;
    }
  }

  /** A varázsló záró lépése: a validált base-URL-t élesíti (PlatformService) és
   * localStorage-ba menti a következő appindításhoz. */
  commit(baseUrl: string): void {
    const normalized = baseUrl.replace(/\/+$/, '');
    this.platform.setNativeBaseUrl(normalized);
    try {
      localStorage.setItem(STORAGE_KEY, normalized);
    } catch {
      // A perzisztálás elbukhat (pl. korlátozott storage) — a base-URL az aktuális
      // futásban így is aktív, csak a következő appindításkor kell újra a varázsló.
    }
  }
}
