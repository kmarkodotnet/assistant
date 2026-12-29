/**
 * REQ-REM-01/02/05/07 — emlékeztető-horgony, esedékes kiküldés + catch-up,
 * e-mail csatorna ellenállóképesség, RRULE-ismétlődés
 * (docs/requirements/family-os-mvp.md 5.1, 3. prioritás).
 *
 * `DueReminderDispatcher` 1 percenként pollol (hardcoded, lásd kutatási
 * jegyzet), ezért ezek a tesztek valós várakozást igényelnek — ezért külön
 * `test.setTimeout`-tal futnak. A catch-up teszt a workers konténert
 * ténylegesen leállítja/elindítja `docker compose`-on keresztül, hogy a
 * "nem 24/7 üzem" forgatókönyvet hitelesen reprodukálja.
 */
import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import { apiPost, apiGet, apiDelete } from '../helpers/api';
import path from 'path';

const REPO_ROOT = path.join(__dirname, '..', '..');
const createdReminderIds: string[] = [];

async function waitForStatus(
  request: Parameters<typeof apiGet>[0],
  reminderId: string,
  expectedStatuses: string[],
  timeoutMs: number
): Promise<string> {
  const deadline = Date.now() + timeoutMs;
  let last = '';
  while (Date.now() < deadline) {
    const resp = await apiGet(request, `/reminders/${reminderId}`);
    if (resp.ok()) {
      const body = await resp.json();
      last = body.status;
      if (expectedStatuses.includes(last)) return last;
    }
    await new Promise((r) => setTimeout(r, 5_000));
  }
  return last;
}

test.describe('REQ-REM-01 — horgony-szabály (legfeljebb egy: feladat VAGY határidő VAGY egyik sem)', () => {
  test.afterAll(async ({ request }) => {
    for (const id of createdReminderIds) {
      await apiDelete(request, `/reminders/${id}`).catch(() => {});
    }
  });

  test('REQ-REM-01 két horgony (feladat ÉS határidő) egyidejű megadása 400 ProblemDetails', async ({ request }) => {
    const task = await apiPost(request, '/tasks', { title: `E2E REM-01 task ${Date.now()}` });
    const deadline = await apiPost(request, '/deadlines', {
      title: `E2E REM-01 deadline ${Date.now()}`,
      dueDateUtc: new Date(Date.now() + 86_400_000).toISOString(),
    });
    const taskBody = await task.json();
    const deadlineBody = await deadline.json();

    const resp = await apiPost(request, '/reminders', {
      taskId: taskBody.id,
      deadlineId: deadlineBody.id,
      triggerUtc: new Date(Date.now() + 3_600_000).toISOString(),
    });
    expect(resp.status()).toBe(400);

    await apiDelete(request, `/tasks/${taskBody.id}`).catch(() => {});
    await apiDelete(request, `/deadlines/${deadlineBody.id}`).catch(() => {});
  });

  test('REQ-REM-01 nulla horgony érvényes bemenet: az emlékeztető önállóan (standalone) jön létre', async ({ request }) => {
    const resp = await apiPost(request, '/reminders', {
      triggerUtc: new Date(Date.now() + 3_600_000).toISOString(),
    });
    expect(resp.status()).toBe(201);
    const body = await resp.json();
    expect(body.taskId ?? null).toBeNull();
    expect(body.deadlineId ?? null).toBeNull();
    expect(body.status).toBe('Scheduled');
    createdReminderIds.push(body.id);
  });
});

test.describe('REQ-REM-02 — esedékes emlékeztetők kiküldése és catch-up újraindítás után', () => {
  test.afterAll(async ({ request }) => {
    for (const id of createdReminderIds) {
      await apiDelete(request, `/reminders/${id}`).catch(() => {});
    }
  });

  test('REQ-REM-02 esedékessé vált emlékeztető a soron következő pollingban (kb. 1 percen belül) kiküldésre kerül', async ({ request }) => {
    test.setTimeout(150_000);
    const resp = await apiPost(request, '/reminders', {
      triggerUtc: new Date(Date.now() + 10_000).toISOString(),
    });
    expect(resp.status()).toBe(201);
    const body = await resp.json();
    createdReminderIds.push(body.id);

    const finalStatus = await waitForStatus(request, body.id, ['Fired', 'Acknowledged'], 120_000);
    expect(finalStatus, 'az emlékeztetőnek Fired állapotba kellett kerülnie a dispatcher pollingja után').toBe('Fired');
  });

  test('REQ-REM-02 catch-up: a workers leállása alatt esedékessé vált emlékeztető az újraindulás után tüzel, nem vész el', async ({ request }) => {
    test.setTimeout(180_000);

    // Egy, a mostanihoz közeli jövőbeli időpont — a validátor (CreateReminderCommandValidator)
    // csak a múltbeli (>5 perc) triggerUtc-t utasítja el, ezért a "lecsúszást" a workers
    // leállításával szimuláljuk, nem múltbeli triggerUtc-vel.
    const resp = await apiPost(request, '/reminders', {
      triggerUtc: new Date(Date.now() + 5_000).toISOString(),
    });
    expect(resp.status()).toBe(201);
    const body = await resp.json();
    createdReminderIds.push(body.id);

    execSync('docker compose stop workers', { cwd: REPO_ROOT, stdio: 'pipe' });
    // Megvárjuk, hogy a triggerUtc múltbeli legyen, miközben a worker biztosan áll.
    await new Promise((r) => setTimeout(r, 10_000));

    const whileDown = await apiGet(request, `/reminders/${body.id}`);
    expect((await whileDown.json()).status, 'workers leállítva: még nem tüzelhetett').toBe('Scheduled');

    execSync('docker compose start workers', { cwd: REPO_ROOT, stdio: 'pipe' });

    const finalStatus = await waitForStatus(request, body.id, ['Fired', 'Acknowledged'], 150_000);
    expect(
      finalStatus,
      'a workers újraindulása után a lecsúszott emlékeztetőnek tüzelnie kellett (NFR-OPS-02: egyetlen aktív emlékeztető sem vész el)'
    ).toBe('Fired');
  });
});

test.describe('REQ-REM-05 — e-mail csatorna: SMTP-hiba nem blokkolja a kiküldést', () => {
  test.afterAll(async ({ request }) => {
    for (const id of createdReminderIds) {
      await apiDelete(request, `/reminders/${id}`).catch(() => {});
    }
  });

  test('REQ-REM-05 Email csatornájú emlékeztető SMTP nélkül is Fired állapotba kerül (nem Failed, nem vész el)', async ({ request }) => {
    test.setTimeout(150_000);
    const resp = await apiPost(request, '/reminders', {
      channel: 'Email',
      triggerUtc: new Date(Date.now() + 10_000).toISOString(),
    });
    expect(resp.status()).toBe(201);
    const body = await resp.json();
    expect(body.channel).toBe('Email');
    createdReminderIds.push(body.id);

    const finalStatus = await waitForStatus(request, body.id, ['Fired', 'Acknowledged', 'Failed'], 120_000);
    expect(
      finalStatus,
      'az SMTP-hiba (ha a stackben nincs SMTP konfigurálva) nem eredményezhet Failed állapotot vagy elveszett emlékeztetőt'
    ).toBe('Fired');
  });
});

test.describe('REQ-REM-07 — ismétlődő emlékeztető (iCalendar RRULE)', () => {
  test.afterAll(async ({ request }) => {
    for (const id of createdReminderIds) {
      await apiDelete(request, `/reminders/${id}`).catch(() => {});
    }
  });

  test('REQ-REM-07 érvényes RRULE elfogadásra kerül és változatlanul tárolódik', async ({ request }) => {
    const resp = await apiPost(request, '/reminders', {
      rruleExpression: 'FREQ=MONTHLY;BYMONTHDAY=1',
      triggerUtc: new Date(Date.now() + 3_600_000).toISOString(),
    });
    expect(resp.status()).toBe(201);
    const body = await resp.json();
    expect(body.rruleExpression).toBe('FREQ=MONTHLY;BYMONTHDAY=1');
    createdReminderIds.push(body.id);
  });

  test('REQ-REM-07 érvénytelen RRULE kifejezésre 400 ProblemDetails, emlékeztető nem jön létre', async ({ request }) => {
    const resp = await apiPost(request, '/reminders', {
      rruleExpression: 'EZ-NEM-EGY-ERVENYES-RRULE-KIFEJEZES',
      triggerUtc: new Date(Date.now() + 3_600_000).toISOString(),
    });
    // Spec: "érvénytelen kifejezés 400 ProblemDetails, emlékeztető nem jön létre."
    // Lásd docs/qa/bugs-2026-12-28.md BUG-8: a validáció ténylegesen csak a
    // kiküldéskor (DueReminderDispatcher → IcalRecurrenceEvaluator) fut le, a
    // létrehozáskor nem — ezért ez a teszt pirosan várható.
    expect(resp.status()).toBe(400);
    if (resp.status() === 201) {
      createdReminderIds.push((await resp.json()).id);
    }
  });
});
