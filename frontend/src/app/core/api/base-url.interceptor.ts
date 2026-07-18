import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { PlatformService } from '../platform/platform.service';

/**
 * X5-döntés (08-android-port-terv-full.md §5 + M1.3): a base-URL abszolutizálását a
 * HTTP-interceptor-lánc VÉGÉN kell elvégezni, MERT a korábbi interceptorok
 * (`withCredentialsInterceptor` a `/api/`/`/healthz` prefixre kapcsol, `traceIdInterceptor`
 * stb.) relatív URL-en futó string-prefix-ellenőrzést végeznek. Ha a base-URL-t a lánc
 * ELEJÉN abszolutizálnánk, ezek a prefix-ellenőrzések natívon csendben nem találnának
 * (`https://192.168.1.50/api/...` nem `startsWith('/api/')`), és a `withCredentials`
 * kikapcsolna → a session-cookie elveszne natívon.
 *
 * Ezért ez az interceptor MINDIG a legvégén regisztrálandó a `withInterceptors([...])`
 * tömbben (lásd app.config.ts) — minden korábbi interceptor még a relatív URL-t látja,
 * ez itt teszi abszolúttá, közvetlenül a HTTP-hívás elküldése előtt.
 *
 * Weben `PlatformService.getApiBaseUrl()` mindig '' → ez az interceptor no-op, a meglévő
 * relatív URL-ek változatlanul mennek (nulla web-regresszió).
 */
export const baseUrlInterceptor: HttpInterceptorFn = (req, next) => {
  const platform = inject(PlatformService);
  const baseUrl = platform.getApiBaseUrl();

  if (!baseUrl || /^[a-z][a-z0-9+.-]*:\/\//i.test(req.url)) {
    // Nincs natív base-URL (web), vagy a kérés már abszolút URL — nincs mit tenni.
    return next(req);
  }

  return next(req.clone({ url: `${baseUrl}${req.url}` }));
};
