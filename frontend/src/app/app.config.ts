import { ApplicationConfig, provideZoneChangeDetection, importProvidersFrom, provideAppInitializer, inject } from '@angular/core';
import { provideRouter, withEnabledBlockingInitialNavigation, withComponentInputBinding } from '@angular/router';
import { provideHttpClient, withInterceptors, HttpClient } from '@angular/common/http';
import { TranslateModule, TranslateLoader } from '@ngx-translate/core';
import { TranslateHttpLoader } from '@ngx-translate/http-loader';
import { APP_ROUTES } from './app.routes';
import { traceIdInterceptor } from './core/api/trace-id.interceptor';
import { withCredentialsInterceptor } from './core/api/with-credentials.interceptor';
import { httpErrorInterceptor } from './core/api/http-error.interceptor';
import { baseUrlInterceptor } from './core/api/base-url.interceptor';
import { NativeBootstrapService } from './core/platform/native-bootstrap.service';

/**
 * Fordításbetöltő. Az URL SZÁNDÉKOSAN abszolút (same-origin): natívon a `CapacitorHttp`
 * (capacitor.config.ts) minden HttpClient-hívást a natív rétegre terel, ami a relatív
 * `./assets/i18n/hu.json`-t nem tudja feloldani — az emulátoros smoke ezt fogta meg
 * (üres feliratok a bejelentkező oldalon). A `document.baseURI`-ra épített abszolút URL
 * weben ugyanaz marad (`https://family-os.lan/assets/i18n/`), natívon pedig a WebView
 * saját originje (`https://localhost/assets/i18n/`), amit a CapacitorHttp same-origin
 * kérésként a webes fetch-nek enged át.
 */
export function createTranslateLoader(http: HttpClient) {
  return new TranslateHttpLoader(http, translateAssetsPrefix(), '.json');
}

export function translateAssetsPrefix(baseUri: string = document.baseURI): string {
  // Gyoker-abszolut utvonal: a base path-tol (pl. /documents/upload) fuggetlenul mindig origin + /assets/i18n/
  return new URL('/assets/i18n/', baseUri).toString();
}

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(
      APP_ROUTES,
      withEnabledBlockingInitialNavigation(),
      withComponentInputBinding()
    ),
    provideHttpClient(
      // X5-döntés (08-android-port-terv-full.md §5 + M1.3): baseUrlInterceptor MINDIG utolsó
      // — a rá épülő prefix-ellenőrzések (withCredentials, trace-id) relatív URL-en futnak.
      withInterceptors([
        traceIdInterceptor,
        withCredentialsInterceptor,
        httpErrorInterceptor,
        baseUrlInterceptor,
      ])
    ),
    importProvidersFrom(
      TranslateModule.forRoot({
        defaultLanguage: 'hu',
        loader: {
          provide: TranslateLoader,
          useFactory: createTranslateLoader,
          deps: [HttpClient],
        },
      })
    ),
    // M3.3/M5/M4 (08-android-port-terv-full.md) + code review 2027-01-01 SÚLYOS #4:
    // EGYETLEN initializer, ami szekvenciálisan hívja a natív inicializálókat —
    // lásd `NativeBootstrapService` a pontos indoklásért. Először a korábbi
    // appindításból elmentett natív base-URL-t írja vissza a PlatformService-be
    // (AWAIT-elve — a `provideAppInitializer` visszatérési Promise-ját az Angular
    // a `withEnabledBlockingInitialNavigation()` miatt bevárja, tehát az első
    // route-olás/API-hívás csak EZUTÁN indul), és CSAK EZUTÁN indítja (nem
    // blokkolóan) a többi natív initet (Vissza gomb, státuszsor, értesítés-poll,
    // emlékeztető-tükrözés, share-target, offline feltöltési sor). Weben minden
    // lépés no-op.
    provideAppInitializer(() => inject(NativeBootstrapService).init()),
  ],
};
