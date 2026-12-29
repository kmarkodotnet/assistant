import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { PlatformService } from './platform.service';

/**
 * M3 kártya ("Szerver címe" beállító képernyő) — a `/setup/server` route KIZÁRÓLAG
 * natívon érhető el (a kötöttség szerint a platform-elágazás a kódbázisban csakis a
 * `PlatformService`-en keresztül történhet). Weben a route-ra navigálva (pl. közvetlen
 * URL-beírással) a gyökérre irányít — a képernyő weben "nem létezik/nem érhető el".
 */
export const nativeOnlyGuard: CanActivateFn = () => {
  const platform = inject(PlatformService);
  const router = inject(Router);

  if (platform.isNative()) {
    return true;
  }

  return router.createUrlTree(['/']);
};
