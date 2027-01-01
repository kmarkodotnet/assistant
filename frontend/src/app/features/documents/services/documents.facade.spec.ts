import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import {
  HttpErrorResponse,
  HttpEventType,
  HttpRequest,
  type HttpHandlerFn,
  type HttpInterceptorFn,
} from '@angular/common/http';
import { DocumentsApiService } from './documents.api';
import { UploadQueueService } from './upload-queue.service';
import { NotificationService } from '../../../core/notifications/notification.service';
import { PlatformService } from '../../../core/platform/platform.service';
import { httpErrorInterceptor } from '../../../core/api/http-error.interceptor';
import { DocumentsFacade } from './documents.facade';

// BLOKKOLÓ #2 (code review 2027-01-01) regressziós segédlet: a VALÓDI
// `httpErrorInterceptor`-on át futtatja a hibát, nem kézzel befabrikált
// `{ code: 'http_0' }`-t — ugyanúgy, ahogy a `base-url.interceptor.spec.ts` teszi
// (ez a projekt nem bootstrapeli a TestBedet, lásd ott a megjegyzést).
function composeChain(interceptors: HttpInterceptorFn[], terminal: HttpHandlerFn): HttpHandlerFn {
  return interceptors.reduceRight<HttpHandlerFn>(
    (next, interceptor) => (req) => interceptor(req, next),
    terminal
  );
}

/** Egy VALÓDI transport-szintű hálózati hibát szimulál (nincs kapcsolat a
 * szerverhez): a böngésző/CapacitorHttp ilyenkor `status: 0`-t ad, az `error`
 * mező egy `ProgressEvent` ("error" típussal), NEM egy `ProblemDetails` JSON. */
function networkErrorResponse(): HttpErrorResponse {
  return new HttpErrorResponse({
    error: new ProgressEvent('error'),
    status: 0,
    statusText: 'Unknown Error',
    url: '/api/v1/documents',
  });
}

// NOTE: a `native-setup.service.spec.ts` mintája — nincs TestBed; az `inject()`-et
// használó függőségeket (`DocumentsApiService`, `UploadQueueService`, `PlatformService`,
// `NotificationService`) `Injector.create` + `runInInjectionContext`-tel látjuk el.

function createFacade(opts: {
  upload?: (...args: unknown[]) => unknown;
  /** Ha true, az `api.upload()` egy VALÓDI hálózati hibát (status 0) enged ki a
   * VALÓDI `httpErrorInterceptor`-on keresztül — lásd BLOKKOLÓ #2. */
  uploadNetworkError?: boolean;
  list?: (...args: unknown[]) => unknown;
  isNative?: boolean;
}) {
  // `injectorBox` (const, csak a `.current` mezője mutál): az `upload` stub csak
  // FUTÁSKOR (a teszt `uploadFiles()` hívásakor) hivatkozik az injectorra, ami csak
  // lejjebb jön létre — az `apiStub`-nak viszont a saját injectorban KELL szerepelnie
  // (`DocumentsFacade` ezen keresztül éri el).
  const injectorBox: { current?: Injector } = {};
  const apiStub = {
    upload: vi.fn(
      opts.upload ??
        (opts.uploadNetworkError
          ? () => {
              const chain = composeChain([httpErrorInterceptor], () => throwError(() => networkErrorResponse()));
              const req = new HttpRequest('POST', '/api/v1/documents', new FormData());
              return runInInjectionContext(injectorBox.current!, () => chain(req));
            }
          : () => of({ type: HttpEventType.Response, body: { id: 'doc-1' } }))
    ),
    list: vi.fn(opts.list ?? (() => of({ items: [], totalCount: 0 }))),
  } as unknown as DocumentsApiService;
  const uploadQueueStub = { enqueue: vi.fn(async () => undefined) } as unknown as UploadQueueService;
  const routerStub = { navigate: vi.fn(async () => true), url: '/' } as unknown as Router;

  const injector = Injector.create({
    providers: [
      NotificationService,
      { provide: Router, useValue: routerStub },
      { provide: DocumentsApiService, useValue: apiStub },
      { provide: UploadQueueService, useValue: uploadQueueStub },
      { provide: PlatformService, useValue: { isNative: () => opts.isNative ?? true } as PlatformService },
    ],
  });
  injectorBox.current = injector;
  const facade = runInInjectionContext(injector, () => new DocumentsFacade());
  return { facade, apiStub, uploadQueueStub, injector };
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

  it('VALÓDI hálózati hiba (status 0, a httpErrorInterceptoron át) natívon a feltöltési sorba kerül, NEM azonnali hibaként', async () => {
    // BLOKKOLÓ #2 (code review 2027-01-01): a hibát a tényleges interceptor-láncon
    // engedjük ki (ld. `uploadNetworkError`), nem egy kézzel befabrikált `{ code: 'http_0' }`-t —
    // az interceptor a kódot a ProgressEvent.type-ból ("error") képezné, NEM "http_0"-ból.
    const { facade, uploadQueueStub } = createFacade({
      uploadNetworkError: true,
      isNative: true,
    });
    const file = makeFile();
    await facade.uploadFiles([file]);

    expect(uploadQueueStub.enqueue).toHaveBeenCalledWith(file, '00000000-0000-0000-0000-000000000000');
    expect(facade.uploads()[0]!.status).toBe('queued');
  });

  it('VALÓDI hálózati hiba (status 0) WEBEN a megszokott "error" állapotot adja (nincs offline-sor a weben)', async () => {
    const { facade, uploadQueueStub } = createFacade({
      uploadNetworkError: true,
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
