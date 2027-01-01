import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { of, throwError } from 'rxjs';
import { PlatformService } from '../platform/platform.service';
import { SystemVersionApiService, SystemVersionDto } from './system-version.api';

// NOTE: project convention (lásd reminder-sync.service.spec.ts) — nincs TestBed, a
// @capacitor/core-t és a @capacitor/app-ot wholesale mockoljuk.

const { isNativePlatformMock, appAddListenerMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  appAddListenerMock: vi.fn().mockResolvedValue({ remove: vi.fn() }),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
}));

vi.mock('@capacitor/app', () => ({
  App: { addListener: appAddListenerMock },
}));

// Imported AFTER the mocks, per vitest hoisting rules.
import { VersionCheckService } from './version-check.service';

function createService(getVersionImpl: () => ReturnType<SystemVersionApiService['getVersion']>) {
  const api = { getVersion: vi.fn(getVersionImpl) } as unknown as SystemVersionApiService;
  const injector = Injector.create({
    providers: [PlatformService, { provide: SystemVersionApiService, useValue: api }],
  });
  const service = runInInjectionContext(injector, () => new VersionCheckService());
  return { service, api };
}

function versionResponse(overrides: Partial<SystemVersionDto> = {}): SystemVersionDto {
  return { version: '1.0.0', commit: 'abc123', ...overrides };
}

describe('VersionCheckService — M8.3 app-oldali verzió-banner', () => {
  beforeEach(() => {
    isNativePlatformMock.mockReset();
    appAddListenerMock.mockClear();
  });

  describe('init', () => {
    it('weben nem hívja a system/version API-t és nem regisztrál appStateChange listenert', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service, api } = createService(() => of(versionResponse()));

      await service.init();

      expect(api.getVersion).not.toHaveBeenCalled();
      expect(appAddListenerMock).not.toHaveBeenCalled();
    });

    it('natívon induláskor azonnal ellenőriz és feliratkozik az appStateChange-re', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, api } = createService(() => of(versionResponse()));

      await service.init();

      expect(api.getVersion).toHaveBeenCalledTimes(1);
      expect(appAddListenerMock).toHaveBeenCalledWith('appStateChange', expect.any(Function));
    });

    it('idempotens: kétszeri init() nem regisztrál kétszer listenert', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => of(versionResponse()));

      await service.init();
      await service.init();

      expect(appAddListenerMock).toHaveBeenCalledTimes(1);
    });

    it('előtérbe kerüléskor (appStateChange isActive=true) újra ellenőriz', async () => {
      isNativePlatformMock.mockReturnValue(true);
      let onStateChange: ((state: { isActive: boolean }) => void) | undefined;
      appAddListenerMock.mockImplementation((_event: string, cb: (state: { isActive: boolean }) => void) => {
        onStateChange = cb;
        return Promise.resolve({ remove: vi.fn() });
      });
      const { service, api } = createService(() => of(versionResponse()));

      await service.init();
      expect(api.getVersion).toHaveBeenCalledTimes(1);

      onStateChange?.({ isActive: true });
      await Promise.resolve();
      expect(api.getVersion).toHaveBeenCalledTimes(2);

      onStateChange?.({ isActive: false });
      await Promise.resolve();
      expect(api.getVersion).toHaveBeenCalledTimes(2); // háttérbe kerülés nem vált ki újabb hívást
    });
  });

  describe('check', () => {
    it('eltérő szerver-verziónál updateAvailable=true és visible=true lesz', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => of(versionResponse({ version: '99.0.0' })));

      await service.check();

      expect(service.updateAvailable()).toBe(true);
      expect(service.latestServerVersion()).toBe('99.0.0');
      expect(service.visible()).toBe(true);
    });

    it('egyező verziónál updateAvailable=false', async () => {
      isNativePlatformMock.mockReturnValue(true);
      // Üres implementációval hozzuk létre, hogy elérhessük a service saját
      // `appVersion`-jét — ne duplikáljuk a package.json verziószámát a tesztben.
      const { service, api } = createService(() => of(versionResponse()));
      (api.getVersion as ReturnType<typeof vi.fn>).mockReturnValue(of(versionResponse({ version: service.appVersion })));

      await service.check();

      expect(service.updateAvailable()).toBe(false);
      expect(service.visible()).toBe(false);
    });

    it('API-hiba esetén csendben no-op, nem dob és nem változtat állapotot', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => throwError(() => new Error('network')));

      await expect(service.check()).resolves.toBeUndefined();
      expect(service.updateAvailable()).toBe(false);
      expect(service.latestServerVersion()).toBeNull();
    });

    it('dismiss() után a banner elrejtőzik, de ugyanarra a verzióra nem jelenik meg újra', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => of(versionResponse({ version: '2.0.0' })));

      await service.check();
      expect(service.visible()).toBe(true);

      service.dismiss();
      expect(service.visible()).toBe(false);

      await service.check(); // ugyanaz a verzió érkezik vissza
      expect(service.visible()).toBe(false);
    });

    it('dismiss() után egy ÚJABB eltérő verzió visszaállítja a bannert', async () => {
      isNativePlatformMock.mockReturnValue(true);
      let current = '2.0.0';
      const { service } = createService(() => of(versionResponse({ version: current })));

      await service.check();
      service.dismiss();
      expect(service.visible()).toBe(false);

      current = '2.1.0';
      await service.check();
      expect(service.visible()).toBe(true);
    });
  });
});
