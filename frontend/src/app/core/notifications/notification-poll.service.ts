import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { App } from '@capacitor/app';
import { LocalNotifications } from '@capacitor/local-notifications';
import type { PluginListenerHandle } from '@capacitor/core';
import { PlatformService } from '../platform/platform.service';
import { NotificationsApiService, NotificationDto } from '../../features/notifications/notifications.api';
import { toLocalNotificationId } from './local-notification-id.util';
import {
  FAMILY_OS_NOTIFICATION_CHANNEL_ID,
  FAMILY_OS_NOTIFICATION_CHANNEL_NAME,
  FAMILY_OS_NOTIFICATION_CHANNEL_DESCRIPTION,
} from './notification-channel.constants';

/** M5.1 zárt döntés (08-android-port-terv-full.md, M5 kártya): 60 mp-es előtér-poll —
 * akku/intervallum-kompromisszum, termék-döntés, NE módosítsd eseti kérés nélkül. */
export const NOTIFICATION_POLL_INTERVAL_MS = 60_000;

/**
 * Android-port M5.1: mivel a `NotificationsHub` nincs fogyasztva (A2, 5. szakasz), ez a
 * service EXPLICIT pollal (`getUnreadCount`, 60s) helyettesíti a valós idejű push-t —
 * KIZÁRÓLAG natívon fut (`PlatformService` mögé zárva, M1 kötöttség). Az `@capacitor/app`
 * `appStateChange` eseménye állítja le/indítja újra a loopot a háttér/előtér váltásakor
 * (akkumulátor-kímélés — háttérben egyáltalán nem pollozunk).
 *
 * Ugyanitt regisztráljuk a natív értesítési csatornát és a
 * `localNotificationActionPerformed` listenert is (M5.3 deep link) — ez az EGYETLEN hely
 * az appban, ahol erre az eseményre feliratkozunk, mert mind az M5.1 (új feed-elem), mind
 * az M5.2 (`ReminderSyncService`, emlékeztető-ütemezés) ugyanazt a csatornát/eseményt
 * használja; az actionUrl-alapú navigáció névtér-független.
 */
@Injectable({ providedIn: 'root' })
export class NotificationPollService {
  private readonly platform = inject(PlatformService);
  private readonly api = inject(NotificationsApiService);
  private readonly router = inject(Router);

  /**
   * `null` amíg egyetlen poll válasza sem futott le — ez a sentinel kell ahhoz, hogy a
   * navbar a saját (init-kori) lekérdezését csak akkor írja felül a poll eredményével,
   * ha az ténylegesen lefutott (weben ez a signal sosem változik `null`-ról).
   */
  readonly unreadCount = signal<number | null>(null);

  private intervalId: ReturnType<typeof setInterval> | undefined;
  private lastKnownCount: number | null = null;
  private appStateHandle: PluginListenerHandle | undefined;
  private actionHandle: PluginListenerHandle | undefined;

  /** App-indításkor hívandó (app.config.ts, `provideAppInitializer`). Weben no-op. */
  async init(): Promise<void> {
    if (!this.platform.isNative()) {
      return;
    }
    await this.ensureChannel();
    this.actionHandle = await LocalNotifications.addListener('localNotificationActionPerformed', action =>
      this.handleActionPerformed(action as { notification: { extra?: { actionUrl?: string | null } } }),
    );
    this.appStateHandle = await App.addListener('appStateChange', ({ isActive }) => {
      if (isActive) {
        this.resume();
      } else {
        this.pause();
      }
    });
    // Az app (friss) indítása is "előtérbe kerülésnek" számít — azonnali poll + a loop
    // beindítása, nem kell megvárni egy appStateChange-et.
    this.resume();
  }

  /** Teszt/cleanup segéd — a valós appéletciklusban nincs explicit hívó. */
  async destroy(): Promise<void> {
    this.pause();
    await this.appStateHandle?.remove();
    await this.actionHandle?.remove();
    this.appStateHandle = undefined;
    this.actionHandle = undefined;
  }

  /** Unit-tesztelhető döntési logika (fake timers mellett hívható közvetlenül). */
  resume(): void {
    if (this.intervalId) return; // már fut — appStateChange true→true esetén no-op.
    void this.poll();
    this.intervalId = setInterval(() => void this.poll(), NOTIFICATION_POLL_INTERVAL_MS);
  }

  /** Unit-tesztelhető döntési logika. */
  pause(): void {
    if (this.intervalId) {
      clearInterval(this.intervalId);
      this.intervalId = undefined;
    }
  }

  private async poll(): Promise<void> {
    let resp;
    try {
      resp = await firstValueFrom(this.api.getUnreadCount());
    } catch {
      // Csendes hiba — natívon a (még) fel nem derített/elérhetetlen szerver mellett a
      // poll nem dobhat; az offline-állapotot a heartbeat-overlay jelzi, nem ez a service.
      return;
    }

    const newCount = resp.totalCount;
    this.unreadCount.set(newCount);

    if (this.lastKnownCount !== null && newCount > this.lastKnownCount) {
      await this.notifyNewItems(newCount - this.lastKnownCount, resp.items);
    }
    this.lastKnownCount = newCount;
  }

  private async notifyNewItems(delta: number, firstPageItems: NotificationDto[]): Promise<void> {
    let items = firstPageItems;
    if (delta > 1) {
      try {
        const feed = await firstValueFrom(this.api.getFeed(true, 1, Math.min(delta, 10)));
        items = feed.items;
      } catch {
        // marad az 1 elemes firstPageItems — jobb egy értesítés, mint egy se.
      }
    }
    if (items.length === 0) return;

    const granted = await this.ensureNotificationPermission();
    if (!granted) return;

    try {
      await LocalNotifications.schedule({
        notifications: items.map(item => ({
          id: toLocalNotificationId(item.id, 'unread-feed'),
          title: item.title,
          body: item.body ?? '',
          channelId: FAMILY_OS_NOTIFICATION_CHANNEL_ID,
          extra: { actionUrl: item.actionUrl ?? null },
        })),
      });
    } catch {
      // Natív ütemezési hiba — csendben elnyeljük, a badge (unreadCount) így is frissül.
    }
  }

  /**
   * `checkPermissions()`-t MINDIG meghívjuk, de `requestPermissions()`-t csak akkor, ha a
   * státusz `'prompt'` — ha a felhasználó egyszer elutasította, a státusz `'denied'`-ra
   * vált, és onnantól NEM kérdezünk újra minden pollnál (a kötöttség szerinti elvárás).
   */
  private async ensureNotificationPermission(): Promise<boolean> {
    const current = await LocalNotifications.checkPermissions();
    if (current.display === 'granted') return true;
    if (current.display === 'denied') return false;
    const requested = await LocalNotifications.requestPermissions();
    return requested.display === 'granted';
  }

  private async ensureChannel(): Promise<void> {
    try {
      await LocalNotifications.createChannel({
        id: FAMILY_OS_NOTIFICATION_CHANNEL_ID,
        name: FAMILY_OS_NOTIFICATION_CHANNEL_NAME,
        description: FAMILY_OS_NOTIFICATION_CHANNEL_DESCRIPTION,
        importance: 4,
      });
    } catch {
      // Android < 8 nem ismeri a csatorna-fogalmat — a plugin ilyenkor maga is no-op-ol.
    }
  }

  /** M5.3: értesítés-koppintás → deep link az `actionUrl`-re (feed-elem VAGY emlékeztető). */
  private handleActionPerformed(action: { notification: { extra?: { actionUrl?: string | null } } }): void {
    const url = action.notification.extra?.actionUrl;
    if (url) {
      void this.router.navigateByUrl(url);
    }
  }
}
