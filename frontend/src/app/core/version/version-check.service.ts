import { Injectable, inject, signal, computed } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { App } from '@capacitor/app';
import type { PluginListenerHandle } from '@capacitor/core';
import { PlatformService } from '../platform/platform.service';
import { SystemVersionApiService } from './system-version.api';
import { isUpdateAvailable } from './version-compare.util';
// resolveJsonModule (tsconfig.json) — a gradle-verziózás (M8.1, app/build.gradle) ugyanebből
// a package.json-ból olvassa a versionName-et, tehát a két oldal nem térhet el egymástól.
import { version as APP_VERSION } from '../../../../package.json';

/**
 * Android-port M8.3 (08-android-port-terv-full.md) — app-oldali verzió-banner. A
 * `GET /api/v1/system/version` MÁR LÉTEZIK és auth-ot igényel (Program.cs,
 * `RequireAuthenticated`) — ez a service CSAK fogyasztja, nem implementálja újra.
 *
 * **"Auth után" döntés:** az `init()`-et NEM az `app.config.ts` `provideAppInitializer`-
 * ei közül hívjuk (ott az app még a login/szerver-beállító képernyőn is lehet, ahol egy
 * 401 felesleges zajt okozna), hanem a `ShellComponent.ngOnInit()`-ből, a
 * `HeartbeatService.start()` mintájára (lásd ott a megjegyzést) — a Shell KIZÁRÓLAG a
 * bejelentkezett nézet mögött mountolódik, tehát a hívás ténylegesen "auth után" történik.
 *
 * Weben a `PlatformService.isNative()` mögött minden metódus no-op — nulla
 * web-regresszió, a 09-es disztribúciós terv (docs/android/README.md M8 szakasz)
 * szerint a banner KIZÁRÓLAG natívon jelenik meg.
 */
@Injectable({ providedIn: 'root' })
export class VersionCheckService {
  private readonly platform = inject(PlatformService);
  private readonly api = inject(SystemVersionApiService);

  /** A natív app saját verziója (build-időben a `frontend/package.json`-ból
   * beolvasva — lásd a fájl tetején az importot). Commit-embedding (build-időben
   * beégetett git SHA) NEM készült ebben a kártyában: nincs hozzá meglévő build-lépés
   * (sem az Angular, sem a Capacitor build nem ír ilyet), egy újat bevezetni túlmutatna
   * az M8.3 minimális scope-ján — a verzió-összevetés ezért kizárólag a `version` mezőt
   * nézi, a backend válaszának `commit` mezőjét figyelmen kívül hagyja. */
  readonly appVersion: string = APP_VERSION;

  readonly latestServerVersion = signal<string | null>(null);
  readonly updateAvailable = signal(false);
  private readonly dismissedSignal = signal(false);

  /** A banner csak akkor látszik, ha van (nem elutasított) eltérés ÉS natívon vagyunk
   * — utóbbi automatikusan teljesül, mert weben `updateAvailable` sosem vált true-ra
   * (a `check()` soha nem fut le). */
  readonly visible = computed(() => this.updateAvailable() && !this.dismissedSignal());

  private appStateHandle: PluginListenerHandle | undefined;
  private started = false;

  /** `ShellComponent.ngOnInit()`-ből hívandó. Idempotens — ha már elindult, no-op (a
   * Shell gyakorlatilag egyszer mountolódik egy bejelentkezett munkamenet alatt, de
   * duplikált listener-regisztrációt mindenképp el kell kerülni). Weben no-op. */
  async init(): Promise<void> {
    if (!this.platform.isNative() || this.started) {
      return;
    }
    this.started = true;
    void this.check();
    this.appStateHandle = await App.addListener('appStateChange', ({ isActive }) => {
      if (isActive) {
        void this.check();
      }
    });
  }

  /** Teszt/cleanup segéd — a valós appéletciklusban nincs explicit hívó. */
  async destroy(): Promise<void> {
    await this.appStateHandle?.remove();
    this.appStateHandle = undefined;
    this.started = false;
  }

  /** A felhasználó bezárta a bannert — a jelenlegi szerver-verzióra nem mutatjuk újra,
   * de egy ÚJABB eltérésnél (lásd `check()`) automatikusan visszaáll. */
  dismiss(): void {
    this.dismissedSignal.set(true);
  }

  /** Unit-tesztelhető döntési logika — közvetlenül is hívható, nem kell rá a natív
   * `appStateChange` eseményre várni. */
  async check(): Promise<void> {
    let resp;
    try {
      resp = await firstValueFrom(this.api.getVersion());
    } catch {
      // Csendes hiba — best-effort, nem blokkolhatja az appot. Egy 401 esetén a
      // `httpErrorInterceptor` már úgyis a login-ra navigált, ahol ez a banner nem
      // releváns; egy átmeneti hálózati hiba pedig a KORÁBBI ismert állapotot tartja meg.
      return;
    }

    const serverVersion = resp.version ?? null;
    const isNewVersion = serverVersion !== this.latestServerVersion();
    this.latestServerVersion.set(serverVersion);
    this.updateAvailable.set(isUpdateAvailable(this.appVersion, serverVersion));

    if (isNewVersion) {
      // Egy ÚJ eltérés (pl. időközben tovább frissült a szerver) felülírja a korábbi
      // elutasítást — a felhasználó ne maradjon le egy újabb kiadásról csak azért, mert
      // egy RÉGEBBI verzió bannerjét már bezárta.
      this.dismissedSignal.set(false);
    }
  }
}
