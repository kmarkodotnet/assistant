import { ApplicationConfig, provideZoneChangeDetection, importProvidersFrom, provideAppInitializer, inject } from '@angular/core';
import { provideRouter, withEnabledBlockingInitialNavigation, withComponentInputBinding } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { TranslateModule, TranslateLoader } from '@ngx-translate/core';
import { Observable, of } from 'rxjs';
import huTranslations from '../assets/i18n/hu.json';
import { APP_ROUTES } from './app.routes';
import { traceIdInterceptor } from './core/api/trace-id.interceptor';
import { withCredentialsInterceptor } from './core/api/with-credentials.interceptor';
import { httpErrorInterceptor } from './core/api/http-error.interceptor';
import { baseUrlInterceptor } from './core/api/base-url.interceptor';
import { NativeBootstrapService } from './core/platform/native-bootstrap.service';

/**
 * Fordításbetöltő — a fordítás BUILD-IDŐBEN beágyazva (statikus JSON-import), nem HTTP-n.
 * Ok (emulátoros smoke, 2027-01-01): natívon a `CapacitorHttp` réteg + a base-URL
 * interceptor együtt megbízhatatlanná tette az `assets/i18n/hu.json` HTTP-betöltését
 * (üres feliratok a bejelentkező oldalon), miközben a fordítás az app saját csomagjának
 * része, így semmi ok hálózaton kérni. Weben is gyorsabb (nincs extra kérés). Egyetlen
 * nyelv van (hu); ha több lesz, ugyanitt bővíthető a térkép.
 */
export class StaticTranslateLoader implements TranslateLoader {
  getTranslation(lang: string): Observable<Record<string, unknown>> {
    return of(lang === 'hu' ? (huTranslations as Record<string, unknown>) : {});
  }
}

export function createTranslateLoader(): TranslateLoader {
  return new StaticTranslateLoader();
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
