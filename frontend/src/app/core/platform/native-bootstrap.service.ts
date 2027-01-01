import { Injectable, inject } from '@angular/core';
import { NativeSetupService } from './native-setup.service';
import { BackButtonService } from './back-button.service';
import { StatusBarService } from './status-bar.service';
import { NotificationPollService } from '../notifications/notification-poll.service';
import { ReminderSyncService } from '../notifications/reminder-sync.service';
import { ShareIntentService } from './share-intent.service';
import { UploadQueueService } from '../../features/documents/services/upload-queue.service';

/**
 * Code review 2027-01-01, SÚLYOS #4 javítása — APP_INITIALIZER sorrend.
 *
 * Korábban `app.config.ts` minden natív initet EGY-EGY külön `provideAppInitializer`-be
 * tett, a legtöbbet "fire-and-forget" (`void service.init()`, a Promise-t nem adva
 * vissza). Angular az APP_INITIALIZER-eket SZINKRON hívja meg egymás után (csak az
 * esetlegesen visszaadott Promise-okat fűzi össze `Promise.all`-lal) — tehát a
 * `NotificationPollService`/`ReminderSyncService`/`ShareIntentService`/
 * `UploadQueueService` `.init()`-je lefutott (és a `ReminderSyncService.syncIfOnline()`
 * el is indította a szinkron `GET /api/v1/reminders`-hívást), MIELŐTT az ELSŐ
 * initializer (`NativeSetupService.applyPersistedBaseUrl()`, ami a Preferences.get-et
 * awaiteli) befejeződött volna. A `baseUrlInterceptor` ekkor még üres natív base-URL-t
 * látott, a kérés csendben a WebView originre ment, és elbukott — hidegindításkor az
 * emlékeztető-tükrözés sosem futott le.
 *
 * Ez a service garantálja a helyes sorrendet: [init] ELŐSZÖR az
 * `applyPersistedBaseUrl()`-t AWAIT-eli (ez blokkolja a router kezdeti navigációját,
 * ahogy eddig is, `withEnabledBlockingInitialNavigation()` miatt) — a natív base-URL
 * tehát garantáltan be van állítva, mire BÁRMELYIK másik natív init (és az általuk
 * indított első API-hívás) elindulhatna. A TÖBBI natív init egymástól független, ezért
 * (az eredeti tervnek megfelelően, a bootstrapot nem lassítva) nem blokkolóan,
 * `Promise.allSettled`-del indul — egyikük hibája sem buktathatja/akaszthatja meg a
 * másikat vagy a bootstrapot.
 */
@Injectable({ providedIn: 'root' })
export class NativeBootstrapService {
  private readonly nativeSetup = inject(NativeSetupService);
  private readonly backButton = inject(BackButtonService);
  private readonly statusBar = inject(StatusBarService);
  private readonly notificationPoll = inject(NotificationPollService);
  private readonly reminderSync = inject(ReminderSyncService);
  private readonly shareIntent = inject(ShareIntentService);
  private readonly uploadQueue = inject(UploadQueueService);

  async init(): Promise<void> {
    await this.nativeSetup.applyPersistedBaseUrl();

    // Csak EZUTÁN indul a többi natív init — de nem várjuk be őket ITT (nem
    // blokkolják a navigációt), csak a base-URL-hez képesti SORRENDET garantáljuk.
    void Promise.allSettled([
      this.backButton.init(),
      this.statusBar.init(),
      this.notificationPoll.init(),
      this.reminderSync.init(),
      this.shareIntent.init(),
      this.uploadQueue.init(),
    ]);
  }
}
