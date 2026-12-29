import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { PlatformService } from '../platform/platform.service';

// NOTE: this project's vitest setup does not bootstrap TestBed (see
// native-setup.service.spec.ts) — `@capacitor/core` is mocked wholesale: `CapacitorCookies`
// backs `AuthService.logout()`'s native jar-clear step, `registerPlugin` backs the
// `GoogleAuth` plugin object that `native-google-auth.service.ts` (imported transitively via
// the `NativeGoogleAuthService` DI token) pulls in at module load — it is never actually
// invoked here because the DI override below replaces the whole service with a stub.

const { clearAllCookiesMock } = vi.hoisted(() => ({
  clearAllCookiesMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  CapacitorCookies: { clearAllCookies: clearAllCookiesMock },
  registerPlugin: () => ({ signIn: vi.fn(), signOut: vi.fn() }),
}));

// Imported AFTER the mock, per vitest hoisting rules.
import { AuthService } from './auth.service';
import { NativeGoogleAuthService } from './native-google-auth.service';
import { authStore } from './auth.store';

function createService(opts: {
  isNative: boolean;
  nativeSignOut?: ReturnType<typeof vi.fn>;
}) {
  const httpStub = {
    post: vi.fn(() => of(undefined)),
    get: vi.fn(() => of(undefined)),
  } as unknown as HttpClient;
  const routerStub = {
    navigate: vi.fn(),
    navigateByUrl: vi.fn(),
  } as unknown as Router;
  const platformStub = {
    isNative: () => opts.isNative,
  } as unknown as PlatformService;
  const nativeAuthStub = {
    signOut: opts.nativeSignOut ?? vi.fn().mockResolvedValue(undefined),
    fetchWebClientId: vi.fn(),
    signIn: vi.fn(),
  } as unknown as NativeGoogleAuthService;

  const injector = Injector.create({
    providers: [
      { provide: HttpClient, useValue: httpStub },
      { provide: Router, useValue: routerStub },
      { provide: PlatformService, useValue: platformStub },
      { provide: NativeGoogleAuthService, useValue: nativeAuthStub },
    ],
  });
  const service = runInInjectionContext(injector, () => new AuthService());
  return { service, httpStub, routerStub, nativeAuthStub };
}

describe('AuthService.logout() — M2.4 "Session-életciklus natívon"', () => {
  beforeEach(() => {
    clearAllCookiesMock.mockReset();
    authStore.set({ user: null, status: 'unknown' });
  });

  it('weben: csak a szerver-logoutot hívja, natív lépés nélkül', async () => {
    const { service, httpStub, nativeAuthStub, routerStub } = createService({ isNative: false });

    await service.logout();

    expect(httpStub.post).toHaveBeenCalledWith('/api/v1/auth/logout', {});
    expect(nativeAuthStub.signOut).not.toHaveBeenCalled();
    expect(clearAllCookiesMock).not.toHaveBeenCalled();
    expect(routerStub.navigate).toHaveBeenCalledWith(['/login']);
    expect(authStore.state().status).toBe('anonymous');
  });

  it('natívon: a szerver-logout UTÁN törli a Credential Manager állapotát ÉS üríti a natív cookie-jart', async () => {
    const { service, httpStub, nativeAuthStub, routerStub } = createService({ isNative: true });

    await service.logout();

    expect(httpStub.post).toHaveBeenCalledWith('/api/v1/auth/logout', {});
    expect(nativeAuthStub.signOut).toHaveBeenCalledTimes(1);
    expect(clearAllCookiesMock).toHaveBeenCalledTimes(1);
    expect(routerStub.navigate).toHaveBeenCalledWith(['/login']);
    expect(authStore.state().status).toBe('anonymous');
  });

  it('natívon: a cookie-jar ürítésének hibája nem akadályozza a kijelentkezést (best-effort)', async () => {
    clearAllCookiesMock.mockRejectedValue(new Error('jar error'));
    const { service, routerStub } = createService({ isNative: true });

    await expect(service.logout()).resolves.toBeUndefined();
    expect(routerStub.navigate).toHaveBeenCalledWith(['/login']);
    expect(authStore.state().status).toBe('anonymous');
  });
});
