import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { roleGuard } from './core/auth/role.guard';
import { nativeSetupGuard } from './core/platform/native-setup.guard';
import { nativeOnlyGuard } from './core/platform/native-only.guard';

export const APP_ROUTES: Routes = [
  {
    // M3.3: natívon, ha a szerver base-URL-je még nincs felderítve/beállítva, a
    // "Szerver címe" beállító képernyő ide viszi — a `qa-stream`/dashboard/login mind egy
    // ismert LAN-cím nélkül próbálna hívni. A `nativeOnlyGuard` weben (pl. közvetlen
    // URL-beírásra) a gyökérre irányít — ez a képernyő weben nem létezik/nem érhető el.
    path: 'setup/server',
    canActivate: [nativeOnlyGuard],
    loadChildren: () => import('./features/onboarding/onboarding.routes'),
  },
  {
    path: 'login',
    canActivate: [nativeSetupGuard],
    loadComponent: () => import('./features/auth/login.page').then(m => m.LoginPage),
    title: 'Bejelentkezés — Family OS',
  },
  {
    path: '',
    canActivate: [nativeSetupGuard, authGuard],
    loadComponent: () => import('./layout/shell.component').then(m => m.ShellComponent),
    children: [
      { path: '',           loadChildren: () => import('./features/dashboard/dashboard.routes') },
      { path: 'dashboard',  redirectTo: '', pathMatch: 'full' }, // explicit target for DailyDigest ActionUrl (contract §4.4); avoids relying on the '**' catch-all
      { path: 'documents',  loadChildren: () => import('./features/documents/documents.routes') },
      { path: 'notes',      loadChildren: () => import('./features/notes/notes.routes') },
      { path: 'search',     loadChildren: () => import('./features/search/search.routes') },
      { path: 'tasks',      loadChildren: () => import('./features/tasks/tasks.routes') },
      { path: 'deadlines',  loadChildren: () => import('./features/deadlines/deadlines.routes') },
      { path: 'reminders',  loadChildren: () => import('./features/reminders/reminders.routes') },
      { path: 'notifications', loadChildren: () => import('./features/notifications/notifications.routes') },
      { path: 'topics',     loadChildren: () => import('./features/topics/topics.routes') },
      {
        path: 'family',
        loadChildren: () => import('./features/family/family.routes'),
        canActivate: [roleGuard],
        data: { roles: ['Admin'] },
      },
      { path: 'suggestions', loadChildren: () => import('./features/suggestions/suggestions.routes') },
      { path: 'settings',   loadChildren: () => import('./features/settings/settings.routes') },
      {
        path: 'admin',
        loadChildren: () => import('./features/admin/admin.routes'),
        canActivate: [roleGuard],
        data: { roles: ['Admin'] },
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
