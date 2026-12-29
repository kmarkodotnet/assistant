import { describe, it, expect, vi, beforeEach } from 'vitest';
import { signal } from '@angular/core';
import { LoginPage } from './login.page';

// NOTE: this project's vitest setup does not bootstrap TestBed (see
// first-run-wizard.page.spec.ts / notifications.page.spec.ts) — the native login-branch
// decision logic (`signInNative`) is tested by invoking the real prototype methods against a
// hand-built fake `this`. The webes GIS-ág (`loadConfig`/`loadGoogleScript`/
// `initGoogleSignIn`) NEM változott ebben a kártyában — nincs itt újra tesztelve (M2.3
// elfogadási kritérium: "web-login vitest zöld" a MEGLÉVŐ web-oldali kód változatlanságát
// jelenti, amit a diff igazol, nem egy új teszt).

function makeFakeCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    nativeAuth: {
      fetchWebClientId: vi.fn(),
      signIn: vi.fn(),
    },
    auth: {
      loginWithGoogleToken: vi.fn(),
    },
    notify: {
      error: vi.fn(),
    },
    signingIn: signal(false),
    ...overrides,
  };
  ctx['signInNative'] = LoginPage.prototype.signInNative.bind(ctx);
  ctx['handleNativeSignInError'] = (
    LoginPage.prototype as unknown as { handleNativeSignInError: (code: string) => void }
  ).handleNativeSignInError.bind(ctx);
  ctx['handleBackendLoginError'] = (
    LoginPage.prototype as unknown as { handleBackendLoginError: (err: unknown) => void }
  ).handleBackendLoginError.bind(ctx);
  return ctx as unknown as {
    nativeAuth: { fetchWebClientId: ReturnType<typeof vi.fn>; signIn: ReturnType<typeof vi.fn> };
    auth: { loginWithGoogleToken: ReturnType<typeof vi.fn> };
    notify: { error: ReturnType<typeof vi.fn> };
    signingIn: ReturnType<typeof signal<boolean>>;
    signInNative: () => Promise<void>;
  };
}

describe('LoginPage — natív Google-bejelentkezés elágazás (signInNative, M2.3)', () => {
  beforeEach(() => vi.clearAllMocks());

  it('sikeres natív bejelentkezés: a /auth/config web client ID-jával hívja a pluginet, majd az AuthService ugyanazon loginWithGoogleToken()-jét, mint a web', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: true, idToken: 'id-token-abc' });

    await ctx.signInNative();

    expect(ctx.nativeAuth.signIn).toHaveBeenCalledWith('web-client-id');
    expect(ctx.auth.loginWithGoogleToken).toHaveBeenCalledWith('id-token-abc');
    expect(ctx.notify.error).not.toHaveBeenCalled();
    expect(ctx.signingIn()).toBe(false);
  });

  it('megszakítás (cancelled): csendes — nincs hibaüzenet és nem hívja a backend-logint', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: false, code: 'cancelled' });

    await ctx.signInNative();

    expect(ctx.notify.error).not.toHaveBeenCalled();
    expect(ctx.auth.loginWithGoogleToken).not.toHaveBeenCalled();
  });

  it('nincs Google-fiók az eszközön (no_credentials): magyar hibaüzenet', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: false, code: 'no_credentials' });

    await ctx.signInNative();

    expect(ctx.notify.error).toHaveBeenCalledWith(expect.stringContaining('Nincs Google-fiók'));
    expect(ctx.auth.loginWithGoogleToken).not.toHaveBeenCalled();
  });

  it('nem támogatott eszköz (unsupported): magyar hibaüzenet', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: false, code: 'unsupported' });

    await ctx.signInNative();

    expect(ctx.notify.error).toHaveBeenCalledWith(expect.stringContaining('nem támogatja'));
  });

  it('ismeretlen natív hiba: generikus magyar hibaüzenet', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: false, code: 'unknown' });

    await ctx.signInNative();

    expect(ctx.notify.error).toHaveBeenCalledWith('Bejelentkezés sikertelen. Kérjük, próbálj újra.');
  });

  it('backend 403 (allowlist-elutasítás): a backend magyar üzenetét mutatja', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: true, idToken: 'id-token-abc' });
    ctx.auth.loginWithGoogleToken.mockRejectedValue({
      code: 'https://family-os.local/errors/forbidden',
      message: 'A megadott e-mail cím nincs az engedélyezési listán.',
    });

    await ctx.signInNative();

    expect(ctx.notify.error).toHaveBeenCalledWith('A megadott e-mail cím nincs az engedélyezési listán.');
  });

  it('backend 401 (audience-hiba, A4): SAJÁT, Google Console-ra mutató üzenetet ad, nem a backend generikus szövegét', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: true, idToken: 'id-token-abc' });
    ctx.auth.loginWithGoogleToken.mockRejectedValue({
      code: 'https://family-os.local/errors/unauthorized',
      message: 'Az azonosítási token érvénytelen vagy lejárt.',
    });

    await ctx.signInNative();

    expect(ctx.notify.error).toHaveBeenCalledWith(
      'A szerver nem fogadta el a bejelentkezést. Ellenőrizd a Google Console web kliens-ID-t.'
    );
  });

  it('hiányzó web client ID: hibaüzenet, és NEM hívja a natív plugint', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('');

    await ctx.signInNative();

    expect(ctx.nativeAuth.signIn).not.toHaveBeenCalled();
    expect(ctx.notify.error).toHaveBeenCalledWith(expect.stringContaining('Google Client ID nincs beállítva'));
  });

  it('nem indít párhuzamos bejelentkezést, amíg az előző folyamatban van', async () => {
    const ctx = makeFakeCtx();
    ctx.signingIn.set(true);

    await ctx.signInNative();

    expect(ctx.nativeAuth.fetchWebClientId).not.toHaveBeenCalled();
  });

  it('a folyamat végén mindig false-ra állítja a signingIn jelzőt, sikertelen ágon is', async () => {
    const ctx = makeFakeCtx();
    ctx.nativeAuth.fetchWebClientId.mockResolvedValue('web-client-id');
    ctx.nativeAuth.signIn.mockResolvedValue({ ok: false, code: 'unknown' });

    await ctx.signInNative();

    expect(ctx.signingIn()).toBe(false);
  });
});
