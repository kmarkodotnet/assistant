/**
 * Playwright global setup — runs once before all tests.
 *
 * Calls the dev-only POST /api/v1/auth/test-login endpoint to obtain
 * real auth cookies and saves them as Playwright storage states.
 * The stack must already be up (docker-compose up) before running tests.
 */
import { chromium, FullConfig } from '@playwright/test';
import path from 'path';
import fs from 'fs';

const BASE_URL = 'https://localhost';
const AUTH_DIR = path.join(__dirname, '.auth');

async function loginAndSave(
  config: FullConfig,
  email: string,
  role: string,
  displayName: string,
  storageFile: string
): Promise<void> {
  const browser = await chromium.launch();
  const context = await browser.newContext({ ignoreHTTPSErrors: true });
  const page = await context.newPage();

  const testLoginSecret = process.env['TEST_LOGIN_SECRET'];
  if (!testLoginSecret) {
    throw new Error(
      'TEST_LOGIN_SECRET env var is not set. The test-login endpoint (ADR-0018) requires it ' +
      '(>=32 chars) to match the Auth__TestLogin__Secret configured on the API — set it in your ' +
      'shell/.env before running full_tests/.'
    );
  }

  const response = await page.request.post(`${BASE_URL}/api/v1/auth/test-login`, {
    data: { email, role, displayName },
    headers: {
      'Content-Type': 'application/json',
      'X-Test-Login-Secret': testLoginSecret,
    },
  });

  if (!response.ok()) {
    const body = await response.text();
    throw new Error(
      `test-login failed for ${email} (${response.status()}): ${body}\n` +
      'Make sure the stack is running with ASPNETCORE_ENVIRONMENT=Development, ' +
      'TEST_LOGIN_ENABLED=true, and TEST_LOGIN_SECRET set to the same value the API has ' +
      'configured as Auth__TestLogin__Secret.'
    );
  }

  await context.storageState({ path: storageFile });
  await browser.close();
  console.log(`[global-setup] Saved auth state for ${email} → ${storageFile}`);
}

export default async function globalSetup(config: FullConfig): Promise<void> {
  // Ensure the .auth directory exists
  if (!fs.existsSync(AUTH_DIR)) {
    fs.mkdirSync(AUTH_DIR, { recursive: true });
  }

  const adminFile = path.join(AUTH_DIR, 'admin.json');
  const adultFile = path.join(AUTH_DIR, 'adult.json');

  // test-login can no longer be asked for role=Admin directly (ADR-0018) — the server
  // only grants Admin if this email matches the configured Auth:BootstrapAdmin. Make sure
  // BOOTSTRAP_ADMIN_EMAIL=e2e-admin@test.local is set wherever this stack runs.
  await loginAndSave(
    config,
    'e2e-admin@test.local',
    'Adult',
    'E2E Admin',
    adminFile
  );

  // test-login now enforces the same allowlist as the real Google login (ADR-0018) — both
  // e2e emails must be present in ALLOWED_EMAILS wherever this stack runs.
  await loginAndSave(
    config,
    'e2e-adult@test.local',
    'Adult',
    'E2E Adult',
    adultFile
  );
}
