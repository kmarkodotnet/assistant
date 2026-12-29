import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { PlatformService } from './platform.service';

// NOTE: project convention (lasd back-button.service.spec.ts) - nincs TestBed, a
// @capacitor/core-t es a @capacitor/status-bar-t wholesale mockoljuk.

const { isNativePlatformMock, setBackgroundColorMock, setStyleMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  setBackgroundColorMock: vi.fn(),
  setStyleMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
}));

vi.mock('@capacitor/status-bar', () => ({
  StatusBar: { setBackgroundColor: setBackgroundColorMock, setStyle: setStyleMock },
  Style: { Dark: 'DARK', Light: 'LIGHT', Default: 'DEFAULT' },
}));

import { StatusBarService } from './status-bar.service';

function createService() {
  const injector = Injector.create({ providers: [PlatformService] });
  return runInInjectionContext(injector, () => new StatusBarService());
}

describe('StatusBarService — natív státuszsor szín a témához (M6.2)', () => {
  beforeEach(() => {
    isNativePlatformMock.mockReset();
    setBackgroundColorMock.mockReset().mockResolvedValue(undefined);
    setStyleMock.mockReset().mockResolvedValue(undefined);
  });

  describe('init', () => {
    it('weben nem hívja a StatusBar pluginot', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const service = createService();
      await service.init();
      expect(setBackgroundColorMock).not.toHaveBeenCalled();
      expect(setStyleMock).not.toHaveBeenCalled();
    });

    it('natívon beállítja a státuszsort az induláskori témához', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const service = createService();
      await service.init();
      expect(setBackgroundColorMock).toHaveBeenCalledTimes(1);
      expect(setStyleMock).toHaveBeenCalledTimes(1);
    });
  });

  describe('applyForColorScheme — döntési logika (theme.css --color-bg szerint)', () => {
    it('világos téma -> fehér háttér (#ffffff) + Light stílus (sötét szöveg)', async () => {
      const service = createService();
      await service.applyForColorScheme(false);
      expect(setBackgroundColorMock).toHaveBeenCalledWith({ color: '#ffffff' });
      expect(setStyleMock).toHaveBeenCalledWith({ style: 'LIGHT' });
    });

    it('sötét téma -> sötét háttér (#111827) + Dark stílus (világos szöveg)', async () => {
      const service = createService();
      await service.applyForColorScheme(true);
      expect(setBackgroundColorMock).toHaveBeenCalledWith({ color: '#111827' });
      expect(setStyleMock).toHaveBeenCalledWith({ style: 'DARK' });
    });
  });
});
