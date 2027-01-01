import { Routes } from '@angular/router';

export default [
  {
    path: '',
    loadComponent: () => import('./pages/settings.page').then(m => m.SettingsPage),
    children: [
      { path: '', redirectTo: 'preferences', pathMatch: 'full' },
      {
        path: 'preferences',
        loadComponent: () => import('./pages/preferences.page').then(m => m.PreferencesPage),
        title: 'Személyes beállítások — Family OS',
      },
      {
        path: 'system',
        loadComponent: () => import('./pages/settings-system.page').then(m => m.SettingsSystemPage),
        title: 'Rendszer — Family OS',
      },
      {
        path: 'integrations',
        loadComponent: () => import('./pages/integrations.page').then(m => m.IntegrationsPage),
        title: 'Integrációk — Family OS',
      },
      {
        path: 'ai-providers',
        loadComponent: () => import('./pages/ai-providers-settings.page').then(m => m.AiProvidersSettingsPage),
        title: 'AI providerek — Family OS',
      },
      {
        path: 'backup',
        loadComponent: () => import('./pages/backup.page').then(m => m.BackupPage),
        title: 'Biztonsági mentések — Family OS',
      },
      {
        // M3.4 (08-android-port-terv-full.md): QR-onboarding az Android-app első-indítás
        // varázslójához (M3.3) — szerver-URL QR + CA/APK letöltési linkek.
        path: 'mobile',
        loadComponent: () => import('./pages/mobile-setup.page').then(m => m.MobileSetupPage),
        title: 'Mobil — Family OS',
      },
    ],
  },
] satisfies Routes;
