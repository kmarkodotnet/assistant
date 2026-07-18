import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { of, throwError } from 'rxjs';

// NOTE: this project's vitest setup does not bootstrap Angular's TestBed (see
// notifications.page.spec.ts / qa-stream.service.spec.ts). `@capacitor/network` is mocked
// so `Network.addListener` never touches a real platform bridge — the test captures the
// registered callback and invokes it directly to simulate a `networkStatusChange` event,
// exactly like `qa-stream.service.spec.ts` does for `@microsoft/signalr`.

const { addListenerMock, removeMock } = vi.hoisted(() => ({
  addListenerMock: vi.fn(),
  removeMock: vi.fn().mockResolvedValue(undefined),
}));

vi.mock('@capacitor/network', () => ({
  Network: {
    addListener: addListenerMock,
  },
}));

// Imported AFTER the mock is registered, per vitest hoisting rules.
import { HeartbeatService } from './heartbeat.service';

function createHttpClientStub(impl: () => ReturnType<HttpClient['get']>) {
  return { get: vi.fn(impl) } as unknown as HttpClient;
}

describe('HeartbeatService — M3.5 azonnali offline-jelzés (Network plugin)', () => {
  let injector: Injector;
  let networkStatusChangeCallback: (status: { connected: boolean }) => void;

  beforeEach(() => {
    vi.useFakeTimers();
    addListenerMock.mockReset();
    removeMock.mockClear();
    addListenerMock.mockImplementation((_event: string, cb: (status: { connected: boolean }) => void) => {
      networkStatusChangeCallback = cb;
      return Promise.resolve({ remove: removeMock });
    });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  function createService(httpImpl: () => ReturnType<HttpClient['get']>) {
    const httpClient = createHttpClientStub(httpImpl);
    injector = Injector.create({ providers: [{ provide: HttpClient, useValue: httpClient }] });
    return runInInjectionContext(injector, () => new HeartbeatService());
  }

  it('a networkStatusChange "connected: false" AZONNAL true-ra állítja isOffline-t, a 3 sikertelen ping megvárása nélkül', async () => {
    const service = createService(() => of(undefined));
    service.start();
    await vi.waitFor(() => expect(addListenerMock).toHaveBeenCalledWith('networkStatusChange', expect.any(Function)));

    expect(service.isOffline()).toBe(false);

    networkStatusChangeCallback({ connected: false });

    expect(service.isOffline()).toBe(true);
  });

  it('nem a heartbeat-hibaszámlálóra vár: már az 1. sikertelen ping UTÁN sem áll be offline, amíg a plugin nem jelez', async () => {
    const service = createService(() => throwError(() => new Error('network down')));
    service.start();
    await vi.waitFor(() => expect(addListenerMock).toHaveBeenCalled());

    // Egyetlen sikertelen ping (failCount=1) — a régi 3-hibás küszöb miatt még NEM offline.
    expect(service.isOffline()).toBe(false);
  });

  it('visszatéréskor (connected: true) retry()-t hív, ami újra pingel és nullázza az isOffline-t sikeres pingnél', async () => {
    let shouldFail = true;
    const service = createService(() => (shouldFail ? throwError(() => new Error('down')) : of(undefined)));
    service.start();
    await vi.waitFor(() => expect(addListenerMock).toHaveBeenCalled());

    networkStatusChangeCallback({ connected: false });
    expect(service.isOffline()).toBe(true);

    shouldFail = false;
    networkStatusChangeCallback({ connected: true });
    await vi.waitFor(() => expect(service.isOffline()).toBe(false));
  });

  it('ngOnDestroy eltávolítja a network-listenert', async () => {
    const service = createService(() => of(undefined));
    service.start();
    await vi.waitFor(() => expect(addListenerMock).toHaveBeenCalled());

    service.ngOnDestroy();
    await vi.waitFor(() => expect(removeMock).toHaveBeenCalled());
  });
});
