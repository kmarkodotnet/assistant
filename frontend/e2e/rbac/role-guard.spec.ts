import { test, expect } from '@playwright/test';
import { mockAuth, mockJson } from '../helpers/mock-api';
import { adultUser, childUser } from '../fixtures/users';

// TD4 (03-doksik-vs-tesztek) also asked for a test-login Production-block @security spec.
// Deliberately NOT written here or in full_tests/: it's a pure backend/HTTP-status behavior
// with no UI surface (test-login is never called from the real app, only from e2e tooling),
// so the mocked layer has nothing to render against. full_tests/ can't cover it either without
// contradicting its own environment requirement — global-setup.ts needs
// ASPNETCORE_ENVIRONMENT != Production for the e2e admin/adult logins to work at all, which is
// mutually exclusive with a spec proving Production blocks it in the same run. The real,
// already-existing coverage is tests/FamilyOs.Api.IntegrationTests/Auth/TestLoginHardeningTests.cs
// (01-es doksi T3) — TestLogin_InProduction_Returns404_Unconditionally.

const emptyDashboard = {
  upcomingDeadlines: [],
  overdueReminders: [],
  pendingSuggestions: { tasks: 0, deadlines: 0, tags: 0, topics: 0, total: 0 },
  recentDocuments: [],
  savedSearches: [],
};

test.describe('RBAC — roleGuard @smoke @security', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth(page, adultUser);
    await mockJson(page, '**/api/v1/dashboard', emptyDashboard);
  });

  test('QA-B1-05 Adult nem érheti el a /family oldalt', async ({ page }) => {
    await page.goto('/family');

    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('[data-testid="toast-message"]')).toContainText(
      'Nincs jogosultságod ehhez az oldalhoz.'
    );
  });

  test('QA-J-RBAC-01 Adult nem érheti el az /admin/audit oldalt', async ({ page }) => {
    await page.goto('/admin/audit');

    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('[data-testid="toast-message"]')).toContainText(
      'Nincs jogosultságod ehhez az oldalhoz.'
    );
  });
});

test.describe('RBAC — Child role @security', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth(page, childUser);
    await mockJson(page, '**/api/v1/dashboard', emptyDashboard);
  });

  test('QA-SEC-01 Child nem érheti el a /family oldalt', async ({ page }) => {
    await page.goto('/family');

    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('[data-testid="toast-message"]')).toContainText(
      'Nincs jogosultságod ehhez az oldalhoz.'
    );
  });

  test('QA-SEC-02 Child nem érheti el az /admin/audit oldalt', async ({ page }) => {
    await page.goto('/admin/audit');

    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('[data-testid="toast-message"]')).toContainText(
      'Nincs jogosultságod ehhez az oldalhoz.'
    );
  });
});
