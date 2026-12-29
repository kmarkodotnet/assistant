/**
 * REQ-DOC-04 (eredeti fájl letöltése, path traversal védelem),
 * REQ-DOC-07 (dokumentum-chat), REQ-DOC-08 (kinyert szöveg kézi korrekciója).
 */
import { test, expect } from '@playwright/test';
import { apiGet, apiPatch, apiDelete } from '../helpers/api';
import { uploadTextDoc } from '../helpers/fixtures';
import { loginOrThrow } from '../helpers/auth';
import type { APIRequestContext } from '@playwright/test';

/** Megvárja, amíg a DocumentText rekord létrejön (szövegkinyerés kész — ehhez nem kell Ollama). */
async function waitForExtractedText(request: APIRequestContext, docId: string, timeoutMs = 30_000): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const resp = await apiGet(request, `/documents/${docId}/text`);
    if (resp.ok()) return;
    await new Promise((r) => setTimeout(r, 1_500));
  }
  throw new Error(`DocumentText nem jött létre ${timeoutMs}ms alatt a(z) ${docId} dokumentumhoz`);
}

test.describe('REQ-DOC-04 — Eredeti fájl letöltése/megnyitása', () => {
  let docId: string;

  test.beforeAll(async ({ request }) => {
    docId = await uploadTextDoc(request, 'REQ-DOC-04 letöltési teszt tartalom.');
  });

  test.afterAll(async ({ request }) => {
    await apiDelete(request, `/documents/${docId}`).catch(() => {});
  });

  test('REQ-DOC-04 GET /{id}/content helyes Content-Type-tal adja vissza az eredeti bájtokat', async ({ request }) => {
    const resp = await apiGet(request, `/documents/${docId}/content`);
    expect(resp.ok()).toBeTruthy();
    expect(resp.headers()['content-type']).toMatch(/text\/plain/i);
    const text = await resp.text();
    expect(text).toContain('REQ-DOC-04 letöltési teszt tartalom.');
  });

  test('REQ-DOC-04 másik felhasználó privát dokumentumának tartalma nem kérhető le', async ({ request }) => {
    const privateResp = await uploadTextDoc(request, 'Privát tartalom, amit más nem láthat.');
    const patch = await apiPatch(request, `/documents/${privateResp}`, { isPrivate: true });
    expect(patch.ok()).toBeTruthy();

    const adult = await loginOrThrow('e2e-adult@test.local', 'Adult', 'E2E Adult');
    try {
      const resp = await adult.get(`/api/v1/documents/${privateResp}/content`);
      expect([403, 404]).toContain(resp.status());
    } finally {
      await adult.dispose();
      await apiDelete(request, `/documents/${privateResp}`).catch(() => {});
    }
  });

  test('REQ-DOC-04 nem-guid azonosítóra 404 (a {id:guid} route-constraint véd, nem szolgál ki fájlrendszerbeli útvonalat)', async ({ request }) => {
    const resp = await apiGet(request, '/documents/not-a-valid-guid-etc-passwd/content');
    expect(resp.status()).toBe(404);
  });

  test('REQ-DOC-04 kódolt path-traversal szegmens nem 2xx-et ad és nem szivárogtat fájltartalmat', async ({ request }) => {
    const resp = await apiGet(request, `/documents/${encodeURIComponent('../../../../etc/passwd')}/content`);
    expect(resp.ok()).toBeFalsy();
    const body = await resp.text();
    expect(body).not.toMatch(/root:.*:0:0:/); // /etc/passwd tartalmának jellegzetes mintája
  });
});

test.describe('REQ-DOC-07 — Dokumentum-chat (detail-oldali kérdezés)', () => {
  let docId: string;

  test.beforeAll(async ({ request }) => {
    docId = await uploadTextDoc(
      request,
      'A kutya neve Bodri. Bodri egy magyar vizsla. A következő állatorvosi vizit 2027. március 3-án lesz.'
    );
  });

  test.afterAll(async ({ request }) => {
    await apiDelete(request, `/documents/${docId}`).catch(() => {});
  });

  test('REQ-DOC-07 a dokumentum-chat strukturált választ ad, és nem omlik össze Ollama nélkül sem', async ({ request }) => {
    test.setTimeout(60_000);
    const resp = await request.post(`/api/v1/documents/${docId}/ask`, {
      data: { question: 'Mi a kutya neve?' },
    });
    // Ollama nélkül ez a végpont vagy 200-at ad (ha a kérdés-válasz réteg
    // gracefully degradál / nincs szükség LLM-re az egyszerű lekérdezéshez),
    // vagy 503-at (InfrastructureException — az Ollama nem elérhető); 500
    // (lekezeletlen crash) viszont semmiképp nem elfogadható.
    expect(resp.status(), 'a dokumentum-chat sosem adhat lekezeletlen 500-at').not.toBe(500);
    if (resp.ok()) {
      const body = await resp.json();
      expect(typeof body).toBe('object');
    }
  });
});

test.describe('REQ-DOC-08 — Kinyert szöveg kézi korrekciója', () => {
  let docId: string;

  test.beforeAll(async ({ request }) => {
    docId = await uploadTextDoc(request, 'Eredeti, hibásan felismert szöveg.');
    await waitForExtractedText(request, docId);
  });

  test.afterAll(async ({ request }) => {
    await apiDelete(request, `/documents/${docId}`).catch(() => {});
  });

  test('REQ-DOC-08 a kinyert szöveg kézzel javítható, és a javítás megjelenik a GET /text válaszban', async ({ request }) => {
    const corrected = 'Kézzel javított, helyes szöveg.';
    const patch = await apiPatch(request, `/documents/${docId}/text`, { content: corrected });
    expect(patch.ok()).toBeTruthy();

    const text = await apiGet(request, `/documents/${docId}/text`);
    expect(text.ok()).toBeTruthy();
    const body = await text.json();
    const extracted = body.content ?? body.extractedText ?? body.text;
    expect(extracted).toBe(corrected);
  });

  test('REQ-DOC-08 Child szerepkör nem javíthatja a kinyert szöveget (403)', async () => {
    const child = await loginOrThrow('e2e-child@test.local', 'Child', 'E2E Gyerek');
    try {
      const resp = await child.patch(`/api/v1/documents/${docId}/text`, {
        data: { content: 'Child nem írhatja felül.' },
      });
      expect(resp.status()).toBe(403);
    } finally {
      await child.dispose();
    }
  });
});
