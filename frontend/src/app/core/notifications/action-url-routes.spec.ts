import { describe, it, expect } from 'vitest';
import type { Routes } from '@angular/router';
import { APP_ROUTES } from '../../app.routes';
import tasksRoutes from '../../features/tasks/tasks.routes';
import deadlinesRoutes from '../../features/deadlines/deadlines.routes';
import documentsRoutes from '../../features/documents/documents.routes';
import searchRoutes from '../../features/search/search.routes';
import dashboardRoutes from '../../features/dashboard/dashboard.routes';

/**
 * M5.3 (08-android-port-terv-full.md, "M5-c"): ellenőrizzük, hogy a backend által
 * ténylegesen kibocsátott `ActionUrl`-minták (grep `ActionUrl` a src/ alatt — lásd
 * ClassifyEmailJobRunner, DailyDigestJob, WeeklyInsightsJob, DueReminderDispatcher)
 * mind valós Angular-route-ra navigálnak, amikor a natív értesítés-koppintás
 * `router.navigateByUrl(actionUrl)`-t hív (NotificationPollService.handleActionPerformed /
 * NotificationsPage.open).
 *
 * Ez NEM futtatja a valódi Angular Router-t (ez a kódbázis nem bootstrapol TestBedet —
 * lásd notifications.page.spec.ts) — statikusan vizsgálja a route-konfigurációs
 * tömböket, ami elég ahhoz, hogy eldöntse: egy adott útvonal-szegmens matchelne-e egy
 * `''` (üres) vagy `:param` route-ra.
 */

function hasEmptyPathChild(routes: Routes): boolean {
  return routes.some(r => r.path === '');
}

function hasParamChild(routes: Routes): boolean {
  return routes.some(r => typeof r.path === 'string' && r.path.startsWith(':'));
}

function topLevelChildren(): Routes {
  const root = APP_ROUTES.find(r => r.path === '');
  return root?.children ?? [];
}

describe('Backend ActionUrl-minták → valós route? (grep ActionUrl src/)', () => {
  it('"/documents" (ClassifyEmailJobRunner) — valós: documents.routes "" path', () => {
    expect(hasEmptyPathChild(documentsRoutes)).toBe(true);
  });

  it('"/documents/{id}" (NotificationsPage/feed-navigáció mintája is ezt várja) — valós: documents.routes ":id" child', () => {
    expect(hasParamChild(documentsRoutes)).toBe(true);
  });

  it('"/dashboard" (DailyDigestJob) — valós: top-level explicit redirect a gyökérre (app.routes.ts, DailyDigest ActionUrl-hez fenntartva)', () => {
    const children = topLevelChildren();
    expect(children.some(r => r.path === 'dashboard' && r.redirectTo === '')).toBe(true);
  });

  it('"/search?q=...&mode=Command" (WeeklyInsightsJob) — valós: search.routes "" path (a query-string nem route-szegmens)', () => {
    expect(hasEmptyPathChild(searchRoutes)).toBe(true);
  });

  it('a gyökér ("") maga is valós route (DailyDigestJob közvetlen "" ActionUrl-jéhez, ha lenne)', () => {
    expect(hasEmptyPathChild(dashboardRoutes)).toBe(true);
  });

  // ─── NEM valós route-ok — jelentve a záróriportban ───────────────────────────
  it('"/tasks/{id}" (DueReminderDispatcher.GetActionUrl, taskId-ág) — NINCS valós route: a tasks.routes.ts csak "" path-ot definiál, nincs ":id" child → a Router a "**" catch-all-ra esik és a gyökérre irányít, a feladat NEM nyílik meg', () => {
    expect(hasEmptyPathChild(tasksRoutes)).toBe(true);
    expect(hasParamChild(tasksRoutes)).toBe(false);
  });

  it('"/deadlines/{id}" (DueReminderDispatcher.GetActionUrl, deadlineId-ág) — NINCS valós route, ugyanaz a hiányosság, mint a tasks-nál', () => {
    expect(hasEmptyPathChild(deadlinesRoutes)).toBe(true);
    expect(hasParamChild(deadlinesRoutes)).toBe(false);
  });
});
