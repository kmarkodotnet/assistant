import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { NativeSetupService } from './native-setup.service';

/**
 * M3.3 (08-android-port-terv-full.md) — natívon, ha még nincs beállított/felderített
 * family-os szerver base-URL, a felhasználót a "Szerver címe" beállító képernyőre
 * (`/setup/server`) irányítja, MIELŐTT a login/dashboard bármit hívna (a natív base-URL
 * nélkül minden API-hívás — a `GET /auth/config` is — a build-időben ismeretlen célra
 * menne).
 *
 * Weben (és natívon, ha a base-URL már ismert — pl. előző appindításból perzisztálva,
 * lásd `NativeSetupService.applyPersistedBaseUrl()`) nulla hatású: azonnal `true`.
 */
export const nativeSetupGuard: CanActivateFn = () => {
  const setup = inject(NativeSetupService);
  const router = inject(Router);

  if (setup.isConfigured()) {
    return true;
  }

  return router.createUrlTree(['/setup/server']);
};
