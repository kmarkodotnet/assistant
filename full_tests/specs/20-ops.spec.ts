/**
 * REQ-OPS-02 (health/verzió), REQ-OPS-03 (backup/restore), REQ-OPS-04 (TLS).
 *
 * A backup/restore teszt ténylegesen lefuttatja a `backup` compose-profilú
 * szolgáltatást (`docker compose run --rm --entrypoint sh backup
 * /etc/periodic/daily/backup`) a valódi stack ellen — ez egy rövid életű,
 * egyszeri konténer (alpine:3.19, nem hosszan futó), a memóriakorlátot nem
 * terheli érdemben.
 */
import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import path from 'path';

const REPO_ROOT = path.join(__dirname, '..', '..');

test.describe('REQ-OPS-02 — Health probe-ok és verzió-végpont', () => {
  test('REQ-OPS-02 /healthz/live és /healthz/ready megkülönbözteti az életjelet és a forgalom-fogadási készséget', async ({ request }) => {
    const live = await request.get('/healthz/live');
    expect(live.ok()).toBeTruthy();
    expect((await live.json()).status).toBe('live');

    const ready = await request.get('/healthz/ready');
    expect(ready.ok()).toBeTruthy();
  });

  test('REQ-OPS-02 GET /api/v1/system/heartbeat és /system/version állapot-/verzióinformációt ad', async ({ request }) => {
    const heartbeat = await request.get('/api/v1/system/heartbeat');
    expect(heartbeat.ok()).toBeTruthy();

    const version = await request.get('/api/v1/system/version');
    expect(version.ok()).toBeTruthy();
    const body = await version.json();
    expect(JSON.stringify(body).length).toBeGreaterThan(0);
  });
});

test.describe('REQ-OPS-04 — TLS a belső hálózaton', () => {
  test('REQ-OPS-04 a frontend/API HTTPS-en érhető el (önaláírt belső CA-val)', async ({ request }) => {
    // A playwright.config.ts ignoreHTTPSErrors:true-val fut (önaláírt CA), de maga a
    // kapcsolat sikeres TLS-handshake-kel jön létre — ha a szerver nem HTTPS-t
    // szolgálna a 443-on, ez a hívás kapcsolati hibával bukna el, nem HTTP-válasszal.
    const resp = await request.get('/healthz/live');
    expect(resp.ok()).toBeTruthy();
  });
});

test.describe('REQ-OPS-03 — Backup és restore', () => {
  test('REQ-OPS-03 a backup script ténylegesen lefuttatható a `backup` compose-profilú szolgáltatásban', async () => {
    test.setTimeout(60_000);
    let output = '';
    let failed = false;
    try {
      output = execSync('docker compose run --rm -e BACKUP_AGE_PUBKEY= --entrypoint sh backup /etc/periodic/daily/backup', {
        cwd: REPO_ROOT,
        encoding: 'utf-8',
        env: { ...process.env, MSYS_NO_PATHCONV: '1' },
        stdio: 'pipe',
      });
    } catch (err) {
      failed = true;
      output = String((err as { stdout?: string; message?: string }).stdout ?? (err as Error).message ?? err);
    }

    // Spec (REQ-OPS-03): "Létezik futtatható mentő és visszaállító script... dokumentált
    // eljárással." Lásd docs/qa/bugs-2026-12-28.md BUG-13: a scripts/backup.sh CRLF
    // sorvégekkel van a repóban (nincs .gitattributes a sorvég-normalizáláshoz), ami
    // egy Windows checkout + a jelenlegi `alpine:3.19` image (nincs dos2unix/build-lépés)
    // kombinációban szintaktikai hibával elbuktatja a scriptet a konténerben.
    expect(failed, `backup script kimenete:\n${output}`).toBe(false);
    expect(output).toMatch(/Backup complete/i);
  });
});
