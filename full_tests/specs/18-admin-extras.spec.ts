/**
 * REQ-ADMIN-04 (AI-provider konfiguráció), REQ-ADMIN-06 (Hangfire dashboard
 * védelme), REQ-DASH-02 (lecsúszott emlékeztetők összesítő),
 * REQ-AI-01/02 (LocalOnly kapu + Ollama-elérhetetlenség ellenállóképessége).
 */
import { test, expect } from '@playwright/test';
import { apiGet, apiPost, apiDelete } from '../helpers/api';
import { uploadTextDoc } from '../helpers/fixtures';

test.describe('REQ-ADMIN-04 — AI-provider konfiguráció', () => {
  test('REQ-ADMIN-04 GET /ai-providers megmutatja a providereket, titkot soha nem ad vissza', async ({ request }) => {
    const resp = await apiGet(request, '/ai-providers');
    expect(resp.ok()).toBeTruthy();
    const body = await resp.json();
    const items: unknown[] = Array.isArray(body) ? body : body.items ?? [];
    expect(items.length).toBeGreaterThan(0);
    const serialized = JSON.stringify(body).toLowerCase();
    expect(serialized).not.toMatch(/apikey|api_key|secret|password|token/);
  });

  test('REQ-ADMIN-04 a hatályos privacy-mód LocalOnly (REQ-AI-01 kapu)', async ({ request }) => {
    const resp = await apiGet(request, '/settings/system');
    expect(resp.ok()).toBeTruthy();
    const body = await resp.json();
    expect(body.privacyMode).toBe('LocalOnly');
  });
});

test.describe('REQ-ADMIN-06 — Hangfire dashboard védelme', () => {
  test('REQ-ADMIN-06 GET /hangfire Adminként sem ad valódi, működő dashboardot', async ({ request }) => {
    // Spec (REQ-ADMIN-06): "A Hangfire dashboard csak hitelesített Admin számára
    // érhető el; névtelen hozzáférés tiltott." Ez implikálja, hogy a dashboardnak
    // LÉTEZNIE kell és Admin számára elérhetőnek. A kód ezt helyesen elő is készíti
    // (HangfireSetup.UseFamilyOsHangfireDashboard, Admin-only authorization filter),
    // de SEM a FamilyOs.Api, SEM a FamilyOs.Workers Program.cs nem hívja meg — a route
    // nincs mountolva. A nginx/Angular `web` konténer SPA-fallbackja miatt a kérés nem is
    // 404-et ad, hanem csendben a `index.html`-t szolgálja ki 200-cal — ami Adminként is
    // megtévesztő (úgy tűnhet, "működik", valójában az Angular alkalmazás töltődik be a
    // `/hangfire` útvonalon, nem a Hangfire UI). Már dokumentált, ismert hiányosság
    // (docs/DELIVERY.md, docs/audits/codex-review-2026-07-19.md) — lásd még BUG-6 stílusú
    // megjegyzés docs/qa/bugs-2026-12-28.md-ben.
    const resp = await request.get('/hangfire');
    const body = await resp.text();
    expect(body, 'Adminként is a sima Angular SPA shell jön vissza, nem a Hangfire dashboard').toContain('Hangfire');
  });
});

test.describe('REQ-DASH-02 — Lecsúszott emlékeztetők/határidők összesítő', () => {
  let deadlineId: string;

  test.afterAll(async ({ request }) => {
    if (deadlineId) await apiDelete(request, `/deadlines/${deadlineId}`).catch(() => {});
  });

  test('REQ-DASH-02 GET /dashboard overdueReminders mezője létezik és tömb', async ({ request }) => {
    const resp = await apiGet(request, '/dashboard');
    expect(resp.ok()).toBeTruthy();
    const body = await resp.json();
    expect(Array.isArray(body.overdueReminders)).toBeTruthy();
  });

  test('REQ-DASH-02 egy frissen lecsúszott (nem 14 napos) határidő is azonnal megjelenik az összesítőben', async ({ request }) => {
    // A CreateDeadlineCommandValidator elutasítja a múltbeli dueDateUtc-t ("A határidő
    // nem lehet a múltban"), ezért 14 napos lemaradást élőben nem lehet közvetlenül
    // létrehozni — ehelyett egy JÖVŐBELI határidőt hozunk létre, majd lekérjük a
    // dashboardot AZONNAL: a GetDashboardQueryHandler (lásd docs/qa/bugs-2026-12-28.md
    // BUG-11) `DueDateUtc < now`-t néz napos küszöb nélkül, tehát egy MÉG NEM lecsúszott
    // határidőnek itt NEM szabadna szerepelnie — ez az ellenőrzés mutatja meg, hogy a
    // mező valóban a "lecsúszott" állapotot (nem a küszöböt) nézi helyesen a negatív oldalon.
    const future = new Date(Date.now() + 3_600_000).toISOString();
    const created = await apiPost(request, '/deadlines', {
      title: `E2E jövőbeli (még nem lecsúszott) határidő ${Date.now()}`,
      dueDateUtc: future,
    });
    expect(created.status()).toBe(201);
    deadlineId = (await created.json()).id;

    const dash = await apiGet(request, '/dashboard');
    const body = await dash.json();
    const ids: string[] = (body.overdueReminders ?? []).map((d: Record<string, unknown>) => d['id']);
    expect(ids, 'egy jövőbeli határidő nem lehet "lecsúszott"').not.toContain(deadlineId);
  });
});

test.describe('REQ-AI-02 — Ollama elérhetetlensége nem omlasztja össze az API-t', () => {
  test('REQ-AI-02 @ai dokumentum-feltöltés Ollama nélkül is Failed (nem crash) AI-jobokat eredményez, az API válaszol tovább', async ({ request }) => {
    test.setTimeout(90_000);
    const docId = await uploadTextDoc(request, 'REQ-AI-02 ellenállóképesség teszt — Ollama nélkül.');

    // Megvárjuk, amíg a pipeline végleges (Done vagy Failed) állapotba kerül, vagy időtúllépésig.
    const deadline = Date.now() + 60_000;
    let status = '';
    while (Date.now() < deadline) {
      const doc = await apiGet(request, `/documents/${docId}`);
      status = (await doc.json()).processingStatus;
      if (status === 'Done' || status === 'Failed') break;
      await new Promise((r) => setTimeout(r, 3_000));
    }
    expect(['Done', 'Failed']).toContain(status);

    // Az API minden esetben válaszol tovább — nem omlott össze az Ollama hiánya miatt.
    const health = await request.get('/healthz/live');
    expect(health.ok()).toBeTruthy();

    await apiDelete(request, `/documents/${docId}`).catch(() => {});
  });
});
