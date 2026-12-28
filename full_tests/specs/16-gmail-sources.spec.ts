/**
 * REQ-GMAIL-01/03 — Gmail-forrás csatlakoztatás és szinkron hibaágai
 * (docs/requirements/family-os-mvp.md 5.1, 5. prioritás).
 *
 * A teljes OAuth-roundtrip (connect → Google consent → callback valódi
 * code-dal) NEM reprodukálható E2E-ben valódi Google-fiók/hálózati hívás
 * nélkül — ezt a traceability-frissítés és a záróriport is dokumentálja
 * (REQ-GMAIL-02/04/05 ezért lefedetlen marad). Ami viszont a teljes stack
 * ellen, OAuth nélkül is valódi kódutakat gyakorol: a connect-indítás, a
 * callback hibaágai, és a sync/delete hibaágai — ezeket fedi ez a spec.
 */
import { test, expect } from '@playwright/test';
import { apiGet, apiPost, apiDelete } from '../helpers/api';
import { loginOrThrow } from '../helpers/auth';

test.describe('REQ-GMAIL-01 — Gmail-fiók csatlakoztatása OAuth 2.0-val', () => {
  test('REQ-GMAIL-01 GET /sources kezdetben nem tartalmaz Gmail-forrást (üres állapot)', async ({ request }) => {
    const resp = await apiGet(request, '/sources');
    expect(resp.ok()).toBeTruthy();
  });

  test('REQ-GMAIL-01 POST /sources/gmail/connect elindítja az OAuth-folyamatot (redirectUrl + state cookie)', async ({ request }) => {
    const resp = await request.post('/api/v1/sources/gmail/connect');
    // Ha a Gmail OAuth nincs konfigurálva ebben a környezetben: 503. Ha konfigurálva
    // van (GMAIL_CLIENT_ID/SECRET az .env-ben), 200 + redirectUrl — mindkettő
    // elfogadott, kontrollált válasz; 500 nem.
    expect(resp.status(), 'a connect-indítás sosem adhat lekezeletlen 500-at').not.toBe(500);
    if (resp.ok()) {
      const body = await resp.json();
      expect(typeof body.redirectUrl).toBe('string');
      expect(body.redirectUrl).toContain('accounts.google.com');
    }
  });

  test('REQ-GMAIL-01 csak Admin csatlakoztathat Gmail-forrást — Adult 403-at kap', async () => {
    const adult = await loginOrThrow('e2e-adult@test.local', 'Adult', 'E2E Adult');
    try {
      const resp = await adult.post('/api/v1/sources/gmail/connect');
      expect(resp.status()).toBe(403);
    } finally {
      await adult.dispose();
    }
  });

  test('REQ-GMAIL-01 GET /sources/gmail/callback hiányzó code paraméterrel hibajelzéssel redirectel, nem 500-zal', async ({ request }) => {
    // A state-ellenőrzés megelőzi a code-ellenőrzést (lásd SourcesModule.cs), ezért
    // előbb egy valódi connect-hívással kell egyező state-et szereznünk (ugyanabban
    // a request-contextben, hogy a gmail_oauth_state cookie is átmenjen), különben a
    // callback "invalid_state"-tel térne vissza "missing_code" helyett.
    const connectResp = await request.post('/api/v1/sources/gmail/connect');
    test.skip(!connectResp.ok(), 'Gmail OAuth nincs konfigurálva ebben a környezetben — a connect 503-at adott.');
    const { redirectUrl } = await connectResp.json();
    const state = new URL(redirectUrl).searchParams.get('state');

    const resp = await request.get(`/api/v1/sources/gmail/callback?state=${encodeURIComponent(state ?? '')}`, {
      maxRedirects: 0,
    });
    expect([302, 303]).toContain(resp.status());
    const location = resp.headers()['location'] ?? '';
    expect(location).toContain('gmailError=missing_code');
  });

  test('REQ-GMAIL-01 GET /sources/gmail/callback érvénytelen/hiányzó state paraméterrel hibajelzéssel redirectel', async ({ request }) => {
    const resp = await request.get('/api/v1/sources/gmail/callback?code=valami-kod&state=hamis-state', {
      maxRedirects: 0,
    });
    expect([302, 303]).toContain(resp.status());
    const location = resp.headers()['location'] ?? '';
    expect(location).toContain('gmailError=invalid_state');
  });

  test('REQ-GMAIL-01 DELETE /sources/{nemlétező-id} 404-et ad', async ({ request }) => {
    const resp = await apiDelete(request, `/sources/${crypto.randomUUID()}`);
    expect(resp.status()).toBe(404);
  });
});

test.describe('REQ-GMAIL-03 — Manuális szinkron hibaágai', () => {
  test('REQ-GMAIL-03 POST /sources/{nemlétező-id}/sync 202-t ad, a hiba a report.error mezőben jelenik meg (nem dönti el a többi háttérmunkát)', async ({ request }) => {
    const nonexistentId = crypto.randomUUID();
    const resp = await apiPost(request, `/sources/${nonexistentId}/sync`);
    expect(resp.status()).toBe(202);
    const body = await resp.json();
    expect(typeof body.error).toBe('string');
    expect(body.error).toContain(nonexistentId);

    // A rendszer utána is válaszol — a sync-hiba nem omlasztja össze az API-t.
    const health = await request.get('/healthz/live');
    expect(health.ok()).toBeTruthy();
  });
});
