import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { PlatformService } from './platform.service';

// NOTE: project convention (lásd native-setup.service.spec.ts) — nincs TestBed, a
// `@capacitor/core`-t és a `@capacitor/app`-ot wholesale mockoljuk.

const { isNativePlatformMock, addListenerMock, minimizeAppMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  addListenerMock: vi.fn(),
  minimizeAppMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
}));

vi.mock('@capacitor/app', () => ({
  App: { addListener: addListenerMock, minimizeApp: minimizeAppMock },
}));

import { BackButtonService } from './back-button.service';

function createService() {
  const injector = Injector.create({ providers: [PlatformService] });
  return runInInjectionContext(injector, () => new BackButtonService());
}

describe('BackButtonService — hardveres Vissza gomb (natívon)', () => {
  beforeEach(() => {
    isNativePlatformMock.mockReset();
    addListenerMock.mockReset().mockResolvedValue({ remove: vi.fn() });
    minimizeAppMock.mockReset().mockResolvedValue(undefined);
  });

  describe('init', () => {
    it('weben nem iratkozik fel a backButton eseményre', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const service = createService();
      await service.init();
      expect(addListenerMock).not.toHaveBeenCalled();
    });

    it('natívon feliratkozik a backButton eseményre', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const service = createService();
      await service.init();
      expect(addListenerMock).toHaveBeenCalledWith('backButton', expect.any(Function));
    });
  });

  describe('handleBackButton — döntési logika', () => {
    it('van router-history (canGoBack=true) → history.back(), NEM minimalizál', () => {
      const service = createService();
      const historyBackSpy = vi.spyOn(window.history, 'back').mockImplementation(() => {});

      service.handleBackButton(true);

      expect(historyBackSpy).toHaveBeenCalled();
      expect(minimizeAppMock).not.toHaveBeenCalled();
      historyBackSpy.mockRestore();
    });

    it('a gyökéren (canGoBack=false) → App.minimizeApp(), NEM history.back()', () => {
      const service = createService();
      const historyBackSpy = vi.spyOn(window.history, 'back').mockImplementation(() => {});

      service.handleBackButton(false);

      expect(minimizeAppMock).toHaveBeenCalled();
      expect(historyBackSpy).not.toHaveBeenCalled();
      historyBackSpy.mockRestore();
    });
  });
});
