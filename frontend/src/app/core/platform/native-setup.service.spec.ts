import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { PlatformService } from './platform.service';

// NOTE: this project's vitest setup does not bootstrap TestBed (see notifications.page.spec.ts
// / qa-stream.service.spec.ts). `@capacitor/core` and `@capacitor/preferences` are mocked
// wholesale here: `isNativePlatform` backs PlatformService (like platform.service.spec.ts),
// `registerPlugin` backs the `NetworkDiscovery` plugin object imported (at module load) by
// `network-discovery.plugin.ts` — its `discover`/`stopDiscovery` are captured as spies so
// tests can control mDNS outcomes; the in-memory `preferencesStore` Map backs `Preferences`.

const { isNativePlatformMock, discoverMock, stopDiscoveryMock, preferencesGetMock, preferencesSetMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  discoverMock: vi.fn(),
  stopDiscoveryMock: vi.fn(),
  preferencesGetMock: vi.fn(),
  preferencesSetMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
  registerPlugin: () => ({ discover: discoverMock, stopDiscovery: stopDiscoveryMock }),
}));

vi.mock('@capacitor/preferences', () => ({
  Preferences: { get: preferencesGetMock, set: preferencesSetMock },
}));

// Imported AFTER the mocks, per vitest hoisting rules.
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

describe('NativeSetupService — "Szerver címe" képernyő backend-je', () => {
  const preferencesStore = new Map<string, string>();

  beforeEach(() => {
    isNativePlatformMock.mockReset();
    discoverMock.mockReset();
    stopDiscoveryMock.mockReset();
    preferencesStore.clear();
    preferencesGetMock.mockReset().mockImplementation(async ({ key }: { key: string }) => ({
      value: preferencesStore.get(key) ?? null,
    }));
    preferencesSetMock.mockReset().mockImplementation(async ({ key, value }: { key: string; value: string }) => {
      preferencesStore.set(key, value);
    });
  });

  describe('isConfigured', () => {
    it('weben mindig true (a képernyő irreleváns)', () => {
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

  describe('buildCandidateUrl — URL-normalizálás', () => {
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

    it('a beírt szöveg körüli whitespace-t levágja', () => {
      const { service } = createService();
      expect(service.buildCandidateUrl('  192.168.1.50  ')).toBe('https://192.168.1.50');
    });
  });

  describe('checkHealth — a "Kapcsolat ellenőrzése" gomb diagnosztikája', () => {
    it('200 → ok, és a /healthz/ready-t abszolút URL-lel hívja', async () => {
      const httpGet = vi.fn(() => of('Healthy'));
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(httpGet);
      const result = await service.checkHealth('https://192.168.1.50');
      expect(result).toEqual({ kind: 'ok' });
      expect(httpGet).toHaveBeenCalledWith('https://192.168.1.50/healthz/ready', { responseType: 'text' });
    });

    it('503 → not-ready (válaszol, de nem áll készen)', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => throwError(() => new HttpErrorResponse({ status: 503 })));
      const result = await service.checkHealth('https://192.168.1.50');
      expect(result).toEqual({ kind: 'not-ready' });
    });

    it('status 0 + cert-utalás a statusText-ben (→ HttpErrorResponse.message) → tls-error', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() =>
        throwError(() => new HttpErrorResponse({ status: 0, statusText: 'net::ERR_CERT_AUTHORITY_INVALID' }))
      );
      const result = await service.checkHealth('https://192.168.1.50');
      expect(result).toEqual({ kind: 'tls-error' });
    });

    it('status 0, nincs cert-utalás → unreachable', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => throwError(() => new HttpErrorResponse({ status: 0 })));
      const result = await service.checkHealth('https://192.168.1.50');
      expect(result).toEqual({ kind: 'unreachable' });
    });

    it('egyéb HTTP-státusz (pl. 404 — más szerver válaszolt) → not-family-os', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => throwError(() => new HttpErrorResponse({ status: 404 })));
      const result = await service.checkHealth('https://192.168.1.50');
      expect(result).toEqual({ kind: 'not-family-os' });
    });

    it('nem HttpErrorResponse hiba → unreachable (biztonsági alapállapot)', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => throwError(() => new Error('ismeretlen')));
      const result = await service.checkHealth('https://192.168.1.50');
      expect(result).toEqual({ kind: 'unreachable' });
    });
  });

  describe('commit + applyPersistedBaseUrl', () => {
    it('commit beállítja a PlatformService base-URL-jét és a Preferences-be menti', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, platform } = createService();
      await service.commit('https://192.168.1.50/');
      expect(platform.getApiBaseUrl()).toBe('https://192.168.1.50');
      expect(preferencesStore.get('familyos.native.baseUrl')).toBe('https://192.168.1.50');
    });

    it('applyPersistedBaseUrl a korábban commitolt URL-t visszaírja egy ÚJ PlatformService-példányba', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const first = createService();
      await first.service.commit('https://192.168.1.50');

      const second = createService();
      expect(second.platform.getApiBaseUrl()).toBe(''); // friss példány, még nincs beállítva
      await second.service.applyPersistedBaseUrl();
      expect(second.platform.getApiBaseUrl()).toBe('https://192.168.1.50');
    });

    it('weben applyPersistedBaseUrl no-op', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service, platform } = createService();
      preferencesStore.set('familyos.native.baseUrl', 'https://192.168.1.50');
      await service.applyPersistedBaseUrl();
      expect(platform.getApiBaseUrl()).toBe('');
    });
  });
});
