import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { PlatformService } from '../platform/platform.service';
import { NotificationsApiService, NotificationFeedResponse } from '../../features/notifications/notifications.api';

// NOTE: ez a kódbázis nem bootstrapol TestBedet (lásd heartbeat.service.spec.ts /
// back-button.service.spec.ts) — a Capacitor-pluginokat wholesale mockoljuk, és az
// `appStateChange`/`localNotificationActionPerformed` callback-eket elkapjuk, hogy
// közvetlenül hívhassuk őket (pont úgy, mint a heartbeat `networkStatusChange`-nél).

const {
  isNativePlatformMock,
  appAddListenerMock,
  appRemoveMock,
  createChannelMock,
  scheduleMock,
  checkPermissionsMock,
  requestPermissionsMock,
  localNotifAddListenerMock,
  localNotifRemoveMock,
} = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  appAddListenerMock: vi.fn(),
  appRemoveMock: vi.fn().mockResolvedValue(undefined),
  createChannelMock: vi.fn().mockResolvedValue(undefined),
  scheduleMock: vi.fn().mockResolvedValue({ notifications: [] }),
  checkPermissionsMock: vi.fn(),
  requestPermissionsMock: vi.fn(),
  localNotifAddListenerMock: vi.fn(),
  localNotifRemoveMock: vi.fn().mockResolvedValue(undefined),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
}));

vi.mock('@capacitor/app', () => ({
  App: { addListener: appAddListenerMock },
}));

vi.mock('@capacitor/local-notifications', () => ({
  LocalNotifications: {
    createChannel: createChannelMock,
    schedule: scheduleMock,
    checkPermissions: checkPermissionsMock,
    requestPermissions: requestPermissionsMock,
    addListener: localNotifAddListenerMock,
  },
}));

// Imported AFTER the mocks, per vitest hoisting rules.
import { NotificationPollService, NOTIFICATION_POLL_INTERVAL_MS } from './notification-poll.service';

function feedResponse(totalCount: number, items: NotificationFeedResponse['items'] = []): NotificationFeedResponse {
  return { items, totalCount, hasMore: false };
}

describe('NotificationPollService — M5.1 előtér-poll-loop', () => {
  let appStateCallback: (state: { isActive: boolean }) => void;
  let actionPerformedCallback: (action: { notification: { extra?: { actionUrl?: string | null } } }) => void;
  let navigateByUrlMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.useFakeTimers();
    isNativePlatformMock.mockReset();
    appAddListenerMock.mockReset();
    createChannelMock.mockClear();
    scheduleMock.mockClear();
    checkPermissionsMock.mockReset();
    requestPermissionsMock.mockReset();
    localNotifAddListenerMock.mockReset();
    navigateByUrlMock = vi.fn();

    appAddListenerMock.mockImplementation((event: string, cb: typeof appStateCallback) => {
      if (event === 'appStateChange') appStateCallback = cb;
      return Promise.resolve({ remove: appRemoveMock });
    });
    localNotifAddListenerMock.mockImplementation((event: string, cb: typeof actionPerformedCallback) => {
      if (event === 'localNotificationActionPerformed') actionPerformedCallback = cb;
      return Promise.resolve({ remove: localNotifRemoveMock });
    });
    checkPermissionsMock.mockResolvedValue({ display: 'granted' });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  function createService(getUnreadCountImpl: () => ReturnType<NotificationsApiService['getUnreadCount']>) {
    const api = {
      getUnreadCount: vi.fn(getUnreadCountImpl),
      getFeed: vi.fn(),
    } as unknown as NotificationsApiService;
    const router = { navigateByUrl: navigateByUrlMock } as unknown as Router;
    const injector = Injector.create({
      providers: [
        PlatformService,
        { provide: NotificationsApiService, useValue: api },
        { provide: Router, useValue: router },
      ],
    });
    const service = runInInjectionContext(injector, () => new NotificationPollService());
    return { service, api };
  }

  describe('weben (nem natív)', () => {
    it('init() no-op: nem iratkozik fel semmire, nem indít pollt', async () => {
      isNativePlatformMock.mockReturnValue(false);
      const { service, api } = createService(() => of(feedResponse(0)));

      await service.init();

      expect(appAddListenerMock).not.toHaveBeenCalled();
      expect(createChannelMock).not.toHaveBeenCalled();
      expect(api.getUnreadCount).not.toHaveBeenCalled();
      expect(service.unreadCount()).toBeNull();
    });
  });

  describe('natívon', () => {
    it('init() csatornát hoz létre, feliratkozik appStateChange-re és azonnal pollol', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, api } = createService(() => of(feedResponse(3)));

      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      expect(createChannelMock).toHaveBeenCalledWith(
        expect.objectContaining({ id: 'family-os-default', name: 'Family OS' }),
      );
      expect(service.unreadCount()).toBe(3);
    });

    it('60 mp-enként újra pollol, amíg előtérben van', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, api } = createService(() => of(feedResponse(1)));
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      expect(api.getUnreadCount).toHaveBeenCalledTimes(2);

      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      expect(api.getUnreadCount).toHaveBeenCalledTimes(3);
    });

    it('háttérbe kerüléskor (isActive=false) leáll a loop — 60 mp múlva sincs új poll', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, api } = createService(() => of(feedResponse(1)));
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      appStateCallback({ isActive: false });
      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS * 3);

      expect(api.getUnreadCount).toHaveBeenCalledTimes(1);
    });

    it('előtérbe kerüléskor (isActive=true) azonnal pollol és újraindítja a loopot', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service, api } = createService(() => of(feedResponse(1)));
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      appStateCallback({ isActive: false });
      appStateCallback({ isActive: true });
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(2));

      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      expect(api.getUnreadCount).toHaveBeenCalledTimes(3);
    });

    it('nőtt az olvasatlan szám (delta=1) → rendszer-értesítést ütemez az első feed-elemből', async () => {
      isNativePlatformMock.mockReturnValue(true);
      let count = 2;
      const item = { id: 'n-1', type: 'DailyDigest', title: 'Napi összefoglaló', actionUrl: '/dashboard', createdUtc: '2026-12-31T08:00:00Z' };
      const { service, api } = createService(() => of(feedResponse(count, [item])));
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));
      expect(scheduleMock).not.toHaveBeenCalled(); // első poll — nincs előző érték, nem "nőtt"

      count = 3;
      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      await vi.waitFor(() => expect(scheduleMock).toHaveBeenCalledTimes(1));

      expect(scheduleMock).toHaveBeenCalledWith({
        notifications: [
          expect.objectContaining({ title: 'Napi összefoglaló', channelId: 'family-os-default' }),
        ],
      });
    });

    it('delta>1 esetén a getFeed(true,1,delta)-t hívja meg a legújabb elemekért', async () => {
      isNativePlatformMock.mockReturnValue(true);
      let count = 1;
      const { service, api } = createService(() => of(feedResponse(count, [{ id: 'n-1', type: 'X', title: 'A', createdUtc: 't' }])));
      (api.getFeed as ReturnType<typeof vi.fn>).mockReturnValue(
        of(feedResponse(4, [
          { id: 'n-2', type: 'X', title: 'B', createdUtc: 't' },
          { id: 'n-3', type: 'X', title: 'C', createdUtc: 't' },
          { id: 'n-4', type: 'X', title: 'D', createdUtc: 't' },
        ])),
      );
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      count = 4;
      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      await vi.waitFor(() => expect(scheduleMock).toHaveBeenCalledTimes(1));

      expect(api.getFeed).toHaveBeenCalledWith(true, 1, 3);
      expect(scheduleMock.mock.calls[0][0].notifications).toHaveLength(3);
    });

    it('engedély megtagadva (denied) → nem ütemez értesítést, és nem kér engedélyt újra', async () => {
      isNativePlatformMock.mockReturnValue(true);
      checkPermissionsMock.mockResolvedValue({ display: 'denied' });
      let count = 1;
      const { service, api } = createService(() => of(feedResponse(count, [{ id: 'n-1', type: 'X', title: 'A', createdUtc: 't' }])));
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      count = 2;
      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(2));

      expect(scheduleMock).not.toHaveBeenCalled();
      expect(requestPermissionsMock).not.toHaveBeenCalled();
    });

    it('"prompt" státusznál egyszer kér engedélyt; utána a checkPermissions már "denied"-ot ad, nem kérdez újra', async () => {
      isNativePlatformMock.mockReturnValue(true);
      checkPermissionsMock.mockResolvedValueOnce({ display: 'prompt' }).mockResolvedValue({ display: 'denied' });
      requestPermissionsMock.mockResolvedValue({ display: 'denied' });
      let count = 1;
      const { service, api } = createService(() => of(feedResponse(count, [{ id: 'n-1', type: 'X', title: 'A', createdUtc: 't' }])));
      await service.init();
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(1));

      count = 2;
      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(2));
      expect(requestPermissionsMock).toHaveBeenCalledTimes(1);

      count = 3;
      await vi.advanceTimersByTimeAsync(NOTIFICATION_POLL_INTERVAL_MS);
      await vi.waitFor(() => expect(api.getUnreadCount).toHaveBeenCalledTimes(3));
      expect(requestPermissionsMock).toHaveBeenCalledTimes(1); // nincs új kérés
    });

    it('M5.3: értesítés-koppintás (localNotificationActionPerformed) navigál az actionUrl-re', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => of(feedResponse(0)));
      await service.init();
      await vi.waitFor(() => expect(localNotifAddListenerMock).toHaveBeenCalled());

      actionPerformedCallback({ notification: { extra: { actionUrl: '/dashboard' } } });

      expect(navigateByUrlMock).toHaveBeenCalledWith('/dashboard');
    });

    it('koppintás actionUrl nélkül nem navigál', async () => {
      isNativePlatformMock.mockReturnValue(true);
      const { service } = createService(() => of(feedResponse(0)));
      await service.init();
      await vi.waitFor(() => expect(localNotifAddListenerMock).toHaveBeenCalled());

      actionPerformedCallback({ notification: {} });

      expect(navigateByUrlMock).not.toHaveBeenCalled();
    });
  });
});
