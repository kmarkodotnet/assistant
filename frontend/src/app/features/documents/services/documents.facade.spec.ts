import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { of, throwError } from 'rxjs';
import { HttpEventType } from '@angular/common/http';
import { DocumentsApiService } from './documents.api';
import { UploadQueueService } from './upload-queue.service';
import { NotificationService } from '../../../core/notifications/notification.service';
import { PlatformService } from '../../../core/platform/platform.service';
import { DocumentsFacade } from './documents.facade';

// NOTE: a `native-setup.service.spec.ts` mintája — nincs TestBed; az `inject()`-et
// használó függőségeket (`DocumentsApiService`, `UploadQueueService`, `PlatformService`,
// `NotificationService`) `Injector.create` + `runInInjectionContext`-tel látjuk el.

function createFacade(opts: {
  upload?: (...args: unknown[]) => unknown;
  list?: (...args: unknown[]) => unknown;
  isNative?: boolean;
}) {
  const apiStub = {
    upload: vi.fn(opts.upload ?? (() => of({ type: HttpEventType.Response, body: { id: 'doc-1' } }))),
    list: vi.fn(opts.list ?? (() => of({ items: [], totalCount: 0 }))),
  } as unknown as DocumentsApiService;
  const uploadQueueStub = { enqueue: vi.fn(async () => undefined) } as unknown as UploadQueueService;

  const injector = Injector.create({
    providers: [
      NotificationService,
      { provide: DocumentsApiService, useValue: apiStub },
      { provide: UploadQueueService, useValue: uploadQueueStub },
      { provide: PlatformService, useValue: { isNative: () => opts.isNative ?? true } as PlatformService },
    ],
  });
  const facade = runInInjectionContext(injector, () => new DocumentsFacade());
  return { facade, apiStub, uploadQueueStub };
}

function makeFile(name = 'szamla.jpg'): File {
  return new File(['bytes'], name, { type: 'image/jpeg' });
}

describe('DocumentsFacade.uploadFiles', () => {
  beforeEach(() => {
    vi.spyOn(globalThis.crypto, 'randomUUID').mockReturnValue('00000000-0000-0000-0000-000000000000');
  });

  it('sikeres feltöltésnél "done" státuszra áll és menti a resultId-t', async () => {
    const { facade } = createFacade({});
    await facade.uploadFiles([makeFile()]);

    const uploads = facade.uploads();
    expect(uploads).toHaveLength(1);
    expect(uploads[0]!.status).toBe('done');
    expect(uploads[0]!.resultId).toBe('doc-1');
  });

  it('409/"conflict" hibánál "duplicate" státuszra áll és kiolvassa az existingId-t', async () => {
    const existingId = '11111111-2222-3333-4444-555555555555';
    const { facade } = createFacade({
      upload: () =>
        throwError(() => ({ code: 'https://family-os.local/errors/conflict', message: `Dokumentum azonosítója: ${existingId}` })),
    });
    await facade.uploadFiles([makeFile()]);

    const uploads = facade.uploads();
    expect(uploads[0]!.status).toBe('duplicate');
    expect(uploads[0]!.existingId).toBe(existingId);
  });

  it('http_0 (hálózati hiba) natívon a feltöltési sorba kerül, NEM azonnali hibaként', async () => {
    const { facade, uploadQueueStub } = createFacade({
      upload: () => throwError(() => ({ code: 'http_0', message: 'Nincs hálózat.' })),
      isNative: true,
    });
    const file = makeFile();
    await facade.uploadFiles([file]);

    expect(uploadQueueStub.enqueue).toHaveBeenCalledWith(file, '00000000-0000-0000-0000-000000000000');
    expect(facade.uploads()[0]!.status).toBe('queued');
  });

  it('http_0 hiba WEBEN a megszokott "error" állapotot adja (nincs offline-sor a weben)', async () => {
    const { facade, uploadQueueStub } = createFacade({
      upload: () => throwError(() => ({ code: 'http_0', message: 'Nincs hálózat.' })),
      isNative: false,
    });
    await facade.uploadFiles([makeFile()]);

    expect(uploadQueueStub.enqueue).not.toHaveBeenCalled();
    expect(facade.uploads()[0]!.status).toBe('error');
  });

  it('egyéb (nem conflict, nem http_0) hibánál "error" státuszra áll az üzenettel', async () => {
    const { facade } = createFacade({
      upload: () => throwError(() => ({ code: 'http_422', message: 'Érvénytelen fájltípus.' })),
    });
    await facade.uploadFiles([makeFile()]);

    expect(facade.uploads()[0]!.status).toBe('error');
    expect(facade.uploads()[0]!.error).toBe('Érvénytelen fájltípus.');
  });
});
