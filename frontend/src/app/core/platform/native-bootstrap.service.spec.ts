import { describe, it, expect, vi } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { NativeSetupService } from './native-setup.service';
import { BackButtonService } from './back-button.service';
import { StatusBarService } from './status-bar.service';
import { NotificationPollService } from '../notifications/notification-poll.service';
import { ReminderSyncService } from '../notifications/reminder-sync.service';
import { ShareIntentService } from './share-intent.service';
import { UploadQueueService } from '../../features/documents/services/upload-queue.service';
import { NativeBootstrapService } from './native-bootstrap.service';

/**
 * SÚLYOS #4 (code review 2027-01-01): a base-URL visszaállítása MINDIG ELSŐKÉNT és
 * AWAIT-elve fusson le, a többi natív init csak EZUTÁN induljon — enélkül a
 * `ReminderSyncService.syncIfOnline()` (és a többi natív init HTTP-hívása) üres natív
 * base-URL-lel indulna el.
 */
describe('NativeBootstrapService', () => {
  function createBootstrap(
    opts: { applyPersistedBaseUrlDelayMs?: number; reminderSyncDelayMs?: number } = {}
  ) {
    const callOrder: string[] = [];

    const nativeSetupStub = {
      applyPersistedBaseUrl: vi.fn(async () => {
        if (opts.applyPersistedBaseUrlDelayMs) {
          await new Promise(resolve => setTimeout(resolve, opts.applyPersistedBaseUrlDelayMs));
        }
        callOrder.push('applyPersistedBaseUrl');
      }),
    } as unknown as NativeSetupService;

    function makeInitStub(name: string, delayMs?: number) {
      return vi.fn(async () => {
        if (delayMs) {
          await new Promise(resolve => setTimeout(resolve, delayMs));
        }
        callOrder.push(name);
      });
    }

    const backButtonStub = { init: makeInitStub('backButton') } as unknown as BackButtonService;
    const statusBarStub = { init: makeInitStub('statusBar') } as unknown as StatusBarService;
    const notificationPollStub = { init: makeInitStub('notificationPoll') } as unknown as NotificationPollService;
    const reminderSyncStub = {
      init: makeInitStub('reminderSync', opts.reminderSyncDelayMs),
    } as unknown as ReminderSyncService;
    const shareIntentStub = { init: makeInitStub('shareIntent') } as unknown as ShareIntentService;
    const uploadQueueStub = { init: makeInitStub('uploadQueue') } as unknown as UploadQueueService;

    const injector = Injector.create({
      providers: [
        { provide: NativeSetupService, useValue: nativeSetupStub },
        { provide: BackButtonService, useValue: backButtonStub },
        { provide: StatusBarService, useValue: statusBarStub },
        { provide: NotificationPollService, useValue: notificationPollStub },
        { provide: ReminderSyncService, useValue: reminderSyncStub },
        { provide: ShareIntentService, useValue: shareIntentStub },
        { provide: UploadQueueService, useValue: uploadQueueStub },
      ],
    });
    const bootstrap = runInInjectionContext(injector, () => new NativeBootstrapService());
    return { bootstrap, nativeSetupStub, reminderSyncStub, callOrder };
  }

  it('az applyPersistedBaseUrl az ELSŐ hívás, mielőtt bármelyik másik natív init elindulna', async () => {
    const { bootstrap, callOrder } = createBootstrap({ applyPersistedBaseUrlDelayMs: 5 });
    await bootstrap.init();
    // Az `init()` visszatér, amint a base-URL beállítása megtörtént és a többi init
    // el lett indítva — de azok még futhatnak háttérben, ezért várunk egy microtaskot.
    await new Promise(resolve => setTimeout(resolve, 20));

    expect(callOrder[0]).toBe('applyPersistedBaseUrl');
    expect(callOrder).toContain('reminderSync');
    expect(callOrder).toContain('notificationPoll');
    expect(callOrder).toContain('shareIntent');
    expect(callOrder).toContain('uploadQueue');
    expect(callOrder).toContain('backButton');
    expect(callOrder).toContain('statusBar');
  });

  it('a base-URL be van állítva, mire az első natív API-hívás (reminderSync.init) elindulna — még akkor is, ha az applyPersistedBaseUrl lassú', async () => {
    const { bootstrap, reminderSyncStub } = createBootstrap({ applyPersistedBaseUrlDelayMs: 10 });

    void bootstrap.init();
    // Rögtön az init() elindítása után, MIELŐTT az applyPersistedBaseUrl (10ms) lefutna,
    // a reminderSync.init() még NEM hívódhatott meg.
    expect(reminderSyncStub.init).not.toHaveBeenCalled();

    await new Promise(resolve => setTimeout(resolve, 30));
    expect(reminderSyncStub.init).toHaveBeenCalledTimes(1);
  });

  it('init() nem blokkol a többi natív init befejezéséig (gyorsan visszatér, miután elindította őket)', async () => {
    const { bootstrap } = createBootstrap({ reminderSyncDelayMs: 200 });

    const start = Date.now();
    await bootstrap.init();
    const elapsed = Date.now() - start;

    // Az `init()` nem várja be a (mockolt) 200ms-os reminderSync.init()-et.
    expect(elapsed).toBeLessThan(100);
  });
});
