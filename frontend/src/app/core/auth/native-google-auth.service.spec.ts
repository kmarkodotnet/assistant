import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { of } from 'rxjs';

// NOTE: this project's vitest setup does not bootstrap TestBed (see
// native-setup.service.spec.ts) — `@capacitor/core` is mocked wholesale: `registerPlugin`
// backs the `GoogleAuth` plugin object imported (at module load) by `google-auth.plugin.ts`
// — its `signIn`/`signOut` are captured as spies so tests can control native outcomes.

const { signInMock, signOutMock } = vi.hoisted(() => ({
  signInMock: vi.fn(),
  signOutMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  registerPlugin: () => ({ signIn: signInMock, signOut: signOutMock }),
}));

// Imported AFTER the mock, per vitest hoisting rules.
import { NativeGoogleAuthService } from './native-google-auth.service';

function createHttpStub(impl: () => ReturnType<HttpClient['get']>) {
  return { get: vi.fn(impl) } as unknown as HttpClient;
}

function createService(httpImpl: () => ReturnType<HttpClient['get']> = () => of({ googleClientId: 'web-client-id' })) {
  const injector = Injector.create({
    providers: [{ provide: HttpClient, useValue: createHttpStub(httpImpl) }],
  });
  return runInInjectionContext(injector, () => new NativeGoogleAuthService());
}

describe('NativeGoogleAuthService — M2.2/M2.3 Credential Manager burkolat', () => {
  beforeEach(() => {
    signInMock.mockReset();
    signOutMock.mockReset();
  });

  describe('fetchWebClientId (A4 kötöttség: futásidejű web client ID)', () => {
    it('visszaadja a GET /api/v1/auth/config googleClientId mezőjét', async () => {
      const service = createService(() => of({ googleClientId: 'web-client-id' }));
      await expect(service.fetchWebClientId()).resolves.toBe('web-client-id');
    });

    it('üres stringgel tér vissza, ha a backend nem ad googleClientId-t', async () => {
      const service = createService(() => of({} as { googleClientId?: string }));
      await expect(service.fetchWebClientId()).resolves.toBe('');
    });
  });

  describe('signIn', () => {
    it('sikeres natív bejelentkezésnél { ok: true, idToken } -nel tér vissza, a WEB client ID-t adja át serverClientId-ként', async () => {
      signInMock.mockResolvedValue({ idToken: 'abc123' });
      const service = createService();

      const result = await service.signIn('web-client-id');

      expect(result).toEqual({ ok: true, idToken: 'abc123' });
      expect(signInMock).toHaveBeenCalledWith({ serverClientId: 'web-client-id' });
    });

    it.each([
      ['cancelled' as const],
      ['no_credentials' as const],
      ['unsupported' as const],
    ])('a natív "%s" hibakódot változatlanul továbbadja', async (code) => {
      signInMock.mockRejectedValue({ code, message: 'native error' });
      const service = createService();

      const result = await service.signIn('web-client-id');

      expect(result).toEqual({ ok: false, code });
    });

    it('ismeretlen natív hibakódot "unknown"-ra képez le', async () => {
      signInMock.mockRejectedValue({ code: 'some-unexpected-code' });
      const service = createService();

      const result = await service.signIn('web-client-id');

      expect(result).toEqual({ ok: false, code: 'unknown' });
    });

    it('"unknown"-ra képez le egy kód nélküli (pl. sima Error) elutasítást is', async () => {
      signInMock.mockRejectedValue(new Error('boom'));
      const service = createService();

      const result = await service.signIn('web-client-id');

      expect(result).toEqual({ ok: false, code: 'unknown' });
    });
  });

  describe('signOut (M2.4 — best-effort)', () => {
    it('meghívja a natív signOut plugint', async () => {
      signOutMock.mockResolvedValue(undefined);
      const service = createService();

      await service.signOut();

      expect(signOutMock).toHaveBeenCalledTimes(1);
    });

    it('elnyeli a natív signOut hibáját — nem dob tovább', async () => {
      signOutMock.mockRejectedValue(new Error('boom'));
      const service = createService();

      await expect(service.signOut()).resolves.toBeUndefined();
    });
  });
});
