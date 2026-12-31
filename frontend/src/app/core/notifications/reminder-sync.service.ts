import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { App } from '@capacitor/app';
import { LocalNotifications } from '@capacitor/local-notifications';
import type { PluginListenerHandle } from '@capacitor/core';
import { PlatformService } from '../platform/platform.service';
import { HeartbeatService } from '../realtime/heartbeat.service';
import { RemindersApiService, ReminderDto } from '../../features/reminders/reminders.api';
import { toLocalNotificationId, isLocalNotificationIdInNamespace } from './local-notification-id.util';
import { FAMILY_OS_NOTIFICATION_CHANNEL_ID } from './notification-channel.constants';

/** A `ReminderDto.status` értékei közül csak ez jelent "még esedékes, ütemezhető"
 * állapotot (FamilyOs.Domain.Enums.ReminderStatus: Scheduled | Fired | Acknowledged |
 * Skipped | Failed | Cancelled) — a többi már lezárt/elavult, nem kell rá natív alarm. */
const SCHEDULABLE_STATUS = 'Scheduled';

/**
 * Android-port M5.2 (08-android-port-terv-full.md, M5 kártya, "M5-b feloldva"):
 * emlékeztető-tükrözés natív `AlarmManager`-ütemezésre.
 *
 * **Opportunista, LAN-only (ADR-0003):** a `GET /api/v1/reminders` csak a családi
 * LAN-on érhető el, ezért ez a sync app-nyitáskor és előtérbe kerüléskor próbálkozik;
 * ha a `HeartbeatService.isOffline()` szerint nincs kapcsolat, CSENDBEN no-op (nincs
 * hibaüzenet, nincs crash). Emiatt a "zárt app mellett is szól" ígéret csak a
 * LEGUTÓBB sikeresen szinkronizált emlékeztetőkre igaz.
 *
 * **6 óránkénti háttér-WorkManager-szinkron NEM ennek a kártyának a scope-ja**: a
 * `@capacitor/local-notifications`-nek nincs WorkManager-API-ja — egy valódi
 * "hálózat nélkül is frissül 6 óránként" megoldáshoz saját natív Kotlin
 * WorkManager-worker + BroadcastReceiver kellene, Capacitor-pluginon kívül. Ez a port
 * terve szerint is tudatos backlog-tétel (lásd docs/android/README.md M5 szakasz) —
 * NEM hiányzó funkció, hanem dokumentált korlát.
 *
 * **Exact-alarm:** `allowWhileIdle: true`-val ütemezünk — Android 12+-on ehhez a
 * SCHEDULE_EXACT_ALARM különleges engedély kell (Manifest + Beállítások oldal, lásd
 * `PreferencesPage`). Enélkül a natív plugin automatikusan egy inexact ütemezésre esik
 * vissza (pár perces csúszás lehet) — ez a dokumentált, elfogadott natív fallback.
 */
@Injectable({ providedIn: 'root' })
export class ReminderSyncService {
  private readonly platform = inject(PlatformService);
  private readonly heartbeat = inject(HeartbeatService);
  private readonly remindersApi = inject(RemindersApiService);

  private appStateHandle: PluginListenerHandle | undefined;

  /** App-indításkor hívandó (app.config.ts, `provideAppInitializer`). Weben no-op. */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    void this.syncIfOnline(); // app-nyitás
    this.appStateHandle = await App.addListener('appStateChange', ({ isActive }) => {
      if (isActive) {
        void this.syncIfOnline(); // előtérbe kerülés
      }
    });
  }

  async destroy(): Promise<void> {
    await this.appStateHandle?.remove();
    this.appStateHandle = undefined;
  }

  /**
   * A tényleges szinkron-logika — külön metódusban, hogy unit-tesztben közvetlenül
   * hívható legyen (nem kell az appStateChange-eseményre/App-initre várni).
   */
  async syncIfOnline(): Promise<void> {
    if (!this.platform.isNative()) return;
    if (this.heartbeat.isOffline()) return;

    let groups;
    try {
      groups = await firstValueFrom(this.remindersApi.list(true));
    } catch {
      return; // LAN épp elérhetetlenné vált a kérés közben — no-op, nincs crash.
    }

    const desired = [...groups.now, ...groups.week].filter(r => r.status === SCHEDULABLE_STATUS);
    const desiredIds = new Set(desired.map(r => toLocalNotificationId(r.id, 'reminder')));

    try {
      const pending = await LocalNotifications.getPending();
      const obsolete = pending.notifications
        .filter(n => isLocalNotificationIdInNamespace(n.id, 'reminder') && !desiredIds.has(n.id))
        .map(n => ({ id: n.id }));
      if (obsolete.length > 0) {
        await LocalNotifications.cancel({ notifications: obsolete });
      }
      if (desired.length > 0) {
        await LocalNotifications.schedule({ notifications: desired.map(r => this.toSchedule(r)) });
      }
    } catch {
      // Natív ütemezési hiba (pl. az exact-alarm engedély hiánya egy korábbi Android-
      // verzión) — csendben elnyeljük; a Beállítások oldal jelzi az engedély-állapotot.
    }
  }

  private toSchedule(reminder: ReminderDto) {
    const isTask = !!reminder.taskId;
    // Ugyanaz a cím/szöveg-minta, mint a backend DueReminderDispatcher.GetReminderBody/
    // GetActionUrl-je (src/FamilyOs.Workers/Services/DueReminderDispatcher.cs) — a natívon
    // tükrözött emlékeztető ne térjen el attól, amit a felhasználó a szerver-oldali
    // értesítésnél megszokott.
    return {
      id: toLocalNotificationId(reminder.id, 'reminder'),
      title: 'Family OS emlékeztető',
      body: isTask ? `Feladat emlékeztető: ${reminder.taskId}` : `Határidő emlékeztető: ${reminder.deadlineId}`,
      channelId: FAMILY_OS_NOTIFICATION_CHANNEL_ID,
      extra: { actionUrl: isTask ? `/tasks/${reminder.taskId}` : `/deadlines/${reminder.deadlineId}` },
      schedule: {
        at: new Date(reminder.triggerUtc),
        allowWhileIdle: true,
      },
    };
  }
}
