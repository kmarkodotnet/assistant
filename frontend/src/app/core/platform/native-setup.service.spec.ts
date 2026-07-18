import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { PlatformService } from './platform.service';

// NOTE: this project's vitest setup does not bootstrap TestBed (see notifications.page.spec.ts
// / qa-stream.service.spec.ts). `@capacitor/core` is mocked wholesale here: `isNativePlatform`
// backs PlatformService (like platform.service.spec.ts), and `registerPlugin` backs the
// `NetworkDiscovery` plugin object imported (at module load) by `network-discovery.plugin.ts`
// — its `discover`/`stopDiscovery` are captured as spies so tests can control mDNS outcomes.

const { isNativePlatformMock, discoverMock, stopDiscoveryMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  discoverMock: vi.fn(),
  stopDiscoveryMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
  registerPlugin: () => ({ discover: discoverMock, stopDiscovery: stopDiscoveryMock }),
}));

// Imported AFTER the mock, per vitest hoisting rules.
import { NativeSetupService } from './native-setup.service';

function createHttpStub(impl: () => ReturnType<HttpClient['get']>) {
  return { get: vi.fn(impl) } as unknown as HttpClient;
}

function createService(httpImpl: () => ReturnType<HttpClient['get']> = () => of(undefined)) {
  const injector = Injector.create({
    providers: [PlatformService, { provide: HttpClient, useValue: createHttpStub(httpImpl) }],
  });
  const platform = injector.get(PlatformService);
  const service = runInInjectionContext(injector, () => new NativeSetupService());
  return { service, platform };
}

describe('NativeSetupService — M3.3 fallback-lánc backend-je', () => {
  const localStorageStore = new Map<string, string>();

  beforeEach(() => {
    isNativePlatformMock.mockReset();
    discoverMock.mockReset();
    stopDiscoveryMock.mockReset();
    localStorageStore.clear();
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation((k) => localStorageStore.get(k) ?? null);
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation((k, v) => {
      localStorageStore.set(k, v);
    });
  });

  describe('isConfigured', () => {
    it('weben mindig true (a varázsló irreleváns)', () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service } = createService();
      expect(service.isConfigured()).toBe(true);
    });

    it('natívon false, ha nincs beállított base-URL', () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService();
      expect(service.isConfigured()).toBe(false);
    });

    it('natívon true, ha a PlatformService-en már van base-URL', () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, platform } = createService();
      platform.setNativeBaseUrl('https://192.168.1.50');
      expect(service.isConfigured()).toBe(true);
    });
  });

  describe('discoverViaMdns', () => {
    it('weben null-lal tér vissza, a natív pluginhoz sem nyúl', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service } = createService();
      const result = await service.discoverViaMdns();
      expect(result).toBeNull();
      expect(discoverMock).not.toHaveBeenCalled();
    });

    it('natívon a plugin találatából épít https:// candidate URL-t', async () => {
      isNativePlatformMock.mockReturnValue(true);
      discoverMock.mockResolvedValue({ host: '192.168.1.50', port: 443, serviceName: 'family-os' });
      const { service } = createService();
      const result = await service.discoverViaMdns();
      expect(result).toBe('https://192.168.1.50');
    });

    it('nem-443 portot is helyesen fűz be', async () => {
      isNativePlatformMock.mockReturnValue(true);
      discoverMock.mockResolvedValue({ host: '192.168.1.50', port: 8443, serviceName: 'family-os' });
      const { service } = createService();
      const result = await service.discoverViaMdns();
      expect(result).toBe('https://192.168.1.50:8443');
    });

    it('timeout/reject esetén null-lal tér vissza (NEM dob) — ez a várt fallback-ág', async () => {
      isNativePlatformMock.mockReturnValue(true);
      discoverMock.mockRejectedValue(new Error('timeout'));
      const { service } = createService();
      const result = await service.discoverViaMdns();
      expect(result).toBeNull();
    });
  });

  describe('buildCandidateUrl', () => {
    it('sima IP-t https:// prefixszel egészít ki', () => {
      const { service } = createService();
      expect(service.buildCandidateUrl('192.168.1.50')).toBe('https://192.168.1.50');
    });

    it('már https://-vel megadott URL-t változatlanul hagy (levágva a záró perjelet)', () => {
      const { service } = createService();
      expect(service.buildCandidateUrl('https://family-os.local/')).toBe('https://family-os.local');
    });

    it('port paramétert csak akkor fűz be, ha nem 443', () => {
      const { service } = createService();
      expect(service.buildCandidateUrl('192.168.1.50', 443)).toBe('https://192.168.1.50');
      expect(service.buildCandidateUrl('192.168.1.50', 8443)).toBe('https://192.168.1.50:8443');
    });
  });

  describe('testConnection', () => {
    it('sikeres heartbeat-hívásnál true-t ad, és abszolút URL-lel hívja a HttpClient-et', async () => {
      const httpGet = vi.fn(() => of({ ok: true }));
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(httpGet);
      const ok = await service.testConnection('https://192.168.1.50');
      expect(ok).toBe(true);
      expect(httpGet).toHaveBeenCalledWith('https://192.168.1.50/api/v1/system/heartbeat');
    });

    it('sikertelen hívásnál false-t ad, nem dob', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => throwError(() => new Error('down')));
      const ok = await service.testConnection('https://192.168.1.50');
      expect(ok).toBe(false);
    });
  });

  describe('commit + applyPersistedBaseUrl', () => {
    it('commit beállítja a PlatformService base-URL-jét és localStorage-ba menti', () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, platform } = createService();
      service.commit('https://192.168.1.50/');
      expect(platform.getApiBaseUrl()).toBe('https://192.168.1.50');
      expect(localStorageStore.get('familyos.native.baseUrl')).toBe('https://192.168.1.50');
    });

    it('applyPersistedBaseUrl a korábban commitolt URL-t visszaírja egy ÚJ PlatformService-példányba', () => {
      isNativePlatformMock.mockReturnValue(true);
      const first = createService();
      first.service.commit('https://192.168.1.50');

      const second = createService();
      expect(second.platform.getApiBaseUrl()).toBe(''); // friss példány, még nincs beállítva
      second.service.applyPersistedBaseUrl();
      expect(second.platform.getApiBaseUrl()).toBe('https://192.168.1.50');
    });

    it('weben applyPersistedBaseUrl no-op', () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service, platform } = createService();
      localStorageStore.set('familyos.native.baseUrl', 'https://192.168.1.50');
      service.applyPersistedBaseUrl();
      expect(platform.getApiBaseUrl()).toBe('');
    });
  });
});
