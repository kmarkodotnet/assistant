/**
 * REQ-ADMIN-04 — AI-provider konfiguráció (mockolt réteg).
 */
import { test, expect } from '@playwright/test';
import { mockAuth, mockJson } from '../helpers/mock-api';
import { adminUser, adultUser } from '../fixtures/users';

const emptyDashboard = {
  upcomingDeadlines: [],
  overdueReminders: [],
  pendingSuggestions: { tasks: 0, deadlines: 0, tags: 0, topics: 0, total: 0 },
  recentDocuments: [],
  savedSearches: [],
};

const providers = [
  { name: 'Ollama', enabled: true, model: 'qwen3-coder:30b', lastHealth: 'Healthy' },
  { name: 'OpenAiCloud', enabled: false, model: null, lastHealth: null },
];

test.describe('REQ-ADMIN-04 — AI-provider konfiguráció oldal (/admin/providers)', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth(page, adminUser);
    await mockJson(page, '**/api/v1/dashboard', emptyDashboard);
    await mockJson(page, '**/api/v1/ai-providers', providers);
  });

  test('REQ-ADMIN-04 a providerek listázódnak, a LocalOnly-kapu banner látszik, titok sosem jelenik meg', async ({ page }) => {
    await page.goto('/admin/providers');

    await expect(page.getByTestId('ai-providers-page')).toBeVisible();
    await expect(page.getByTestId('ai-providers-privacy-banner')).toBeVisible();
    await expect(page.getByTestId('ai-provider-row-Ollama')).toBeVisible();
    await expect(page.getByTestId('ai-provider-row-OpenAiCloud')).toBeVisible();

    const pageText = await page.getByTestId('ai-providers-page').innerText();
    expect(pageText.toLowerCase()).not.toMatch(/apikey|api key|secret|jelszó|token/);
  });

  test('REQ-ADMIN-04 a modell mező szerkeszthető és a Mentés gomb PATCH-et küld', async ({ page }) => {
    let patchBody: unknown;
    await page.route('**/api/v1/ai-providers/Ollama', async (route) => {
      patchBody = route.request().postDataJSON();
      await route.fulfill({ status: 204, body: '' });
    });

    await page.goto('/admin/providers');
    const modelInput = page.getByTestId('ai-provider-model-input-Ollama');
    await modelInput.fill('llama3.2:3b');
    await page.getByTestId('ai-provider-save-btn-Ollama').click();

    await expect.poll(() => patchBody).toBeTruthy();
    expect((patchBody as { model?: string }).model).toBe('llama3.2:3b');
  });

  test('REQ-ADMIN-04 Adult szerepkör nem érheti el az /admin/providers oldalt', async ({ page }) => {
    await mockAuth(page, adultUser);
    await page.goto('/admin/providers');

    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('[data-testid="toast-message"]')).toContainText('Nincs jogosultságod ehhez az oldalhoz.');
  });
});
