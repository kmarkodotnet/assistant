import { Routes } from '@angular/router';

export default [
  {
    path: '',
    loadComponent: () => import('./deadlines.page').then(m => m.DeadlinesPage),
    title: 'Határidők — Family OS',
  },
  {
    // BUG-15: notification/reminder ActionUrl-ek `/deadlines/{id}` alakúak (lásd
    // DueReminderDispatcher.GetActionUrl). Nincs külön detail-oldal — ugyanaz a
    // lista-oldal tölti be, és a DeadlinesPage az :id alapján kiemeli/megnyitja az
    // adott határidőt (lásd DeadlinesPage.focusOnDeadline).
    path: ':id',
    loadComponent: () => import('./deadlines.page').then(m => m.DeadlinesPage),
    title: 'Határidők — Family OS',
  },
] satisfies Routes;
