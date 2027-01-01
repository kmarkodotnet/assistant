import { Routes } from '@angular/router';

export default [
  {
    path: '',
    loadComponent: () => import('./tasks.page').then(m => m.TasksPage),
    title: 'Feladatok — Family OS',
  },
  {
    // BUG-15: notification/reminder ActionUrl-ek `/tasks/{id}` alakúak (lásd
    // DueReminderDispatcher.GetActionUrl). Nincs külön detail-oldal — ugyanaz a
    // lista-oldal tölti be, és a TasksPage az :id alapján kiemeli/megnyitja az
    // adott feladatot (lásd TasksPage.focusOnTask).
    path: ':id',
    loadComponent: () => import('./tasks.page').then(m => m.TasksPage),
    title: 'Feladatok — Family OS',
  },
] satisfies Routes;
