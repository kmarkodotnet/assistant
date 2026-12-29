/**
 * REQ-CMD-03 — Láncolt javaslatok kötegelt jóváhagyása
 * (`POST /api/v1/tool-calls/confirm-batch`).
 *
 * Valódi, érvényes HMAC-aláírt proposal-tokent csak egy ténylegesen lefutott
 * Mode=Command LLM-hívás állít elő (Ollama szükséges hozzá) — ez a stack
 * jelen környezetben nincs felszerelve. Ami viszont Ollama nélkül is valódi
 * kódutat gyakorol: a validációs határ (0 / >3 tétel) és a token-feloldás
 * hibaágai (lejárt/hamis token → tételes, részleges hiba a válaszban, nem
 * crash) — ezt fedi ez a spec.
 */
import { test, expect } from '@playwright/test';

test.describe('REQ-CMD-03 — /tool-calls/confirm-batch', () => {
  test('REQ-CMD-03 0 tételes kötegre 400 (vagy 501, ha a feature-flag ki van kapcsolva)', async ({ request }) => {
    const resp = await request.post('/api/v1/tool-calls/confirm-batch', {
      data: { proposalTokens: [] },
    });
    test.skip(resp.status() === 501, 'FEATURE_NL_COMMANDS kikapcsolva ebben a környezetben.');
    expect(resp.status()).toBe(400);
    const body = await resp.json();
    expect(body.fieldErrors?.proposalTokens).toBeTruthy();
  });

  test('REQ-CMD-03 3-nál több tételes kötegre 400', async ({ request }) => {
    const resp = await request.post('/api/v1/tool-calls/confirm-batch', {
      data: { proposalTokens: ['a', 'b', 'c', 'd'] },
    });
    test.skip(resp.status() === 501, 'FEATURE_NL_COMMANDS kikapcsolva ebben a környezetben.');
    expect(resp.status()).toBe(400);
  });

  test('REQ-CMD-03 érvénytelen/lejárt tokenekre tételes, részleges hibaválasz jön, nem crash', async ({ request }) => {
    const resp = await request.post('/api/v1/tool-calls/confirm-batch', {
      data: { proposalTokens: ['ez-biztosan-ervenytelen-token-1', 'ez-biztosan-ervenytelen-token-2'] },
    });
    test.skip(resp.status() === 501, 'FEATURE_NL_COMMANDS kikapcsolva ebben a környezetben.');
    expect(resp.status()).toBe(200);
    const body = await resp.json();
    expect(Array.isArray(body)).toBeTruthy();
    expect(body.length).toBe(2);
    for (const item of body) {
      expect(item.executed).toBe(false);
      expect(typeof item.error).toBe('string');
    }
  });

  test('REQ-CMD-03 Child hívó 403-at kap (RequireAdult)', async () => {
    const { loginOrThrow } = await import('../helpers/auth');
    const child = await loginOrThrow('e2e-child@test.local', 'Child', 'E2E Gyerek');
    try {
      const resp = await child.post('/api/v1/tool-calls/confirm-batch', {
        data: { proposalTokens: ['barmi'] },
      });
      // A RequireAdult authorization policy a route-on fut, a feature-flag ellenőrzés
      // előtt — Child hívóra ezért mindig 403, függetlenül a FEATURE_NL_COMMANDS értékétől.
      expect(resp.status()).toBe(403);
    } finally {
      await child.dispose();
    }
  });
});
