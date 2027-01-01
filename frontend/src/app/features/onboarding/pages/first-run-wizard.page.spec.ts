import { describe, it, expect, vi, beforeEach } from 'vitest';
import { signal } from '@angular/core';
import { FirstRunWizardPage } from './first-run-wizard.page';

// NOTE: this project's vitest setup does not bootstrap TestBed (see notifications.page.spec.ts
// / settings-system.page.spec.ts) — the page's decision logic (searchNetwork/checkConnection/
// save/onQrDecoded) is tested by invoking the real prototype methods against a hand-built fake
// `this`. Camera/jsQR plumbing (startQrScan/stopQrScan) is intentionally NOT exercised here —
// jsdom has no `getUserMedia`; that path needs a real device/emulator run (flagged in the
// closing report).

function makeFakeCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    setup: {
      discoverViaMdns: vi.fn(),
      buildCandidateUrl: vi.fn((host: string) => `https://${host}`),
      checkHealth: vi.fn(),
      commit: vi.fn().mockResolvedValue(undefined),
    },
    router: { navigateByUrl: vi.fn() },
    step: signal<'form' | 'qr'>('form'),
    searching: signal(false),
    checking: signal(false),
    saving: signal(false),
    checkStatus: signal('idle'),
    infoMessage: signal<string | null>(null),
    qrError: signal<string | null>(null),
    form: { invalid: false, getRawValue: () => ({ serverUrl: '192.168.1.50' }), patchValue: vi.fn() },
    stopQrScan: vi.fn(),
    startQrScan: vi.fn(),
    ...overrides,
  };
  ctx['searchNetwork'] = FirstRunWizardPage.prototype.searchNetwork.bind(ctx);
  ctx['checkConnection'] = FirstRunWizardPage.prototype.checkConnection.bind(ctx);
  ctx['save'] = FirstRunWizardPage.prototype.save.bind(ctx);
  ctx['goToForm'] = FirstRunWizardPage.prototype.goToForm.bind(ctx);
  ctx['goToQr'] = FirstRunWizardPage.prototype.goToQr.bind(ctx);
  ctx['onQrDecoded'] = FirstRunWizardPage.prototype.onQrDecoded.bind(ctx);
  return ctx as unknown as {
    setup: {
      discoverViaMdns: ReturnType<typeof vi.fn>;
      buildCandidateUrl: ReturnType<typeof vi.fn>;
      checkHealth: ReturnType<typeof vi.fn>;
      commit: ReturnType<typeof vi.fn>;
    };
    router: { navigateByUrl: ReturnType<typeof vi.fn> };
    step: ReturnType<typeof signal<'form' | 'qr'>>;
    searching: ReturnType<typeof signal<boolean>>;
    checking: ReturnType<typeof signal<boolean>>;
    saving: ReturnType<typeof signal<boolean>>;
    checkStatus: ReturnType<typeof signal<string>>;
    infoMessage: ReturnType<typeof signal<string | null>>;
    qrError: ReturnType<typeof signal<string | null>>;
    form: { invalid: boolean; getRawValue: () => { serverUrl: string }; patchValue: ReturnType<typeof vi.fn> };
    stopQrScan: ReturnType<typeof vi.fn>;
    startQrScan: ReturnType<typeof vi.fn>;
    searchNetwork: () => Promise<void>;
    checkConnection: () => Promise<void>;
    save: () => Promise<void>;
    goToForm: () => void;
    goToQr: () => void;
    onQrDecoded: (text: string) => void;
  };
}

describe('FirstRunWizardPage — "Szerver címe" döntési logika', () => {
  beforeEach(() => vi.clearAllMocks());

  describe('searchNetwork (opcionális "Keresés a hálózaton" gomb)', () => {
    it('siker esetén beírja a talált címet a mezőbe, NEM navigál/ment', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockResolvedValue('https://192.168.1.50');

      await ctx.searchNetwork();

      expect(ctx.form.patchValue).toHaveBeenCalledWith({ serverUrl: 'https://192.168.1.50' });
      expect(ctx.setup.commit).not.toHaveBeenCalled();
      expect(ctx.router.navigateByUrl).not.toHaveBeenCalled();
      expect(ctx.searching()).toBe(false);
    });

    it('nincs találat (null) → tájékoztató üzenet, a mezőt NEM írja át', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockResolvedValue(null);

      await ctx.searchNetwork();

      expect(ctx.infoMessage()).toContain('Nem található');
      expect(ctx.form.patchValue).not.toHaveBeenCalled();
    });

    it('a keresés alatt true-ra állítja a searching jelzőt', () => {
      const ctx = makeFakeCtx();
      ctx.setup.discoverViaMdns.mockReturnValue(new Promise(() => {})); // sosem oldódik fel
      void ctx.searchNetwork();
      expect(ctx.searching()).toBe(true);
    });
  });

  describe('checkConnection ("Kapcsolat ellenőrzése" gomb — csak teszt)', () => {
    it('érvénytelen form esetén nem hív semmit', async () => {
      const ctx = makeFakeCtx({ form: { invalid: true, getRawValue: () => ({ serverUrl: '' }), patchValue: vi.fn() } });
      await ctx.checkConnection();
      expect(ctx.setup.checkHealth).not.toHaveBeenCalled();
    });

    it('ok eredmény esetén a checkStatus "ok"-ra áll, NEM navigál/ment', async () => {
      const ctx = makeFakeCtx();
      ctx.setup.checkHealth.mockResolvedValue({ kind: 'ok' });

      await ctx.checkConnection();

      expect(ctx.setup.buildCandidateUrl).toHaveBeenCalledWith('192.168.1.50');
      expect(ctx.checkStatus()).toBe('ok');
      expect(ctx.setup.commit).not.toHaveBeenCalled();
      expect(ctx.router.navigateByUrl).not.toHaveBeenCalled();
      expect(ctx.checking()).toBe(false);
    });

    it.each(['tls-error', 'unreachable', 'not-family-os', 'not-ready'] as const)(
      '%s eredmény esetén a checkStatus arra az értékre áll',
      async (kind) => {
        const ctx = makeFakeCtx();
        ctx.setup.checkHealth.mockResolvedValue({ kind });
        await ctx.checkConnection();
        expect(ctx.checkStatus()).toBe(kind);
      }
    );
  });

  describe('save ("Mentés" gomb)', () => {
    it('érvényes form esetén commitol és a gyökérre navigál', async () => {
      const ctx = makeFakeCtx();

      await ctx.save();

      expect(ctx.setup.buildCandidateUrl).toHaveBeenCalledWith('192.168.1.50');
      expect(ctx.setup.commit).toHaveBeenCalledWith('https://192.168.1.50');
      expect(ctx.router.navigateByUrl).toHaveBeenCalledWith('/');
      expect(ctx.saving()).toBe(false);
    });

    it('érvénytelen form esetén nem commitol/navigál', async () => {
      const ctx = makeFakeCtx({ form: { invalid: true, getRawValue: () => ({ serverUrl: '' }), patchValue: vi.fn() } });

      await ctx.save();

      expect(ctx.setup.commit).not.toHaveBeenCalled();
      expect(ctx.router.navigateByUrl).not.toHaveBeenCalled();
    });
  });

  describe('onQrDecoded (másodlagos QR-beolvasás)', () => {
    it('a beolvasott szöveget a mezőbe írja és visszavált "form" lépésre — NEM ment automatikusan', () => {
      const ctx = makeFakeCtx();
      ctx.setup.buildCandidateUrl.mockReturnValue('https://family-os.local');

      ctx.onQrDecoded('https://family-os.local');

      expect(ctx.form.patchValue).toHaveBeenCalledWith({ serverUrl: 'https://family-os.local' });
      expect(ctx.step()).toBe('form');
      expect(ctx.stopQrScan).toHaveBeenCalled();
      expect(ctx.setup.commit).not.toHaveBeenCalled();
    });
  });

  describe('goToForm / goToQr — lépésváltás', () => {
    it('goToForm leállítja a kamerát és "form"-ra vált, törli a hibaüzenetet', () => {
      const ctx = makeFakeCtx();
      ctx.qrError.set('teszt-hiba');
      ctx.goToForm();
      expect(ctx.step()).toBe('form');
      expect(ctx.qrError()).toBeNull();
      expect(ctx.stopQrScan).toHaveBeenCalled();
    });

    it('goToQr törli a hibaüzenetet és "qr"-re vált', () => {
      const ctx = makeFakeCtx();
      ctx.qrError.set('korábbi hiba');
      ctx.goToQr();
      expect(ctx.step()).toBe('qr');
      expect(ctx.qrError()).toBeNull();
      expect(ctx.startQrScan).toHaveBeenCalled();
    });
  });
});
