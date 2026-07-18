import { describe, it, expect, vi, beforeEach } from 'vitest';
import { signal } from '@angular/core';
import { FirstRunWizardPage } from './first-run-wizard.page';

// NOTE: this project's vitest setup does not bootstrap TestBed (see notifications.page.spec.ts
// / settings-system.page.spec.ts) — the wizard's decision logic (startDiscovery/submitManual/
// onQrDecoded/tryConnect) is tested by invoking the real prototype methods against a
// hand-built fake `this`. Camera/jsQR plumbing (startQrScan/stopQrScan) is intentionally
// NOT exercised here — jsdom has no `getUserMedia`; that path needs a real
// device/emulator run (flagged in the closing report).

function makeFakeCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    setup: {
      discoverViaMdns: vi.fn(),
      buildCandidateUrl: vi.fn((host: string) => `https://${host}`),
      testConnection: vi.fn(),
      commit: vi.fn(),
    },
    router: { navigateByUrl: vi.fn() },
    step: signal<'searching' | 'manual' | 'qr'>('searching'),
    testing: signal(false),
    errorMessage: signal<string | null>(null),
    manualForm: { invalid: false, getRawValue: () => ({ serverUrl: '192.168.1.50' }) },
    stopQrScan: vi.fn(),
    startQrScan: vi.fn(),
    ...overrides,
  };
  ctx['startDiscovery'] = FirstRunWizardPage.prototype.startDiscovery.bind(ctx);
  ctx['goToManual'] = FirstRunWizardPage.prototype.goToManual.bind(ctx);
  ctx['goToQr'] = FirstRunWizardPage.prototype.goToQr.bind(ctx);
  ctx['submitManual'] = FirstRunWizardPage.prototype.submitManual.bind(ctx);
  ctx['onQrDecoded'] = FirstRunWizardPage.prototype.onQrDecoded.bind(ctx);
  ctx['tryConnect'] = (FirstRunWizardPage.prototype as unknown as { tryConnect: (...a: unknown[]) => Promise<void> }).tryConnect.bind(ctx);
  return ctx as unknown as {
    setup: { discoverViaMdns: ReturnType<typeof vi.fn>; buildCandidateUrl: ReturnType<typeof vi.fn>; testConnection: ReturnType<typeof vi.fn>; commit: ReturnType<typeof vi.fn> };
    router: { navigateByUrl: ReturnType<typeof vi.fn> };
    step: ReturnType<typeof signal<'searching' | 'manual' | 'qr'>>;
    testing: ReturnType<typeof signal<boolean>>;
    errorMessage: ReturnType<typeof signal<string | null>>;
    manualForm: { invalid: boolean; getRawValue: () => { serverUrl: string } };
    stopQrScan: ReturnType<typeof vi.fn>;
    startQrScan: ReturnType<typeof vi.fn>;
    startDiscovery: () => Promise<void>;
    goToManual: (message?: string) => void;
    goToQr: () => void;
    submitManual: () => Promise<void>;
    onQrDecoded: (text: string) => Promise<void>;
  };
}

describe('FirstRunWizardPage — M3.3 fallback-lánc döntési logika', () => {
  beforeEach(() => vi.clearAllMocks());

  describe('startDiscovery (mDNS-lépés)', () => {
    it('sikeres mDNS-találat + elérhető szerver → commit és navigálás a dashboardra', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockResolvedValue('https://192.168.1.50');
      ctx.setup.testConnection.mockResolvedValue(true);

      await ctx.startDiscovery();

      expect(ctx.setup.commit).toHaveBeenCalledWith('https://192.168.1.50');
      expect(ctx.router.navigateByUrl).toHaveBeenCalledWith('/');
      expect(ctx.testing()).toBe(false);
    });

    it('nincs mDNS-találat (null) → átvált "manual" lépésre, hibaüzenettel, NEM hívja a commitot', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockResolvedValue(null);

      await ctx.startDiscovery();

      expect(ctx.step()).toBe('manual');
      expect(ctx.errorMessage()).toContain('Nem található');
      expect(ctx.setup.commit).not.toHaveBeenCalled();
      expect(ctx.setup.testConnection).not.toHaveBeenCalled();
    });

    it('mDNS talál egy címet, de az nem válaszol → átvált "manual"-ra, más hibaüzenettel', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockResolvedValue('https://192.168.1.50');
      ctx.setup.testConnection.mockResolvedValue(false);

      await ctx.startDiscovery();

      expect(ctx.step()).toBe('manual');
      expect(ctx.errorMessage()).toContain('nem válaszol');
      expect(ctx.setup.commit).not.toHaveBeenCalled();
      expect(ctx.router.navigateByUrl).not.toHaveBeenCalled();
    });

    it('kezdetben "searching" állapotra állítja a step-et, mielőtt a discovery lefutna', () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockReturnValue(new Promise(() => {})); // sosem oldódik fel
      void ctx.startDiscovery();
      expect(ctx.step()).toBe('searching');
    });
  });

  describe('submitManual (kézi IP-megadás lépés)', () => {
    it('érvényes form + elérhető cím → commit és navigálás', async () => {
      const ctx = makeFakeCtx({ manualForm: { invalid: false, getRawValue: () => ({ serverUrl: '192.168.1.50' }) } });
      ctx.setup.testConnection.mockResolvedValue(true);

      await ctx.submitManual();

      expect(ctx.setup.buildCandidateUrl).toHaveBeenCalledWith('192.168.1.50');
      expect(ctx.setup.commit).toHaveBeenCalledWith('https://192.168.1.50');
      expect(ctx.router.navigateByUrl).toHaveBeenCalledWith('/');
    });

    it('érvénytelen form esetén nem hívja a testConnection-t', async () => {
      const ctx = makeFakeCtx({ manualForm: { invalid: true, getRawValue: () => ({ serverUrl: '' }) } });

      await ctx.submitManual();

      expect(ctx.setup.testConnection).not.toHaveBeenCalled();
      expect(ctx.setup.commit).not.toHaveBeenCalled();
    });

    it('elérhetetlen cím esetén hibaüzenetet állít, és a step "manual"-on marad (nem navigál el)', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.testConnection.mockResolvedValue(false);

      await ctx.submitManual();

      expect(ctx.errorMessage()).toContain('Nem sikerült csatlakozni');
      expect(ctx.router.navigateByUrl).not.toHaveBeenCalled();
    });
  });

  describe('onQrDecoded (QR utolsó mentsvár lépés)', () => {
    it('a beolvasott szöveget candidate URL-lé alakítja és sikeres kapcsolatnál commitol', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.buildCandidateUrl.mockReturnValue('https://family-os.local');
      ctx.setup.testConnection.mockResolvedValue(true);

      await ctx.onQrDecoded('https://family-os.local');

      expect(ctx.setup.commit).toHaveBeenCalledWith('https://family-os.local');
      expect(ctx.router.navigateByUrl).toHaveBeenCalledWith('/');
      expect(ctx.stopQrScan).toHaveBeenCalled();
    });

    it('érvénytelen/elérhetetlen QR-tartalom esetén hibaüzenetet ad, nem navigál', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.testConnection.mockResolvedValue(false);

      await ctx.onQrDecoded('nem-egy-szerver');

      expect(ctx.errorMessage()).toContain('nem egy elérhető');
      expect(ctx.router.navigateByUrl).not.toHaveBeenCalled();
    });
  });

  describe('goToManual / goToQr — lépésváltás', () => {
    it('goToManual leállítja a kamerát és "manual"-ra vált, opcionális hibaüzenettel', () => {
      const ctx = makeFakeCtx();
      ctx.goToManual('teszt-hiba');
      expect(ctx.step()).toBe('manual');
      expect(ctx.errorMessage()).toBe('teszt-hiba');
      expect(ctx.stopQrScan).toHaveBeenCalled();
    });

    it('goToQr törli a hibaüzenetet és "qr"-re vált', () => {
      const ctx = makeFakeCtx();
      ctx.errorMessage.set('korábbi hiba');
      ctx.goToQr();
      expect(ctx.step()).toBe('qr');
      expect(ctx.errorMessage()).toBeNull();
      expect(ctx.startQrScan).toHaveBeenCalled();
    });
  });
});
