import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { of, throwError } from 'rxjs';
import { HttpEventType } from '@angular/common/http';

// NOTE: a `native-setup.service.spec.ts` mintája — nincs TestBed; `@capacitor/core`
// (`Capacitor.isNativePlatform`), `@capacitor/preferences`, `@capacitor/filesystem` és
// `@capacitor/network` mockolva, a `DocumentsApiService.upload` egy `vi.fn()`-nel
// helyettesítve.

const {
  isNativePlatformMock,
  preferencesGetMock,
  preferencesSetMock,
  writeFileMock,
  readFileMock,
  deleteFileMock,
  networkAddListenerMock,
} = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  preferencesGetMock: vi.fn(),
  preferencesSetMock: vi.fn(),
  writeFileMock: vi.fn(),
  readFileMock: vi.fn(),
  deleteFileMock: vi.fn(),
  networkAddListenerMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
}));

vi.mock('@capacitor/preferences', () => ({
  Preferences: { get: preferencesGetMock, set: preferencesSetMock },
}));

vi.mock('@capacitor/filesystem', () => ({
  Filesystem: { writeFile: writeFileMock, readFile: readFileMock, deleteFile: deleteFileMock },
  Directory: { Cache: 'CACHE' },
}));

vi.mock('@capacitor/network', () => ({
  Network: { addListener: networkAddListenerMock },
}));

import { PlatformService } from '../../../core/platform/platform.service';
import { DocumentsApiService } from './documents.api';
import { UploadQueueService } from './upload-queue.service';

function createService(uploadImpl?: (...args: unknown[]) => unknown) {
  const apiStub = { upload: vi.fn(uploadImpl ?? (() => of({}))) } as unknown as DocumentsApiService;
  const injector = Injector.create({
    providers: [PlatformService, { provide: DocumentsApiService, useValue: apiStub }],
  });
  const service = runInInjectionContext(injector, () => new UploadQueueService());
  return { service, apiStub };
}

function makeFile(name = 'szamla.jpg', content = 'fake-jpeg-bytes'): File {
  return new File([content], name, { type: 'image/jpeg' });
}

describe('UploadQueueService — M4.4 offline feltöltési sor', () => {
  const preferencesStore = new Map<string, string>();
  const cacheFiles = new Map<string, string>();

  beforeEach(() => {
    isNativePlatformMock.mockReset().mockReturnValue(true);
    preferencesStore.clear();
    cacheFiles.clear();
    preferencesGetMock.mockReset().mockImplementation(async ({ key }: { key: string }) => ({
      value: preferencesStore.get(key) ?? null,
    }));
    preferencesSetMock.mockReset().mockImplementation(async ({ key, value }: { key: string; value: string }) => {
      preferencesStore.set(key, value);
    });
    writeFileMock.mockReset().mockImplementation(async ({ path, data }: { path: string; data: string }) => {
      cacheFiles.set(path, data);
    });
    readFileMock.mockReset().mockImplementation(async ({ path }: { path: string }) => ({
      data: cacheFiles.get(path) ?? '',
    }));
    deleteFileMock.mockReset().mockImplementation(async ({ path }: { path: string }) => {
      cacheFiles.delete(path);
    });
    networkAddListenerMock.mockReset().mockResolvedValue({ remove: vi.fn() });
  });

  describe('weben', () => {
    it('enqueue/drainQueue/init no-op, nem nyúl a Filesystem/Preferences-hez', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service } = createService();
      await service.init();
      expect(writeFileMock).not.toHaveBeenCalled();
      expect(networkAddListenerMock).not.toHaveBeenCalled();
    });
  });

  describe('enqueue', () => {
    it('cache-fájlba írja a tartalmat és felveszi a sorba sha256-tal', async () => {
      const { service } = createService();
      const file = makeFile();
      await service.enqueue(file, 'key-1');

      expect(service.queue()).toHaveLength(1);
      const item = service.queue()[0]!;
      expect(item.id).toBe('key-1');
      expect(item.fileName).toBe('szamla.jpg');
      expect(item.sha256).toMatch(/^[0-9a-f]{64}$/);
      expect(writeFileMock).toHaveBeenCalledWith(
        expect.objectContaining({ data: expect.any(String), directory: 'CACHE', recursive: true })
      );
      // Perzisztálva van, hogy app-újraindítás után is megmaradjon.
      expect(preferencesStore.has('familyos.upload-queue.v1')).toBe(true);
    });

    // BLOKKOLÓ #3 (code review 2027-01-01): a cache-fájlnév MINDIG generált (uuid/
    // idempotencyKey), SOHA nem a felhasználó által adott `file.name` — ugyanaz a
    // path-traversal hibaosztály, mint a Kotlin-oldali ShareIntentPlugin.kt-ben.
    it('a Filesystem-útvonal a generált idempotencyKey, SOHA nem a (akár kártékony) file.name', async () => {
      const { service } = createService();
      const maliciousFile = makeFile('../../../shared_prefs/CapacitorStorage.xml');
      await service.enqueue(maliciousFile, 'key-uuid-1');

      const writeCall = writeFileMock.mock.calls[0]![0] as { path: string };
      expect(writeCall.path).toBe('upload-queue/key-uuid-1');
      expect(writeCall.path).not.toContain('..');
      expect(writeCall.path).not.toContain('shared_prefs');

      // Az eredeti (kártékony) név csak METAADATKÉNT él tovább, fájlrendszer-útvonalba
      // sosem kerül.
      expect(service.queue()[0]!.fileName).toBe('../../../shared_prefs/CapacitorStorage.xml');
      expect(service.queue()[0]!.cachePath).toBe('upload-queue/key-uuid-1');
    });
  });

  describe('drainQueue / retry', () => {
    it('sikeres újraküldés esetén kikerül a sorból és a cache-fájl törlődik', async () => {
      const uploadImpl = () => of({ type: HttpEventType.Response, body: { id: 'doc-1' } });
      const { service } = createService(uploadImpl);
      await service.enqueue(makeFile(), 'key-1');

      await service.drainQueue();

      expect(service.queue()).toHaveLength(0);
      expect(deleteFileMock).toHaveBeenCalled();
    });

    it('409 Conflict (már feltöltve — szerver Sha256-dedup) SIKERKÉNT kezelendő, kikerül a sorból', async () => {
      const uploadImpl = () => throwError(() => ({ code: 'conflict', message: 'Ez a fájl már fel van töltve.' }));
      const { service } = createService(uploadImpl);
      await service.enqueue(makeFile(), 'key-1');

      await service.drainQueue();

      expect(service.queue()).toHaveLength(0);
    });

    it('egyéb hiba (pl. még mindig offline) a sorban tartja az elemet és növeli attempts-et', async () => {
      const uploadImpl = () => throwError(() => ({ code: 'http_0', message: 'Nincs hálózat.' }));
      const { service } = createService(uploadImpl);
      await service.enqueue(makeFile(), 'key-1');

      await service.drainQueue();

      expect(service.queue()).toHaveLength(1);
      expect(service.queue()[0]!.attempts).toBe(1);
      expect(service.queue()[0]!.lastError).toBe('Nincs hálózat.');
    });

    it('init() betölti a perzisztált sort és a networkStatusChange-re feliratkozva automatikusan retry-z', async () => {
      // Első service: besorol egy elemet, "offline" marad.
      const uploadFail = vi.fn(() => throwError(() => ({ code: 'http_0', message: 'offline' })));
      const first = createService(uploadFail);
      await first.service.enqueue(makeFile(), 'key-1');
      await first.service.drainQueue();
      expect(first.service.queue()).toHaveLength(1);

      // Második (új app-indulást szimuláló) service: init() visszatölti a sort, majd a
      // networkStatusChange('connected') hívás sikeres uploaddal lecsökkenti a sort.
      let networkCallback: ((status: { connected: boolean }) => void) | undefined;
      networkAddListenerMock.mockImplementation(async (_event: string, cb: (s: { connected: boolean }) => void) => {
        networkCallback = cb;
        return { remove: vi.fn() };
      });
      const uploadOk = () => of({ type: HttpEventType.Response, body: { id: 'doc-1' } });
      const second = createService(uploadOk);
      await second.service.init();
      expect(second.service.queue()).toHaveLength(1);

      networkCallback?.({ connected: true });
      await Promise.resolve();
      await Promise.resolve();
      await Promise.resolve();

      expect(second.service.queue()).toHaveLength(0);
    });

    // SÚLYOS #6 (code review 2027-01-01): exponenciális backoff + max. próbálkozás.
    // NOTE: `enqueue()` (FileReader-alapú `blobToBase64`/`computeSha256Hex`) jsdom alatt
    // egy makrotaszkon (setTimeout-szerű) keresztül oldja fel a "load" eseményt — ezért a
    // `vi.useFakeTimers()`-t csak az `enqueue()` UTÁN kapcsoljuk be minden tesztben, nem
    // `beforeEach`-ben (különben a FileReader sosem "futna le" és a teszt timeoutolna).
    describe('exponenciális backoff + max. próbálkozás (SÚLYOS #6)', () => {
      afterEach(() => {
        vi.useRealTimers();
      });

      it('sikertelen próbálkozás után a drainQueue() a backoff-ablakban NEM próbálja újra', async () => {
        const uploadImpl = () => throwError(() => ({ code: 'http_0', message: 'offline' }));
        const { service } = createService(uploadImpl);
        await service.enqueue(makeFile(), 'key-1');
        vi.useFakeTimers();

        await service.drainQueue(); // 1. próbálkozás — hibás, nextRetryAt = +30s
        expect(service.queue()[0]!.attempts).toBe(1);
        expect(service.queue()[0]!.status).toBe('queued');

        // 10s múlva még a 30s-os backoff-ablakban vagyunk — NEM próbálkozik újra.
        await vi.advanceTimersByTimeAsync(10_000);
        await service.drainQueue();
        expect(service.queue()[0]!.attempts).toBe(1);

        // 30s (plusz egy kis ráhagyás) múlva a backoff lejárt — újra próbálkozik.
        await vi.advanceTimersByTimeAsync(21_000);
        await service.drainQueue();
        expect(service.queue()[0]!.attempts).toBe(2);
      });

      it('5. sikertelen próbálkozás után `failed` állapotba kerül és leáll az automatikus retry', async () => {
        const uploadImpl = () => throwError(() => ({ code: 'http_0', message: 'offline' }));
        const { service } = createService(uploadImpl);
        await service.enqueue(makeFile(), 'key-1');
        vi.useFakeTimers();

        const backoffScheduleMs = [30_000, 60_000, 5 * 60_000, 15 * 60_000, 60 * 60_000];
        for (let i = 0; i < backoffScheduleMs.length; i++) {
          await service.drainQueue();
          await vi.advanceTimersByTimeAsync(backoffScheduleMs[i]! + 1_000);
        }

        expect(service.queue()[0]!.attempts).toBe(5);
        expect(service.queue()[0]!.status).toBe('failed');

        // Egy további drainQueue() (pl. appindítás) a `failed` elemet NEM próbálja újra.
        await service.drainQueue();
        expect(service.queue()[0]!.attempts).toBe(5);
      });

      it('retryNow() egy `failed` elemet visszaállít `queued`-re és azonnal újra megpróbálja', async () => {
        const uploadFail = vi.fn(() => throwError(() => ({ code: 'http_0', message: 'offline' })));
        const { service } = createService(uploadFail);
        await service.enqueue(makeFile(), 'key-1');
        vi.useFakeTimers();

        const backoffScheduleMs = [30_000, 60_000, 5 * 60_000, 15 * 60_000, 60 * 60_000];
        for (let i = 0; i < backoffScheduleMs.length; i++) {
          await service.drainQueue();
          await vi.advanceTimersByTimeAsync(backoffScheduleMs[i]! + 1_000);
        }
        expect(service.queue()[0]!.status).toBe('failed');

        uploadFail.mockImplementation(() => of({ type: HttpEventType.Response, body: { id: 'doc-1' } }));
        await service.retryNow('key-1');

        expect(service.queue()).toHaveLength(0);
      });

      it('hálózat-visszatéréskor a backoff-ablakban lévő (de nem failed) elemet is azonnal újrapróbálja', async () => {
        const uploadImpl = vi.fn(() => throwError(() => ({ code: 'http_0', message: 'offline' })));
        let networkCallback: ((status: { connected: boolean }) => void) | undefined;
        networkAddListenerMock.mockImplementation(async (_event: string, cb: (s: { connected: boolean }) => void) => {
          networkCallback = cb;
          return { remove: vi.fn() };
        });
        const { service } = createService(uploadImpl);
        await service.init();
        await service.enqueue(makeFile(), 'key-1');
        await service.drainQueue(); // 1. próbálkozás — hibás, nextRetryAt = +30s

        // A backoff-ablakban vagyunk (nem telt el 30s), de a hálózat visszatért —
        // ezt a próbát a backoff NEM akadályozhatja.
        uploadImpl.mockImplementation(() => of({ type: HttpEventType.Response, body: { id: 'doc-1' } }));
        networkCallback?.({ connected: true });
        await Promise.resolve();
        await Promise.resolve();
        await Promise.resolve();

        expect(service.queue()).toHaveLength(0);
      });
    });
  });

  describe('removeFromQueue', () => {
    it('kiveszi az elemet a sorból és törli a cache-fájlt (felhasználói "Törlés" gomb)', async () => {
      const { service } = createService();
      await service.enqueue(makeFile(), 'key-1');
      expect(service.queue()).toHaveLength(1);

      await service.removeFromQueue('key-1');

      expect(service.queue()).toHaveLength(0);
      expect(deleteFileMock).toHaveBeenCalled();
    });
  });
});
