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
import { NativeSetupService } from './core/platform/native-setup.service';

export function createTranslateLoader(http: HttpClient) {
  return new TranslateHttpLoader(http, './assets/i18n/', '.json');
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
    // M3.3 (08-android-port-terv-full.md): a korábbi appindításból elmentett natív
    // base-URL-t a router/guardok ELŐTT visszaírjuk a PlatformService-be — így egy már
    // egyszer felderített/beállított family-os szerver mellett a varázsló nem indul
    // újra minden indításnál. Weben no-op (NativeSetupService.applyPersistedBaseUrl()
    // rögtön visszatér, ha !isNative()).
    provideAppInitializer(() => {
      inject(NativeSetupService).applyPersistedBaseUrl();
    }),
  ],
};
