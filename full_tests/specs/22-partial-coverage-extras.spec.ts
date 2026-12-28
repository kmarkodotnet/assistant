/**
 * Részlegesen lefedett REQ-ek kiegészítése (family-os-mvp.md 5.1 "Részlegesen
 * lefedett" lista): REQ-FAM-04 (a szűrő ténylegesen szűkíti a listát, nem csak
 * jelen van), REQ-SRCH-01 (Mode=Filter ténylegesen szűr), REQ-ADMIN-03
 * (retry/cancel végpontok, nem csak a lista/queue-stats olvasása).
 */
import { test, expect } from '@playwright/test';
import { apiPost, apiGet, apiDelete } from '../helpers/api';
import { uploadTextDoc } from '../helpers/fixtures';

test.describe('REQ-FAM-04 — Családtag-szűrés ténylegesen szűkíti a listát', () => {
  test('REQ-FAM-04 GET /tasks?assignedToFamilyMemberId= csak a kiválasztott családtaghoz rendelt feladatokat adja', async ({ request }) => {
    const memberA = await apiPost(request, '/family-members', { displayName: `E2E FAM04 A ${Date.now()}`, relation: 'Other' });
    const memberB = await apiPost(request, '/family-members', { displayName: `E2E FAM04 B ${Date.now()}`, relation: 'Other' });
    const memberABody = await memberA.json();
    const memberBBody = await memberB.json();

    const taskA = await apiPost(request, '/tasks', { title: `E2E FAM04 feladat A ${Date.now()}`, assignedToFamilyMemberId: memberABody.id });
    const taskB = await apiPost(request, '/tasks', { title: `E2E FAM04 feladat B ${Date.now()}`, assignedToFamilyMemberId: memberBBody.id });
    const taskABody = await taskA.json();
    const taskBBody = await taskB.json();

    try {
      const filtered = await apiGet(request, `/tasks?assignedToFamilyMemberId=${memberABody.id}`);
      expect(filtered.ok()).toBeTruthy();
      const body = await filtered.json();
      const items: Record<string, unknown>[] = Array.isArray(body) ? body : body.items ?? [];
      const ids = items.map((t) => t['id']);
      expect(ids).toContain(taskABody.id);
      expect(ids, 'a szűrő ne adja vissza a MÁSIK családtaghoz rendelt feladatot').not.toContain(taskBBody.id);
    } finally {
      await apiDelete(request, `/tasks/${taskABody.id}`).catch(() => {});
      await apiDelete(request, `/tasks/${taskBBody.id}`).catch(() => {});
      await apiDelete(request, `/family-members/${memberABody.id}`).catch(() => {});
      await apiDelete(request, `/family-members/${memberBBody.id}`).catch(() => {});
    }
  });
});

test.describe('REQ-SRCH-01 — Mode=Filter ténylegesen szűkít entitástípusra', () => {
  test('REQ-SRCH-01 Mode=Filter EntityTypes=["tasks"] csak feladat-típusú találatot ad', async ({ request }) => {
    const title = `E2E SRCH01 szűrt feladat ${Date.now()}`;
    const task = await apiPost(request, '/tasks', { title });
    const taskBody = await task.json();

    try {
      const resp = await request.post('/api/v1/search', {
        data: { query: title, mode: 'Filter', entityTypes: ['tasks'] },
      });
      expect(resp.ok()).toBeTruthy();
      const body = await resp.json();
      const hits: Record<string, unknown>[] = body.hits ?? [];
      for (const hit of hits) {
        expect(String(hit['entityType']).toLowerCase()).toBe('task');
      }
    } finally {
      await apiDelete(request, `/tasks/${taskBody.id}`).catch(() => {});
    }
  });
});

test.describe('REQ-ADMIN-03 — AI-jobok retry/cancel (nem csak olvasás)', () => {
  test('REQ-ADMIN-03 @ai egy Failed AI-jobon a retry végpont elfogadja a kérést, nem crashel', async ({ request }) => {
    test.setTimeout(90_000);
    const docId = await uploadTextDoc(request, 'REQ-ADMIN-03 retry teszt dokumentum.');

    let jobId: string | undefined;
    const deadline = Date.now() + 60_000;
    while (Date.now() < deadline && !jobId) {
      const jobs = await apiGet(request, '/ai-jobs?status=Failed');
      if (jobs.ok()) {
        const body = await jobs.json();
        const items: Record<string, unknown>[] = Array.isArray(body) ? body : body.items ?? [];
        const match = items.find((j) => j['documentId'] === docId);
        if (match) jobId = match['id'] as string;
      }
      if (!jobId) await new Promise((r) => setTimeout(r, 3_000));
    }

    test.skip(!jobId, 'Ebben a futásban nem keletkezett Failed AI-job erre a dokumentumra (pl. ha mégis elérhető volt egy Ollama).');

    const retry = await apiPost(request, `/ai-jobs/${jobId}/retry`);
    expect(retry.status(), 'a retry hívás sosem adhat lekezeletlen 500-at').not.toBe(500);

    await apiDelete(request, `/documents/${docId}`).catch(() => {});
  });

  test('REQ-ADMIN-03 nemlétező AI-job cancel-je 404-et ad, nem 500-at', async ({ request }) => {
    const resp = await apiPost(request, `/ai-jobs/${crypto.randomUUID()}/cancel`);
    expect(resp.status()).toBe(404);
  });
});
