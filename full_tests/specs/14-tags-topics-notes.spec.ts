/**
 * REQ-DOC-06, REQ-NOTE-03, REQ-TAG-01, REQ-TAG-02 — címke/téma-kapcsolás
 * dokumentumon és jegyzeten, címke-CRUD, téma-fa adminisztráció
 * (docs/requirements/family-os-mvp.md 5.1).
 */
import { test, expect } from '@playwright/test';
import { apiPost, apiGet, apiDelete, apiPatch } from '../helpers/api';
import { uploadTextDoc } from '../helpers/fixtures';

test.describe('REQ-DOC-06 — Címke- és téma-kapcsolás dokumentumra', () => {
  let docId: string;
  let tagId: string;
  let topicId: string;

  test.beforeAll(async ({ request }) => {
    docId = await uploadTextDoc(request, 'REQ-DOC-06 teszt dokumentum tartalma.');

    const tagResp = await apiPost(request, '/tags', { name: `e2e-doc06-${Date.now()}` });
    expect(tagResp.status()).toBe(201);
    tagId = (await tagResp.json()).id;

    const topicResp = await apiPost(request, '/topics', {
      name: `E2E DOC06 téma ${Date.now()}`,
      slug: `e2e-doc06-${Date.now()}`,
    });
    expect(topicResp.status()).toBe(201);
    topicId = (await topicResp.json()).id;
  });

  test.afterAll(async ({ request }) => {
    await apiDelete(request, `/documents/${docId}`).catch(() => {});
    await apiDelete(request, `/tags/${tagId}?force=true`).catch(() => {});
    await apiDelete(request, `/topics/${topicId}`).catch(() => {});
  });

  test('REQ-DOC-06 címke hozzáadása dokumentumhoz, ismételt hozzáadás nem duplikál', async ({ request }) => {
    const first = await apiPost(request, `/documents/${docId}/tags`, { tagId });
    expect(first.ok()).toBeTruthy();

    const second = await apiPost(request, `/documents/${docId}/tags`, { tagId });
    expect(second.ok()).toBeTruthy();

    const doc = await apiGet(request, `/documents/${docId}`);
    const body = await doc.json();
    const tagIds: string[] = (body.tags ?? []).map((t: Record<string, unknown>) => t['id'] ?? t['tagId']);
    const occurrences = tagIds.filter((t) => t === tagId).length;
    expect(occurrences, 'a már kapcsolt címke ismételt hozzáadása nem hozhat létre duplikátumot').toBeLessThanOrEqual(1);
  });

  test('REQ-DOC-06 téma hozzáadása és leválasztása dokumentumról működik (M:N)', async ({ request }) => {
    const add = await apiPost(request, `/documents/${docId}/topics`, { topicId });
    expect(add.ok()).toBeTruthy();

    const remove = await apiDelete(request, `/documents/${docId}/topics/${topicId}`);
    expect(remove.status()).toBe(204);
  });

  test('REQ-DOC-06 címke leválasztása dokumentumról (DELETE /tags/{tagId}) — jelenleg nincs implementálva', async ({ request }) => {
    await apiPost(request, `/documents/${docId}/tags`, { tagId });
    const remove = await apiDelete(request, `/documents/${docId}/tags/${tagId}`);
    // Spec (REQ-DOC-06): "POST/DELETE /api/v1/documents/{id}/tags[/{tagId}] ...
    // kezeli a M:N kapcsolatot." A kódban a DELETE explicit stub (501, "still out
    // of scope (T-CBE-17)", DocumentsModule.cs:140) — lásd docs/qa/bugs-2026-12-28.md BUG-9.
    expect(remove.status()).toBe(204);
  });
});

test.describe('REQ-NOTE-03 — Címke- és téma-kapcsolás jegyzetre', () => {
  let noteId: string;
  let tagId: string;
  let topicId: string;

  test.beforeAll(async ({ request }) => {
    const noteResp = await apiPost(request, '/notes', {
      title: `E2E NOTE-03 jegyzet ${Date.now()}`,
      body: 'Jegyzet törzsszövege a címke/téma-kapcsolás teszteléséhez.',
    });
    expect(noteResp.status()).toBe(201);
    noteId = (await noteResp.json()).id;

    const tagResp = await apiPost(request, '/tags', { name: `e2e-note03-${Date.now()}` });
    tagId = (await tagResp.json()).id;

    const topicResp = await apiPost(request, '/topics', {
      name: `E2E NOTE03 téma ${Date.now()}`,
      slug: `e2e-note03-${Date.now()}`,
    });
    topicId = (await topicResp.json()).id;
  });

  test.afterAll(async ({ request }) => {
    await apiDelete(request, `/notes/${noteId}`).catch(() => {});
    await apiDelete(request, `/tags/${tagId}?force=true`).catch(() => {});
    await apiDelete(request, `/topics/${topicId}`).catch(() => {});
  });

  test('REQ-NOTE-03 címke hozzáadása/eltávolítása jegyzeten', async ({ request }) => {
    const add = await apiPost(request, `/notes/${noteId}/tags`, { tagId });
    expect(add.ok()).toBeTruthy();

    const remove = await apiDelete(request, `/notes/${noteId}/tags/${tagId}`);
    expect(remove.status()).toBe(204);
  });

  test('REQ-NOTE-03 téma hozzáadása/eltávolítása jegyzeten', async ({ request }) => {
    const add = await apiPost(request, `/notes/${noteId}/topics`, { topicId });
    expect(add.ok()).toBeTruthy();

    const remove = await apiDelete(request, `/notes/${noteId}/topics/${topicId}`);
    expect(remove.status()).toBe(204);
  });
});

test.describe('REQ-TAG-01 — Címke CRUD és normalizált duplikátum-kezelés', () => {
  const createdTagIds: string[] = [];

  test.afterAll(async ({ request }) => {
    for (const id of createdTagIds) {
      await apiDelete(request, `/tags/${id}?force=true`).catch(() => {});
    }
  });

  test('REQ-TAG-01 azonos nevű (eltérő írásmódú) címke nem hoz létre duplikátumot', async ({ request }) => {
    const name = `E2E-Duplikatum-${Date.now()}`;
    const first = await apiPost(request, '/tags', { name });
    expect(first.status()).toBe(201);
    const firstBody = await first.json();
    createdTagIds.push(firstBody.id);

    const second = await apiPost(request, '/tags', { name: name.toUpperCase() });
    expect(second.ok()).toBeTruthy();
    const secondBody = await second.json();
    expect(secondBody.id, 'normalizált (kis/nagybetű-független) összehasonlítás alapján ugyanazt a címkét kell visszaadnia').toBe(firstBody.id);
  });

  test('REQ-TAG-01 GET /tags listázza a címkéket (autocomplete-forrás)', async ({ request }) => {
    const resp = await apiGet(request, '/tags');
    expect(resp.ok()).toBeTruthy();
    const body = await resp.json();
    const items: unknown[] = Array.isArray(body) ? body : body.items ?? [];
    expect(Array.isArray(items)).toBeTruthy();
  });

  test('REQ-TAG-01 PATCH módosítja a címke nevét/színét', async ({ request }) => {
    const created = await apiPost(request, '/tags', { name: `E2E-Patch-${Date.now()}` });
    const body = await created.json();
    createdTagIds.push(body.id);

    const patched = await apiPatch(request, `/tags/${body.id}`, { color: '#ff00ff' });
    expect(patched.ok()).toBeTruthy();
  });
});

test.describe('REQ-TAG-02 — Téma-fa megtekintése és adminisztrációja', () => {
  test('REQ-TAG-02 GET /topics hierarchikus témafát ad vissza', async ({ request }) => {
    const resp = await apiGet(request, '/topics');
    expect(resp.ok()).toBeTruthy();
    const body = await resp.json();
    const items: unknown[] = Array.isArray(body) ? body : body.items ?? [];
    expect(Array.isArray(items)).toBeTruthy();
    // Megjegyzés (REQ-TAG-03): ez a friss E2E-adatbázis nincs előre feltöltve
    // témákkal, ezért itt csak a válasz SZERKEZETÉT ellenőrizzük (tömb/fa), nem
    // a tartalmát — a zárt halmazú AI-osztályozás tényleges viselkedése Ollama
    // nélkül ebben a környezetben nem verifikálható (lásd záróriport).
  });

  test('REQ-TAG-02 Admin létrehozhat és törölhet (levél-)témát', async ({ request }) => {
    const created = await apiPost(request, '/topics', {
      name: `E2E téma ${Date.now()}`,
      slug: `e2e-tema-${Date.now()}`,
    });
    expect(created.status()).toBe(201);
    const body = await created.json();

    const deleted = await apiDelete(request, `/topics/${body.id}`);
    expect(deleted.status()).toBe(204);
  });
});

test.describe('REQ-TAG-01/02 — törlési hibaágak (nem hagyhatnak árva kapcsolatot / nem 500-azhatnak)', () => {
  test('REQ-TAG-01 nemlétező címke törlése 404-et ad, nem 500-at', async ({ request }) => {
    const resp = await apiDelete(request, `/tags/${crypto.randomUUID()}?force=true`);
    // Lásd docs/qa/bugs-2026-12-28.md BUG-9: a handler plain KeyNotFoundException-t dob,
    // amit a middleware 500-ra képez le, nem 404-re.
    expect(resp.status()).toBe(404);
  });

  test('REQ-TAG-02 gyermekkel rendelkező téma törlése 409-et ad, nem 500-at', async ({ request }) => {
    const parent = await apiPost(request, '/topics', {
      name: `E2E szülő téma ${Date.now()}`,
      slug: `e2e-szulo-${Date.now()}`,
    });
    const parentBody = await parent.json();
    const child = await apiPost(request, '/topics', {
      name: `E2E gyermek téma ${Date.now()}`,
      slug: `e2e-gyermek-${Date.now()}`,
      parentId: parentBody.id,
    });
    const childBody = await child.json();

    const deleteParent = await apiDelete(request, `/topics/${parentBody.id}`);
    // Spec (REQ-TAG-02): "Használatban lévő téma törlése nem hagy árva kapcsolatot
    // (tiltás vagy kaszkád-kezelés)." — elvárt: tiltás 409-cel.
    expect(deleteParent.status()).toBe(409);

    await apiDelete(request, `/topics/${childBody.id}`).catch(() => {});
    if (deleteParent.status() !== 204) {
      await apiDelete(request, `/topics/${parentBody.id}`).catch(() => {});
    }
  });
});
