/**
 * REQ-AUTH-01/02/03/05 — hitelesítési biztonsági kapuk, E2E-lefedetlenség
 * felszámolása (docs/requirements/family-os-mvp.md 5.1, 1. prioritás).
 *
 * Ezek a tesztek a valódi `POST /api/v1/auth/test-login` végpontot hívják
 * (ADR-0018) — ez ugyanazt az `IAllowlistService`-t és bootstrap-logikát
 * futtatja, mint a valódi Google-login, ezért alkalmas az allowlist- és
 * bootstrap-szabályok E2E-ellenőrzésére anélkül, hogy valódi Google OAuth-ot
 * kellene végigvinni.
 *
 * A `POST /api/v1/auth/login/google` tesztje (REQ-AUTH-01 kiterjesztése)
 * SZÁNDÉKOSAN csak az érvénytelen-token ágat fedi (lásd lent) — a valódi,
 * érvényes Google id_token-t igénylő sikeres bejelentkezés UI-tesztje már
 * meglévő (`frontend/e2e/smoke/auth-flow.spec.ts`).
 */
import { test, expect, request as pwRequest } from '@playwright/test';
import { testLogin } from '../helpers/auth';

test.describe('REQ-AUTH-02 — e-mail allowlist', () => {
  test('REQ-AUTH-02 allowlisten kívüli, egyébként szabályos kérésre 403, fiók nem jön létre', async () => {
    const { response } = await testLogin(
      'idegen-behatolo@nem-engedelyezett.example',
      'Adult',
      'Idegen Behatoló'
    );

    expect(response.status()).toBe(403);
    const body = await response.json();
    expect(body.title).toMatch(/Hozzáférés megtagadva/i);
    expect(body.detail).toMatch(/nincs az engedélyezési listán/i);

    // Ismételt próba sem hoz létre fiókot / nem enged be — determinisztikusan 403 marad.
    const { response: second } = await testLogin(
      'idegen-behatolo@nem-engedelyezett.example',
      'Adult',
      'Idegen Behatoló'
    );
    expect(second.status()).toBe(403);
  });
});

test.describe('REQ-AUTH-03 — bootstrap admin és szerepkör-perzisztencia', () => {
  test('REQ-AUTH-03 a bootstrap e-mail Admin szerepkört kap a kért role paramétertől függetlenül', async () => {
    // A global-setup.ts már bejelentkeztette e2e-admin@test.local-t role:"Adult"
    // kéréssel — a szerver mégis Admin-ná tette, mert ez a BOOTSTRAP_ADMIN_EMAIL.
    const { context, response } = await testLogin('e2e-admin@test.local', 'Adult', 'E2E Admin Re-check');
    expect(response.ok()).toBeTruthy();
    const body = await response.json();
    expect(body.role).toBe('Admin');

    const me = await context.get('/api/v1/auth/me');
    expect(me.ok()).toBeTruthy();
    expect((await me.json()).role).toBe('Admin');
    await context.dispose();
  });

  test('REQ-AUTH-03 meglévő fiók szerepköre nem írható felül egy újabb test-login role kéréssel', async () => {
    // e2e-adult@test.local már létező Adult fiók (global-setup). Egy újabb
    // test-login hívás role:"Child"-del NEM fokozhatja le/alakíthatja át —
    // a tárolt szerepkörnek érvényesnek kell maradnia.
    const { context, response } = await testLogin('e2e-adult@test.local', 'Child', 'E2E Adult Repróba');
    expect(response.ok()).toBeTruthy();
    const body = await response.json();
    expect(body.role).toBe('Adult');
    await context.dispose();
  });
});

test.describe('REQ-AUTH-05 — test-login szigorú korlátozása', () => {
  test('REQ-AUTH-05 hibás X-Test-Login-Secret fejlécre 404 (nem 401/403)', async () => {
    const { response } = await testLogin(
      'e2e-adult@test.local',
      'Adult',
      'E2E Adult',
      'ez-biztosan-rossz-secret-00000000000000000000000000000000'
    );
    expect(response.status()).toBe(404);
  });

  test('REQ-AUTH-05 Admin role közvetlen kérésére 400 ProblemDetails, nem 403', async () => {
    const { response } = await testLogin('e2e-adult@test.local', 'Admin' as 'Adult', 'Admin akar lenni');
    expect(response.status()).toBe(400);
    const body = await response.json();
    expect(body.fieldErrors?.role?.[0]).toMatch(/Admin role nem kérhető/i);
  });

  test('REQ-AUTH-05 egy már létező, NEM bootstrap e-mailű fiók soha nem válik Admin-ná test-loginon', async () => {
    // e2e-adult@test.local nem a bootstrap cím -> role mindig Adult marad,
    // akármennyiszer hívjuk — nem csak a bootstrap-admin védett az
    // impersonation ellen, hanem minden más fiók szerepköre is stabil.
    const { context, response } = await testLogin('e2e-adult@test.local', 'Adult', 'E2E Adult');
    expect(response.ok()).toBeTruthy();
    expect((await response.json()).role).toBe('Adult');
    await context.dispose();
  });
});

test.describe('REQ-AUTH-01 — Google id_token bejelentkezés hibaágak', () => {
  test('REQ-AUTH-01 GET /auth/config visszaadja a Google Client ID-t', async ({ request }) => {
    const resp = await request.get('/api/v1/auth/config');
    expect(resp.ok()).toBeTruthy();
    const body = await resp.json();
    expect(typeof body.googleClientId).toBe('string');
    expect(body.googleClientId.length).toBeGreaterThan(0);
  });

  test('REQ-AUTH-01 érvénytelen id_token-re 401 ProblemDetails a válasz, cookie nem jön létre', async () => {
    const context = await pwRequest.newContext({ baseURL: 'https://localhost', ignoreHTTPSErrors: true });
    const response = await context.post('/api/v1/auth/login/google', {
      data: { idToken: 'nyilvanvaloan-ervenytelen-nem-jwt-token' },
      headers: { 'Content-Type': 'application/json' },
    });

    // Spec (REQ-AUTH-01): "Érvénytelen/lejárt tokenre 401 ProblemDetails a válasz,
    // cookie nem jön létre." — lásd docs/qa/bugs-2026-12-28.md BUG-6: a tényleges
    // válasz 500, mert a GoogleJsonWebSignature.ValidateAsync által dobott
    // InvalidJwtException nincs lekezelve az ExceptionToProblemDetailsMiddleware-ben.
    expect(response.status()).toBe(401);
    const setCookie = response.headers()['set-cookie'];
    expect(setCookie).toBeFalsy();
    await context.dispose();
  });
});
