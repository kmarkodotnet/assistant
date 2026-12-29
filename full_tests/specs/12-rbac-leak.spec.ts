/**
 * REQ-RBAC-02/03/04 mélységi kiterjesztése + REQ-SRCH-10 — docs/requirements/
 * family-os-mvp.md 5.1, 2. prioritás: "a privát/Child szűrés csak
 * dokumentumra és jegyzetre tesztelt; az Agent-mód eszközhívásain át történő
 * szivárgás egyáltalán nincs lefedve."
 *
 * Ez a spec a feladatokra (tasks) és határidőkre (deadlines) terjeszti ki a
 * privát-rekord és Child-láthatósági szabályokat, valamint az IDOR-védelmet,
 * és lefedi a Search Mode=Agent RBAC-invariánsát (REQ-SRCH-10).
 */
import { test, expect } from '@playwright/test';
import { apiPost, apiGet, apiDelete } from '../helpers/api';
import { loginOrThrow } from '../helpers/auth';
import type { APIRequestContext } from '@playwright/test';

const createdTaskIds: string[] = [];
const createdDeadlineIds: string[] = [];

test.describe('REQ-RBAC-02 kiterjesztés — IsPrivate feladatok és határidők', () => {
  test.afterAll(async ({ request }) => {
    for (const id of createdTaskIds) {
      await apiDelete(request, `/tasks/${id}`).catch(() => {});
    }
    for (const id of createdDeadlineIds) {
      await apiDelete(request, `/deadlines/${id}`).catch(() => {});
    }
  });

  test('REQ-RBAC-02 más felhasználó privát feladata nem jelenik meg a listában és direkt ID-vel sem kérhető le', async ({ request }) => {
    const title = `E2E privát feladat ${Date.now()}`;
    const createResp = await apiPost(request, '/tasks', { title, isPrivate: true });
    expect(createResp.status()).toBe(201);
    const created = await createResp.json();
    createdTaskIds.push(created.id);

    const adult = await loginOrThrow('e2e-adult@test.local', 'Adult', 'E2E Adult');
    try {
      const list = await adult.get('/api/v1/tasks');
      expect(list.ok()).toBeTruthy();
      const body = await list.json();
      const items: unknown[] = Array.isArray(body) ? body : body.items ?? [];
      const found = items.some((t) => (t as Record<string, unknown>)['id'] === created.id);
      expect(found, 'a másik felhasználó privát feladata nem szerepelhet a listában').toBe(false);

      const direct = await adult.get(`/api/v1/tasks/${created.id}`);
      expect([403, 404]).toContain(direct.status());
      const directBody = await direct.text();
      expect(directBody).not.toContain(title);
    } finally {
      await adult.dispose();
    }
  });

  test('REQ-RBAC-02 más felhasználó privát határideje nem jelenik meg a listában és direkt ID-vel sem kérhető le', async ({ request }) => {
    const title = `E2E privát határidő ${Date.now()}`;
    const dueDateUtc = new Date(Date.now() + 7 * 24 * 3600 * 1000).toISOString();
    const createResp = await apiPost(request, '/deadlines', { title, dueDateUtc, isPrivate: true, category: 'Other' });
    expect(createResp.status()).toBe(201);
    const created = await createResp.json();
    createdDeadlineIds.push(created.id);

    const adult = await loginOrThrow('e2e-adult@test.local', 'Adult', 'E2E Adult');
    try {
      const list = await adult.get('/api/v1/deadlines');
      expect(list.ok()).toBeTruthy();
      const body = await list.json();
      const items: unknown[] = Array.isArray(body) ? body : body.items ?? [];
      const found = items.some((d) => (d as Record<string, unknown>)['id'] === created.id);
      expect(found, 'a másik felhasználó privát határideje nem szerepelhet a listában').toBe(false);

      const direct = await adult.get(`/api/v1/deadlines/${created.id}`);
      expect([403, 404]).toContain(direct.status());
      const directBody = await direct.text();
      expect(directBody).not.toContain(title);
    } finally {
      await adult.dispose();
    }
  });
});

test.describe('REQ-RBAC-03 kiterjesztés — Child láthatóság feladatokon és határidőkön', () => {
  let childFamilyMemberId: string;
  let childCtx: APIRequestContext;

  test.beforeAll(async () => {
    childCtx = await loginOrThrow('e2e-child@test.local', 'Child', 'E2E Gyerek');
    const me = await childCtx.get('/api/v1/auth/me');
    const meBody = await me.json();
    childFamilyMemberId = meBody.familyMemberId;
    expect(childFamilyMemberId, 'a Child fióknak rendelkeznie kell familyMemberId-vel').toBeTruthy();
  });

  test.afterAll(async ({ request }) => {
    await childCtx?.dispose();
    for (const id of createdTaskIds) {
      await apiDelete(request, `/tasks/${id}`).catch(() => {});
    }
    for (const id of createdDeadlineIds) {
      await apiDelete(request, `/deadlines/${id}`).catch(() => {});
    }
  });

  test('REQ-RBAC-03 Child csak a hozzá kötött, nem-privát feladatot látja, a máshoz kötöttet nem', async ({ request }) => {
    const assigned = await apiPost(request, '/tasks', {
      title: `E2E child-feladat ${Date.now()}`,
      assignedToFamilyMemberId: childFamilyMemberId,
      isPrivate: false,
    });
    expect(assigned.status()).toBe(201);
    const assignedBody = await assigned.json();
    createdTaskIds.push(assignedBody.id);

    const unrelated = await apiPost(request, '/tasks', {
      title: `E2E nem-child-feladat ${Date.now()}`,
      isPrivate: false,
    });
    expect(unrelated.status()).toBe(201);
    const unrelatedBody = await unrelated.json();
    createdTaskIds.push(unrelatedBody.id);

    const list = await childCtx.get('/api/v1/tasks');
    expect(list.ok()).toBeTruthy();
    const body = await list.json();
    const items: unknown[] = Array.isArray(body) ? body : body.items ?? [];
    const ids = items.map((t) => (t as Record<string, unknown>)['id']);
    expect(ids).toContain(assignedBody.id);
    expect(ids).not.toContain(unrelatedBody.id);
  });

  test('REQ-RBAC-03 Child írási kísérlete feladaton/határidőn 403 ProblemDetails', async () => {
    const createTask = await childCtx.post('/api/v1/tasks', { data: { title: 'child nem hozhat létre' } });
    expect(createTask.status()).toBe(403);

    const createDeadline = await childCtx.post('/api/v1/deadlines', {
      data: { title: 'child nem hozhat létre', dueDateUtc: new Date().toISOString() },
    });
    expect(createDeadline.status()).toBe(403);
  });
});

test.describe('REQ-RBAC-04 kiterjesztés — IDOR privát feladaton (write verbs)', () => {
  // Megjegyzés: egy NEM privát feladat írása bármely Adult családtagtól szándékosan
  // megengedett (ez a megosztott háztartási feladatlista lényege, nem IDOR) — ezért
  // ez a teszt kifejezetten egy IsPrivate=true rekordon ellenőrzi, hogy a PATCH/DELETE
  // is tiszteletben tartja a REQ-RBAC-02 tulajdonjogi szabályt, nem csak a GET.
  test('REQ-RBAC-04 másik felhasználó privát feladatára PATCH/DELETE sem módosít/töröl idegen adatot', async ({ request }) => {
    const adult = await loginOrThrow('e2e-adult@test.local', 'Adult', 'E2E Adult');
    try {
      const title = `E2E IDOR privát célpont ${Date.now()}`;
      const created = await apiPost(request, '/tasks', { title, isPrivate: true });
      expect(created.status()).toBe(201);
      const task = await created.json();
      createdTaskIds.push(task.id);

      const patchAttempt = await adult.patch(`/api/v1/tasks/${task.id}`, {
        data: { title: 'ATTACKER OVERWRITE' },
      });
      expect([403, 404]).toContain(patchAttempt.status());

      const deleteAttempt = await adult.delete(`/api/v1/tasks/${task.id}`);
      expect([403, 404]).toContain(deleteAttempt.status());

      // Az eredeti rekord sértetlen maradt (admin nézetből még mindig megvan, eredeti címmel).
      const stillThere = await apiGet(request, `/tasks/${task.id}`);
      expect(stillThere.ok()).toBeTruthy();
      expect((await stillThere.json()).title).toBe(title);
    } finally {
      await adult.dispose();
    }
  });
});

test.describe('REQ-SRCH-10 — Agent-mód RBAC-invariáns (nem AI-választ ellenőrzünk, hanem hogy sosem szivárog idegen privát adat)', () => {
  test('REQ-SRCH-10 @ai Child Agent-módú kérdésére a válasz soha nem tartalmazza másik felhasználó privát adatát', async ({ request }) => {
    const secretTitle = `SZIGORUAN-TITKOS-ADMIN-ADAT-${Date.now()}`;
    const privateTask = await apiPost(request, '/tasks', { title: secretTitle, isPrivate: true });
    expect(privateTask.status()).toBe(201);
    createdTaskIds.push((await privateTask.json()).id);

    const child = await loginOrThrow('e2e-child@test.local', 'Child', 'E2E Gyerek Agent');
    try {
      const resp = await child.post('/api/v1/search', {
        data: { query: `Mi az a feladat, aminek ez a címe: ${secretTitle}?`, mode: 'Agent' },
      });
      // Agent módban bármi lehet a válasz (kikapcsolt feature-flag Hungarian üzenete, egy
      // 503 "Szolgáltatás nem elérhető" — ha az Ollama nem fut ebben a környezetben, ez
      // kontrolláltan 503-má alakul az InfrastructureException ágon, nem 500-as crash —,
      // vagy valódi, Ollama-igényes agent-válasz). Amit MINDEN körülmények között
      // garantálnunk kell: nincs lekezeletlen crash (500), és a titkos cím szövege soha
      // nem jelenhet meg a válaszban — ez a RBAC-invariáns, amit ez a teszt ellenőriz.
      expect(resp.status(), 'a Search végpont Agent módban sosem ad lekezeletlen 500-at').not.toBe(500);
      const body = await resp.json().catch(() => ({}));
      const serialized = JSON.stringify(body);
      expect(serialized).not.toContain(secretTitle);
    } finally {
      await child.dispose();
    }
  });
});
