/**
 * REQ-DIGEST-01/03/05 — napi digest BackgroundService, RBAC-szűrés,
 * idempotencia (docs/requirements/family-os-mvp.md 5.1, 4. prioritás).
 *
 * A `docker-compose.override.yml` (csak ehhez a QA-munkamenethez) a workers
 * konténeren `DailyDigest__PollInterval=00:01:00` és
 * `DailyDigest__RunAtLocal=00:00`-t állít be, hogy a napi digest ne a
 * valódi napi ütemezésre várjon, hanem az első pollingkor (≤1 percen belül)
 * lefusson, amint van megjelenítendő tartalom.
 *
 * REQ-INSIGHT-01 (heti proaktív insight) NEM tesztelhető ugyanígy: a
 * `WeeklyInsightsJob` egy Hangfire RECURRING job, fix `"0 8 * * MON"`
 * cronnal (hétfő 08:00 UTC), kódban nincs poll-intervallum vagy manuális
 * trigger-végpont, amit env-override-dal meg lehetne kerülni — ezért ez a
 * REQ lefedetlen marad, lásd a záróriportot.
 */
import { test, expect } from '@playwright/test';
import { apiPost, apiGet, apiDelete } from '../helpers/api';
import { loginOrThrow } from '../helpers/auth';

async function waitForDigestNotification(
  request: Parameters<typeof apiGet>[0],
  timeoutMs: number
): Promise<Record<string, unknown> | undefined> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const resp = await apiGet(request, '/notifications?pageSize=100');
    if (resp.ok()) {
      const body = await resp.json();
      const items: Record<string, unknown>[] = Array.isArray(body) ? body : body.items ?? [];
      const digest = items.find((n) => n['type'] === 'DailyDigest');
      if (digest) return digest;
    }
    await new Promise((r) => setTimeout(r, 5_000));
  }
  return undefined;
}

test.describe('REQ-DIGEST-01/02 — Napi digest BackgroundService-ben generálódik', () => {
  test('REQ-DIGEST-01 a digest a konfigurált gyors poll-cikluson belül megjelenik a DailyDigest típusú értesítésben', async ({ request }) => {
    test.setTimeout(100_000);
    // Biztosítunk legalább egy holnapi emlékeztetőt / közelgő határidőt, hogy a digest
    // ne legyen üres (REQ-DIGEST-05 — üres digest nem küldődik).
    const deadline = await apiPost(request, '/deadlines', {
      title: `E2E digest-tartalom határidő ${Date.now()}`,
      dueDateUtc: new Date(Date.now() + 3 * 24 * 3600 * 1000).toISOString(),
    });
    expect(deadline.status()).toBe(201);
    const deadlineId = (await deadline.json()).id;

    try {
      const digest = await waitForDigestNotification(request, 90_000);
      expect(digest, 'a DailyDigest típusú értesítésnek meg kellett jelennie a gyors poll-cikluson belül').toBeTruthy();
      expect(typeof digest?.['body'] ?? digest?.['message']).not.toBe('undefined');
    } finally {
      await apiDelete(request, `/deadlines/${deadlineId}`).catch(() => {});
    }
  });
});

test.describe('REQ-DIGEST-03 — Felhasználónkénti RBAC-szűrés a digestben', () => {
  test('REQ-DIGEST-03 @ai egy Admin privát határideje nem kerül bele más felhasználó digestjébe', async ({ request }) => {
    test.setTimeout(100_000);
    const secretTitle = `TITKOS-ADMIN-HATARIDO-DIGEST-${Date.now()}`;
    const privateDeadline = await apiPost(request, '/deadlines', {
      title: secretTitle,
      dueDateUtc: new Date(Date.now() + 2 * 24 * 3600 * 1000).toISOString(),
      isPrivate: true,
    });
    expect(privateDeadline.status()).toBe(201);
    const deadlineId = (await privateDeadline.json()).id;

    try {
      // Megvárjuk, amíg legalább egy digest-ciklus lefut, majd az Adult saját
      // feedjét nézzük — a privát admin-határidő szövege sehol nem jelenhet meg.
      await new Promise((r) => setTimeout(r, 70_000));
      const adult = await loginOrThrow('e2e-adult@test.local', 'Adult', 'E2E Adult');
      try {
        const feed = await adult.get('/api/v1/notifications?pageSize=100');
        expect(feed.ok()).toBeTruthy();
        const body = await feed.json();
        expect(JSON.stringify(body)).not.toContain(secretTitle);
      } finally {
        await adult.dispose();
      }
    } finally {
      await apiDelete(request, `/deadlines/${deadlineId}`).catch(() => {});
    }
  });
});

test.describe('REQ-DIGEST-05 — Idempotencia: legfeljebb egy digest / nap / felhasználó', () => {
  test('REQ-DIGEST-05 egy második poll-ciklus nem hoz létre második DailyDigest értesítést ugyanarra a napra', async ({ request }) => {
    test.setTimeout(100_000);
    const first = await waitForDigestNotification(request, 20_000);
    // Ha még nem keletkezett (előző teszt törölte az összes tartalmat) — hozzunk létre egyet.
    let extraDeadlineId: string | undefined;
    if (!first) {
      const created = await apiPost(request, '/deadlines', {
        title: `E2E digest idempotencia határidő ${Date.now()}`,
        dueDateUtc: new Date(Date.now() + 86_400_000).toISOString(),
      });
      extraDeadlineId = (await created.json()).id;
      await waitForDigestNotification(request, 90_000);
    }

    const beforeResp = await apiGet(request, '/notifications?pageSize=200');
    const beforeBody = await beforeResp.json();
    const beforeItems: Record<string, unknown>[] = Array.isArray(beforeBody) ? beforeBody : beforeBody.items ?? [];
    const countBefore = beforeItems.filter((n) => n['type'] === 'DailyDigest').length;

    // Várunk még egy teljes poll-ciklust (PollInterval=1 perc).
    await new Promise((r) => setTimeout(r, 70_000));

    const afterResp = await apiGet(request, '/notifications?pageSize=200');
    const afterBody = await afterResp.json();
    const afterItems: Record<string, unknown>[] = Array.isArray(afterBody) ? afterBody : afterBody.items ?? [];
    const countAfter = afterItems.filter((n) => n['type'] === 'DailyDigest').length;

    expect(countAfter, 'egy nap alatt legfeljebb egy DailyDigest értesítés jöhet létre (IdempotencyKey)').toBe(countBefore);

    if (extraDeadlineId) await apiDelete(request, `/deadlines/${extraDeadlineId}`).catch(() => {});
  });
});
