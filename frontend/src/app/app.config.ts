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
import { BackButtonService } from './core/platform/back-button.service';
import { StatusBarService } from './core/platform/status-bar.service';
import { NotificationPollService } from './core/notifications/notification-poll.service';
import { ReminderSyncService } from './core/notifications/reminder-sync.service';
import { ShareIntentService } from './core/platform/share-intent.service';
import { UploadQueueService } from './features/documents/services/upload-queue.service';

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
    // egyszer felderített/beállított family-os szerver mellett a "Szerver címe" képernyő
    // nem indul újra minden indításnál. A Preferences-olvasás ASZINKRON (natívon
    // SharedPreferences-hívás) — a `provideAppInitializer` visszatérési Promise-ját az
    // Angular AWAIT-eli a `withEnabledBlockingInitialNavigation()` miatt, tehát az első
    // route-olás/API-hívás csak EZUTÁN indul (M3 kártya 1. pont kötöttsége). Weben no-op
    // (NativeSetupService.applyPersistedBaseUrl() rögtön visszatér, ha !isNative()).
    provideAppInitializer(() => inject(NativeSetupService).applyPersistedBaseUrl()),
    // M3/M6.1 előrehozva: a hardveres Vissza gomb bekötése — fire-and-forget (nem
    // blokkolja a bootstrapot), weben no-op.
    provideAppInitializer(() => {
      void inject(BackButtonService).init();
    }),
    // M6.2 (08-android-port-terv-full.md): a natív státuszsor színe a témához igazítva —
    // fire-and-forget, weben no-op.
    provideAppInitializer(() => {
      void inject(StatusBarService).init();
    }),
    // M5.1 (08-android-port-terv-full.md): előtér-poll a NotificationsHub helyett (A2) —
    // fire-and-forget, weben no-op.
    provideAppInitializer(() => {
      void inject(NotificationPollService).init();
    }),
    // M5.2: emlékeztető-tükrözés app-nyitáskor + előtérbe kerüléskor, csak LAN-on —
    // fire-and-forget, weben no-op.
    provideAppInitializer(() => {
      void inject(ReminderSyncService).init();
    }),

    // M4.2/M4.4 (08-android-port-terv-full.md): share-target előtöltés + offline
    // feltöltési sor indítása — fire-and-forget, weben mindkettő no-op.
    provideAppInitializer(() => {
      void inject(ShareIntentService).init();
      void inject(UploadQueueService).init();
    }),
  ],
};
