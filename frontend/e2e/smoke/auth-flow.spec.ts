import { test, expect } from '@playwright/test';

test.describe('Auth flow @smoke', () => {
  test('login page shows Google button', async ({ page }) => {
    // The login page fetches this to initialize the real Google GSI script/button -
    // without it, config load fails silently (no backend in this mocked layer) and the
    // button div never renders (found while wiring @smoke into CI — TD5).
    await page.route('**/api/v1/auth/config', route =>
      route.fulfill({ json: { googleClientId: 'test-client-id.apps.googleusercontent.com' } })
    );

    await page.goto('/login');
    await expect(page.getByText('Bejelentkezés a Family OS-be')).toBeVisible();
    await expect(page.locator('[data-testid="login-google-btn"]')).toBeVisible();
  });

  test('unauthenticated redirect to login', async ({ page }) => {
    await page.goto('/');
    await expect(page).toHaveURL(/.*login.*/);
  });
});
