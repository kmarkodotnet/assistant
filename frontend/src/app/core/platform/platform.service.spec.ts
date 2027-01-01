import { describe, it, expect, vi, beforeEach } from 'vitest';
import { PlatformService } from './platform.service';

// NOTE: this project's vitest setup does not bootstrap Angular's TestBed (see
// notifications.page.spec.ts / settings-system.page.spec.ts) — PlatformService has no
// injected dependencies, so it is instantiated directly with `new`.

const { isNativePlatformMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: {
    isNativePlatform: isNativePlatformMock,
  },
}));

describe('PlatformService', () => {
  let service: PlatformService;

  beforeEach(() => {
    isNativePlatformMock.mockReset();
    service = new PlatformService();
  });

  describe('isNative', () => {
    it('reflects Capacitor.isNativePlatform() true on the native shell', () => {
      isNativePlatformMock.mockReturnValue(true);
      expect(service.isNative()).toBe(true);
    });

    it('reflects Capacitor.isNativePlatform() false on the web build', () => {
      isNativePlatformMock.mockReturnValue(false);
      expect(service.isNative()).toBe(false);
    });
  });

  describe('getApiBaseUrl', () => {
    it('is always empty on web, even if a native base URL was set', () => {
      isNativePlatformMock.mockReturnValue(false);
      service.setNativeBaseUrl('https://192.168.1.50');
      expect(service.getApiBaseUrl()).toBe('');
    });

    it('is empty by default on native, before M3 discovery configures it', () => {
      isNativePlatformMock.mockReturnValue(true);
      expect(service.getApiBaseUrl()).toBe('');
    });

    it('returns the configured LAN base URL on native after setNativeBaseUrl()', () => {
      isNativePlatformMock.mockReturnValue(true);
      service.setNativeBaseUrl('https://192.168.1.50');
      expect(service.getApiBaseUrl()).toBe('https://192.168.1.50');
    });

    it('strips trailing slashes from the configured base URL', () => {
      isNativePlatformMock.mockReturnValue(true);
      service.setNativeBaseUrl('https://family-os.local/');
      expect(service.getApiBaseUrl()).toBe('https://family-os.local');
    });
  });
});
