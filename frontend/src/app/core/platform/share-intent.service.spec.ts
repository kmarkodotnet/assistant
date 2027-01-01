import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';

// NOTE: a `native-setup.service.spec.ts` mintája — ez a projekt nem bootstrapolja a
// TestBed-et; a `@capacitor/core` (`Capacitor.isNativePlatform` + `registerPlugin`),
// `@capacitor/app` (`App.addListener`) és `@capacitor/filesystem` (`Filesystem.readFile`)
// mockolva, a service-t `Injector.create` + `runInInjectionContext`-tel építjük fel.

const {
  isNativePlatformMock,
  getPendingSharesMock,
  clearMock,
  appAddListenerMock,
  readFileMock,
} = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  getPendingSharesMock: vi.fn(),
  clearMock: vi.fn(),
  appAddListenerMock: vi.fn(),
  readFileMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
  registerPlugin: () => ({ getPendingShares: getPendingSharesMock, clear: clearMock }),
}));

vi.mock('@capacitor/app', () => ({
  App: { addListener: appAddListenerMock },
}));

vi.mock('@capacitor/filesystem', () => ({
  Filesystem: { readFile: readFileMock },
}));

import { PlatformService } from './platform.service';
import { ShareIntentService } from './share-intent.service';

function createService() {
  const injector = Injector.create({ providers: [PlatformService] });
  return runInInjectionContext(injector, () => new ShareIntentService());
}

describe('ShareIntentService — M4.2 share-target előtöltés', () => {
  beforeEach(() => {
    isNativePlatformMock.mockReset();
    getPendingSharesMock.mockReset();
    clearMock.mockReset().mockResolvedValue(undefined);
    appAddListenerMock.mockReset().mockResolvedValue({ remove: vi.fn() });
    readFileMock.mockReset();
  });

  describe('weben (nulla web-regresszió)', () => {
    it('init() nem kérdez le semmit és nem iratkozik fel resume-ra', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const service = createService();
      await service.init();
      expect(getPendingSharesMock).not.toHaveBeenCalled();
      expect(appAddListenerMock).not.toHaveBeenCalled();
    });

    it('refresh() no-op', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const service = createService();
      await service.refresh();
      expect(getPendingSharesMock).not.toHaveBeenCalled();
      expect(service.pendingFiles()).toEqual([]);
    });
  });

  describe('natívon', () => {
    it('refresh() a plugin fájljait File-lá alakítja, a signalhoz fűzi, és kiüríti a natív listát', async () => {
      isNativePlatformMock.mockReturnValue(true);
      getPendingSharesMock.mockResolvedValue({
        files: [{ path: '/cache/shared-intents/1-szamla.pdf', mimeType: 'application/pdf', name: 'szamla.pdf', size: 1234 }],
      });
      readFileMock.mockResolvedValue({ data: btoa('pdf-tartalom') });

      const service = createService();
      await service.refresh();

      expect(service.pendingFiles()).toHaveLength(1);
      expect(service.pendingFiles()[0]!.name).toBe('szamla.pdf');
      expect(service.pendingFiles()[0]!.type).toBe('application/pdf');
      expect(clearMock).toHaveBeenCalledTimes(1);
    });

    it('üres pending-lista esetén nem hívja a clear()-t (nincs mit törölni)', async () => {
      isNativePlatformMock.mockReturnValue(true);
      getPendingSharesMock.mockResolvedValue({ files: [] });
      const service = createService();
      await service.refresh();
      expect(clearMock).not.toHaveBeenCalled();
      expect(service.pendingFiles()).toEqual([]);
    });

    it('egy fájl beolvasási hibája nem dob — a sikeres fájlok megmaradnak a listában', async () => {
      isNativePlatformMock.mockReturnValue(true);
      getPendingSharesMock.mockResolvedValue({
        files: [
          { path: '/bad', mimeType: 'application/pdf', name: 'bad.pdf', size: 1 },
          { path: '/good', mimeType: 'application/pdf', name: 'good.pdf', size: 1 },
        ],
      });
      readFileMock.mockImplementation(async ({ path }: { path: string }) => {
        if (path === '/bad') throw new Error('read-failed');
        return { data: btoa('ok') };
      });

      const service = createService();
      await service.refresh();

      expect(service.pendingFiles().map(f => f.name)).toEqual(['good.pdf']);
    });

    it('init() egyszer lekérdez és feliratkozik a resume eseményre', async () => {
      isNativePlatformMock.mockReturnValue(true);
      getPendingSharesMock.mockResolvedValue({ files: [] });
      const service = createService();
      await service.init();
      expect(getPendingSharesMock).toHaveBeenCalledTimes(1);
      expect(appAddListenerMock).toHaveBeenCalledWith('resume', expect.any(Function));
    });

    it('a resume-listener hívásakor újra lekérdez', async () => {
      isNativePlatformMock.mockReturnValue(true);
      getPendingSharesMock.mockResolvedValue({ files: [] });
      let resumeCallback: (() => void) | undefined;
      appAddListenerMock.mockImplementation(async (_event: string, cb: () => void) => {
        resumeCallback = cb;
        return { remove: vi.fn() };
      });
      const service = createService();
      await service.init();

      getPendingSharesMock.mockResolvedValue({
        files: [{ path: '/x', mimeType: 'application/pdf', name: 'x.pdf', size: 1 }],
      });
      readFileMock.mockResolvedValue({ data: btoa('x') });
      resumeCallback?.();
      await Promise.resolve();
      await Promise.resolve();

      expect(getPendingSharesMock).toHaveBeenCalledTimes(2);
    });
  });

  describe('consume()', () => {
    it('visszaadja az aktuális fájlokat és kiüríti a signalt', async () => {
      isNativePlatformMock.mockReturnValue(true);
      getPendingSharesMock.mockResolvedValue({
        files: [{ path: '/x', mimeType: 'application/pdf', name: 'x.pdf', size: 1 }],
      });
      readFileMock.mockResolvedValue({ data: btoa('x') });
      const service = createService();
      await service.refresh();

      const consumed = service.consume();
      expect(consumed).toHaveLength(1);
      expect(service.pendingFiles()).toEqual([]);
    });
  });
});
