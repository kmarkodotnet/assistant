/**
 * Ad-hoc test-login helper for roles/emails beyond the two accounts
 * global-setup.ts pre-provisions (admin, adult). Used by specs that need a
 * Child session, or a second Adult account (for cross-user privacy checks),
 * without touching the shared global-setup contract.
 *
 * Requires the same env vars as global-setup.ts: TEST_LOGIN_SECRET must match
 * Auth__TestLogin__Secret on the API, and the target email must be present in
 * Auth:AllowedEmails (see docker-compose.override.yml for the QA session).
 */
import { APIRequestContext, APIResponse, request as pwRequest } from '@playwright/test';

const BASE_URL = 'https://localhost';

export interface TestLoginHandle {
  /** Fresh request context carrying the new session cookie. Call dispose() when done. */
  context: APIRequestContext;
  response: APIResponse;
}

/**
 * Performs POST /api/v1/auth/test-login in a brand-new (cookie-free) request
 * context and returns both the context (for follow-up calls) and the raw
 * response (so callers can assert on status/body for negative-path tests).
 */
export async function testLogin(
  email: string,
  role: 'Adult' | 'Child',
  displayName: string,
  secretOverride?: string
): Promise<TestLoginHandle> {
  const secret = secretOverride ?? process.env['TEST_LOGIN_SECRET'];
  if (!secret) {
    throw new Error('TEST_LOGIN_SECRET env var is not set — required for full_tests/ auth helpers.');
  }

  const context = await pwRequest.newContext({ baseURL: BASE_URL, ignoreHTTPSErrors: true });
  const response = await context.post('/api/v1/auth/test-login', {
    data: { email, role, displayName },
    headers: {
      'Content-Type': 'application/json',
      'X-Test-Login-Secret': secret,
    },
  });
  return { context, response };
}

/** Same as testLogin, but throws unless the login actually succeeded (200). */
export async function loginOrThrow(
  email: string,
  role: 'Adult' | 'Child',
  displayName: string
): Promise<APIRequestContext> {
  const { context, response } = await testLogin(email, role, displayName);
  if (!response.ok()) {
    const body = await response.text();
    throw new Error(`testLogin failed for ${email} (${response.status()}): ${body}`);
  }
  return context;
}
