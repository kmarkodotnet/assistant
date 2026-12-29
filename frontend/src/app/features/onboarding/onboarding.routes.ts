import { Routes } from '@angular/router';

/** M3 — natív "Szerver címe" beállító képernyő (kézi URL + opcionális mDNS-keresés +
 * kapcsolat-ellenőrzés + mentés). A szülő route (`/setup/server`, app.routes.ts) a
 * `nativeOnlyGuard`-dal zárja ki a webet. */
export default [
  {
    path: '',
    loadComponent: () => import('./pages/first-run-wizard.page').then((m) => m.FirstRunWizardPage),
    title: 'Szerver címe — Family OS',
  },
] satisfies Routes;
