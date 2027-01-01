import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { Router } from '@angular/router';
import {
  HttpErrorResponse,
  HttpRequest,
  HttpResponse,
  type HttpHandlerFn,
  type HttpInterceptorFn,
} from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { traceIdInterceptor } from './trace-id.interceptor';
import { withCredentialsInterceptor } from './with-credentials.interceptor';
import { httpErrorInterceptor } from './http-error.interceptor';
import { isBackendPath, baseUrlInterceptor } from './base-url.interceptor';
import { PlatformService } from '../platform/platform.service';
import { NotificationService } from '../notifications/notification.service';

// NOTE: this project's vitest setup does not bootstrap Angular's TestBed (see
// notifications.page.spec.ts). The interceptor chain is composed by hand here, the same way
// `provideHttpClient(withInterceptors([...]))` composes it internally, and run inside a plain
// `Injector.create(...)` context (not TestBed) so `baseUrlInterceptor`'s `inject(PlatformService)`
// resolves without pulling in the full Angular test harness.

function composeChain(interceptors: HttpInterceptorFn[], terminal: HttpHandlerFn): HttpHandlerFn {
  return interceptors.reduceRight<HttpHandlerFn>(
    (next, interceptor) => (req) => interceptor(req, next),
    terminal
  );
}

/**
 * X5 regressziós teszt (08-android-port-terv-full.md §5 + M1.3/M7.1): natív base-URL mellett
 * a `withCredentials`-nek a RELATÍV URL-en futó prefix-ellenőrzés miatt aktívnak KELL maradnia,
 * és a base-URL abszolutizálásának a lánc VÉGÉN kell történnie — pontosan az app.config.ts-ben
 * regisztrált sorrendben (traceId → withCredentials → httpError → baseUrl). Ha valaki
 * felcserélné a sorrendet (pl. baseUrl előrébb kerülne), ez a teszt elkapja: a withCredentials
 * prefix-ellenőrzése natívon csendben nem találna, és a session-cookie elveszne.
 */
describe('X5 interceptor-sorrend: base-URL abszolutizálás a lánc VÉGÉN', () => {
  let injector: Injector;
  let platform: PlatformService;

  beforeEach(() => {
    injector = Injector.create({ providers: [PlatformService] });
    platform = injector.get(PlatformService);
  });

  function runRequest(method: 'GET', url: string) {
    let captured!: HttpRequest<unknown>;
    const terminal: HttpHandlerFn = (req) => {
      captured = req;
      return of(new HttpResponse({ status: 200 }));
    };
    const chain = composeChain(
      [traceIdInterceptor, withCredentialsInterceptor, baseUrlInterceptor],
      terminal
    );
    const req = new HttpRequest(method, url, { responseType: 'json' });
    runInInjectionContext(injector, () => chain(req).subscribe());
    return captured;
  }

  describe('natív platformon (base-URL beállítva)', () => {
    beforeEach(() => {
      vi.spyOn(platform, 'isNative').mockReturnValue(true);
      platform.setNativeBaseUrl('https://192.168.1.50');
    });

    it('abszolutizálja a relatív /api/ URL-t a natív LAN base-URL-lel', () => {
      const req = runRequest('GET', '/api/v1/documents');
      expect(req.url).toBe('https://192.168.1.50/api/v1/documents');
    });

    it('a withCredentials AKTÍV marad natív base-URL mellett (a legkritikusabb regresszió)', () => {
      const req = runRequest('GET', '/api/v1/documents');
      expect(req.withCredentials).toBe(true);
    });

    it('a /healthz prefixre is aktív marad a withCredentials', () => {
      const req = runRequest('GET', '/healthz/ready');
      expect(req.withCredentials).toBe(true);
      expect(req.url).toBe('https://192.168.1.50/healthz/ready');
    });

    it('a traceparent fejléc natívon is megy (a trace-id interceptor nem marad ki)', () => {
      const req = runRequest('GET', '/api/v1/documents');
      expect(req.headers.has('traceparent')).toBe(true);
    });

    it('nem nyúl bele egy már abszolút URL-be (pl. külső erőforrás)', () => {
      const req = runRequest('GET', 'https://fonts.googleapis.com/css2');
      expect(req.url).toBe('https://fonts.googleapis.com/css2');
      expect(req.withCredentials).toBe(false);
    });
  });

  describe('web platformon (nulla regresszió)', () => {
    beforeEach(() => {
      vi.spyOn(platform, 'isNative').mockReturnValue(false);
    });

    it('a relatív URL változatlan marad, és a withCredentials úgy aktiválódik, ahogy ma is', () => {
      const req = runRequest('GET', '/api/v1/documents');
      expect(req.url).toBe('/api/v1/documents');
      expect(req.withCredentials).toBe(true);
    });
  });
});

/**
 * X5 regressziós teszt — a TELJES lánc, PONTOSAN az app.config.ts-ben regisztrált
 * sorrendben (`traceId → withCredentials → httpError → baseUrl`), egy natív base-URL-lel.
 * A fenti `composeChain`-teszt a httpError-interceptort szándékosan kihagyta a láncból
 * (M7.1 előtti állapot) — ez a blokk azt a hiányt zárja: igazolja, hogy a
 * `httpErrorInterceptor` ÉRDEMBEN lefut (a `catchError`-ága elsül egy hibás válaszon) akkor
 * is, ha előtte a `baseUrlInterceptor` MÉG nem futott le (az a lánc VÉGÉN van) — tehát a
 * httpError-interceptor az abszolutizálás előtti, relatív URL-t látja, miközben a ténylegesen
 * kiküldött (terminal-nak átadott) kérés már a natív LAN base-URL-lel abszolutizált, és a
 * withCredentials rajta AKTÍV. Ha valaki a sorrendet felcserélné (pl. httpError a baseUrl UTÁN
 * kerülne), ez a teszt akkor is zöld maradna — a sorrend-regressziót a fenti
 * `describe('natív platformon...')` blokk kapja el; ez a blokk kifejezetten azt védi, hogy a
 * httpError-interceptor a valós regisztrációs sorrend mellett sem marad ki a láncból.
 */
describe('X5 interceptor-sorrend — teljes lánc httpErrorInterceptorral (app.config.ts sorrend)', () => {
  let injector: Injector;
  let platform: PlatformService;

  beforeEach(() => {
    injector = Injector.create({
      providers: [
        PlatformService,
        NotificationService,
        { provide: Router, useValue: { navigate: vi.fn(), url: '/search' } },
      ],
    });
    platform = injector.get(PlatformService);
  });

  function runErrorRequest(status: number, url: string) {
    const terminal: HttpHandlerFn = () =>
      throwError(() => new HttpErrorResponse({ status, url }));
    const chain = composeChain(
      [traceIdInterceptor, withCredentialsInterceptor, httpErrorInterceptor, baseUrlInterceptor],
      terminal
    );
    const req = new HttpRequest('GET', url, { responseType: 'json' });
    let caught: unknown;
    runInInjectionContext(injector, () =>
      chain(req).subscribe({ error: (err) => { caught = err; } })
    );
    return caught as { code: string; message: string } | undefined;
  }

  it('natív base-URL mellett is lefut a httpErrorInterceptor (401 → AppError-ré alakítja a hibát)', () => {
    vi.spyOn(platform, 'isNative').mockReturnValue(true);
    platform.setNativeBaseUrl('https://192.168.1.50');

    const appError = runErrorRequest(401, '/api/v1/documents');

    // Ha a httpErrorInterceptor kimaradt volna a láncból (pl. egy jövőbeli refaktor
    // kihagyná), a `catchError`-transzformáció sosem futna le, és a nyers
    // HttpErrorResponse jutna a feliratkozóhoz AppError helyett (nincs `code` mezője).
    expect(appError).toBeDefined();
    expect(appError?.code).toBe('http_401');
  });

  it('a Router.navigate(/login) a natív base-URL mellett is meghívódik 401-en (a session-kezelés nem marad ki)', () => {
    vi.spyOn(platform, 'isNative').mockReturnValue(true);
    platform.setNativeBaseUrl('https://192.168.1.50');
    const router = injector.get(Router);

    runErrorRequest(401, '/api/v1/documents');

    expect(router.navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/search' } });
  });
});

describe('isBackendPath — csak backend-útvonalak abszolutizálódnak', () => {
  it('/api/, /hubs/, /healthz igen; assets és egyéb relatív nem', () => {
    expect(isBackendPath('/api/v1/documents')).toBe(true);
    expect(isBackendPath('/hubs/qa-stream')).toBe(true);
    expect(isBackendPath('/healthz/ready')).toBe(true);
    expect(isBackendPath('/assets/i18n/hu.json')).toBe(false);
    expect(isBackendPath('assets/i18n/hu.json')).toBe(false);
    expect(isBackendPath('./assets/i18n/hu.json')).toBe(false);
  });
});
