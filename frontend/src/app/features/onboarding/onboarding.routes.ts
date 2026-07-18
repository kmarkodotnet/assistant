import { Routes } from '@angular/router';

/** M3.3 — natív első-indítás varázsló (mDNS → kézi IP → QR). Csak natívon aktiválódik
 * (a `nativeSetupGuard` weben mindig `true`-t ad, ide sosem navigál). */
export default [
  {
    path: '',
    loadComponent: () => import('./pages/first-run-wizard.page').then((m) => m.FirstRunWizardPage),
    title: 'Szerver keresése — Family OS',
  },
] satisfies Routes;
