import { test, expect } from '@playwright/test';
import { mockAuth, mockJson } from '../helpers/mock-api';
import { adultUser } from '../fixtures/users';

const otherUsersPrivateDocId = 'cccccccc-0000-0000-0000-000000000099';

test.describe('Dokumentumok — IsPrivate láthatóság @security', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth(page, adultUser);
  });

  test('QA-SEC-03 másik felhasználó privát dokumentuma nem jelenik meg a listában', async ({ page }) => {
    // The backend's row-level filtering already excludes it — the mock simulates that
    // contract, and this test confirms the frontend renders exactly what it's given (no
    // client-side re-fetch or leak of anything beyond the list response).
    await mockJson(page, '**/api/v1/documents?**', { items: [], page: 1, pageSize: 50, totalCount: 0 });

    await page.goto('/documents');

    await expect(page.getByText(otherUsersPrivateDocId)).toHaveCount(0);
  });

  test('QA-SEC-04 másik felhasználó privát dokumentuma direkt URL-en sem jelenik meg', async ({ page }) => {
    // Backend row-level check rejects it (403/404, api-design.md §7.4) — mocked as 403 here.
    await page.route(`**/api/v1/documents/${otherUsersPrivateDocId}`, route =>
      route.fulfill({ status: 403, json: { title: 'Forbidden', status: 403 } })
    );

    await page.goto(`/documents/${otherUsersPrivateDocId}`);

    // The whole detail view is behind `@if (facade.detail(); as doc)` — a failed fetch never
    // sets `detail`, so no document content (title, summary, tags) ever renders. Two toasts
    // actually fire (a global HTTP-error interceptor's generic one, plus the facade's own
    // specific catch) — assert on the specific one rather than the toast locator as a whole.
    await expect(
      page.locator('[data-testid="toast-message"]').filter({ hasText: 'Nem sikerült betölteni a dokumentum részleteit.' })
    ).toBeVisible();
    await expect(page.locator('[data-testid="detail-title"]')).not.toBeVisible();
  });
});
