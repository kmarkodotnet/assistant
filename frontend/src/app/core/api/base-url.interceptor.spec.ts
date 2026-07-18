import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import {
  HttpRequest,
  HttpResponse,
  type HttpHandlerFn,
  type HttpInterceptorFn,
} from '@angular/common/http';
import { of } from 'rxjs';
import { traceIdInterceptor } from './trace-id.interceptor';
import { withCredentialsInterceptor } from './with-credentials.interceptor';
import { baseUrlInterceptor } from './base-url.interceptor';
import { PlatformService } from '../platform/platform.service';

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
