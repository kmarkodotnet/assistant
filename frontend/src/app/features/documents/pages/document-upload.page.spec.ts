import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { Router } from '@angular/router';
import { DocumentsFacade } from '../services/documents.facade';
import { UploadQueueService } from '../services/upload-queue.service';
import { PlatformService } from '../../../core/platform/platform.service';
import { CameraCaptureService } from '../../../core/platform/camera-capture.service';
import { ShareIntentService } from '../../../core/platform/share-intent.service';
import { DocumentUploadPage } from './document-upload.page';

// NOTE: a projekt konvenciója (lásd native-setup.service.spec.ts) szerint nincs TestBed —
// a komponenst `Injector.create` + `runInInjectionContext`-tel építjük fel, a template
// renderelése nélkül, a metódusok/logika közvetlen tesztelésére fókuszálva.

function createPage(opts: {
  isNative?: boolean;
  pendingShareFiles?: File[];
  queueItems?: ReturnType<UploadQueueService['queue']>;
  capturePhoto?: () => Promise<File | null>;
}) {
  const uploadFilesSpy = vi.fn(async () => undefined);
  const clearUploadsSpy = vi.fn();
  const facadeStub = {
    uploads: signal([]),
    uploadFiles: uploadFilesSpy,
    clearUploads: clearUploadsSpy,
  } as unknown as DocumentsFacade;

  const removeFromQueueSpy = vi.fn(async () => undefined);
  const uploadQueueStub = {
    queue: signal(opts.queueItems ?? []),
    removeFromQueue: removeFromQueueSpy,
  } as unknown as UploadQueueService;

  const platformStub = { isNative: () => opts.isNative ?? false } as PlatformService;

  const capturePhotoSpy = vi.fn(opts.capturePhoto ?? (async () => null));
  const cameraStub = { capturePhoto: capturePhotoSpy } as unknown as CameraCaptureService;

  const pendingFilesSignal = signal(opts.pendingShareFiles ?? []);
  const shareIntentStub = {
    consume: vi.fn(() => {
      const files = pendingFilesSignal();
      pendingFilesSignal.set([]);
      return files;
    }),
  } as unknown as ShareIntentService;

  const navigateSpy = vi.fn();
  const routerStub = { navigate: navigateSpy } as unknown as Router;

  const injector = Injector.create({
    providers: [
      { provide: DocumentsFacade, useValue: facadeStub },
      { provide: UploadQueueService, useValue: uploadQueueStub },
      { provide: PlatformService, useValue: platformStub },
      { provide: CameraCaptureService, useValue: cameraStub },
      { provide: ShareIntentService, useValue: shareIntentStub },
      { provide: Router, useValue: routerStub },
    ],
  });
  const page = runInInjectionContext(injector, () => new DocumentUploadPage());
  return { page, uploadFilesSpy, clearUploadsSpy, removeFromQueueSpy, capturePhotoSpy, navigateSpy };
}

describe('DocumentUploadPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  describe('megosztott fájlok (M4.2)', () => {
    it('konstruktorban átveszi a ShareIntentService pending fájljait', () => {
      const file = new File(['a'], 'megosztott.pdf', { type: 'application/pdf' });
      const { page } = createPage({ pendingShareFiles: [file] });
      expect(page.sharedFiles()).toEqual([file]);
    });

    it('confirmSharedUpload() elindítja a feltöltést és kiüríti a listát', async () => {
      const file = new File(['a'], 'megosztott.pdf', { type: 'application/pdf' });
      const { page, uploadFilesSpy } = createPage({ pendingShareFiles: [file] });

      page.confirmSharedUpload();

      expect(uploadFilesSpy).toHaveBeenCalledWith([file]);
      expect(page.sharedFiles()).toEqual([]);
    });

    it('dismissSharedFiles() csak kiüríti a listát, feltöltés NÉLKÜL', () => {
      const file = new File(['a'], 'megosztott.pdf', { type: 'application/pdf' });
      const { page, uploadFilesSpy } = createPage({ pendingShareFiles: [file] });

      page.dismissSharedFiles();

      expect(uploadFilesSpy).not.toHaveBeenCalled();
      expect(page.sharedFiles()).toEqual([]);
    });
  });

  describe('capturePhoto() (M4.1)', () => {
    it('sikeres fotózás esetén a kapott File-t a facade.uploadFiles-nek adja át', async () => {
      const photo = new File(['jpeg'], 'foto-20260101-120000.jpg', { type: 'image/jpeg' });
      const { page, uploadFilesSpy } = createPage({ isNative: true, capturePhoto: async () => photo });

      await page.capturePhoto();

      expect(uploadFilesSpy).toHaveBeenCalledWith([photo]);
    });

    it('null fotó esetén nem hív uploadFiles-t', async () => {
      const { page, uploadFilesSpy } = createPage({ isNative: true, capturePhoto: async () => null });
      await page.capturePhoto();
      expect(uploadFilesSpy).not.toHaveBeenCalled();
    });

    it('megszakított fotózás (reject) csendben elnyelődik, nem dob', async () => {
      const { page } = createPage({
        isNative: true,
        capturePhoto: async () => {
          throw Object.assign(new Error('cancelled'), { code: 'cancelled' });
        },
      });
      await expect(page.capturePhoto()).resolves.toBeUndefined();
    });
  });

  describe('offline feltöltési sor (M4.4)', () => {
    it('removeQueued() a megadott id-vel hívja a queue.removeFromQueue-t', () => {
      const { page, removeFromQueueSpy } = createPage({});
      page.removeQueued('key-1');
      expect(removeFromQueueSpy).toHaveBeenCalledWith('key-1');
    });
  });

  describe('uploadLabel', () => {
    it('minden státuszhoz magyar címkét rendel, a "queued"-ot is beleértve', () => {
      const { page } = createPage({});
      expect(page.uploadLabel('pending')).toBe('Várakozik');
      expect(page.uploadLabel('uploading')).toBe('Feltöltés...');
      expect(page.uploadLabel('done')).toBe('Kész');
      expect(page.uploadLabel('duplicate')).toBe('Már létezik');
      expect(page.uploadLabel('queued')).toBe('Sorba állítva (offline)');
      expect(page.uploadLabel('error')).toBe('Hiba');
    });
  });
});
