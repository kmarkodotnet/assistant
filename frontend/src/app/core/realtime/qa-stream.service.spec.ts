import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { PlatformService } from '../platform/platform.service';

// NOTE: this project's vitest setup does not bootstrap Angular's TestBed (see
// notifications.page.spec.ts). QaStreamService injects PlatformService via a field
// initializer (`inject(PlatformService)`), so it is constructed inside a plain
// `Injector.create(...)` context via `runInInjectionContext` — not TestBed.
//
// `@microsoft/signalr` is mocked so the test never attempts a real negotiate/connect
// (which would hang or fail unpredictably under jsdom) — only the URL passed to
// `withUrl()` is asserted, which is the entire M1.3 scope (X5: bind the hub base URL to
// PlatformService.getApiBaseUrl()).

const { withUrlSpy } = vi.hoisted(() => ({ withUrlSpy: vi.fn() }));

vi.mock('@microsoft/signalr', () => {
  class FakeHubConnectionBuilder {
    withUrl(url: string) {
      withUrlSpy(url);
      return this;
    }
    withAutomaticReconnect() {
      return this;
    }
    build() {
      return {
        state: 'Disconnected',
        connectionId: 'fake-connection-id',
        start: vi.fn().mockResolvedValue(undefined),
        on: vi.fn(),
        off: vi.fn(),
      };
    }
  }
  return {
    HubConnectionBuilder: FakeHubConnectionBuilder,
    HubConnectionState: { Disconnected: 'Disconnected' },
  };
});

// Imported AFTER the mock is registered, per vitest hoisting rules.
import { QaStreamService } from './qa-stream.service';

describe('QaStreamService — hub URL a PlatformService mögött (M1.3, X5-döntés)', () => {
  let injector: Injector;
  let platform: PlatformService;
  let service: QaStreamService;

  beforeEach(() => {
    withUrlSpy.mockClear();
    injector = Injector.create({ providers: [PlatformService] });
    platform = injector.get(PlatformService);
    service = runInInjectionContext(injector, () => new QaStreamService());
  });

  it('weben a relatív hub-URL-t használja (nulla web-regresszió)', async () => {
    vi.spyOn(platform, 'isNative').mockReturnValue(false);
    await service.ensureConnected();
    expect(withUrlSpy).toHaveBeenCalledWith('/hubs/qa-stream');
  });

  it('natívon a PlatformService.getApiBaseUrl()-lel abszolutizált hub-URL-t használja', async () => {
    vi.spyOn(platform, 'isNative').mockReturnValue(true);
    platform.setNativeBaseUrl('https://192.168.1.50');
    await service.ensureConnected();
    expect(withUrlSpy).toHaveBeenCalledWith('https://192.168.1.50/hubs/qa-stream');
  });
});
