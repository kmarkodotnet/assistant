import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { of, throwError } from 'rxjs';
import { PlatformService } from '../platform/platform.service';
import { HeartbeatService } from '../realtime/heartbeat.service';
import { RemindersApiService, ReminderGroupDto } from '../../features/reminders/reminders.api';
import { toLocalNotificationId } from './local-notification-id.util';

// NOTE: ez a kódbázis nem bootstrapol TestBedet — lásd heartbeat.service.spec.ts /
// notification-poll.service.spec.ts ugyanezt a mintát (wholesale Capacitor-mock).

const { isNativePlatformMock, appAddListenerMock, getPendingMock, cancelMock, scheduleMock } = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  appAddListenerMock: vi.fn().mockResolvedValue({ remove: vi.fn() }),
  getPendingMock: vi.fn(),
  cancelMock: vi.fn().mockResolvedValue(undefined),
  scheduleMock: vi.fn().mockResolvedValue({ notifications: [] }),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
}));

vi.mock('@capacitor/app', () => ({
  App: { addListener: appAddListenerMock },
}));

vi.mock('@capacitor/local-notifications', () => ({
  LocalNotifications: {
    getPending: getPendingMock,
    cancel: cancelMock,
    schedule: scheduleMock,
  },
}));

// Imported AFTER the mocks, per vitest hoisting rules.
import { ReminderSyncService } from './reminder-sync.service';

function reminder(overrides: Partial<ReminderGroupDto['now'][number]> = {}) {
  return {
    id: 'r-1',
    targetUserAccountId: 'u-1',
    channel: 'InApp',
    status: 'Scheduled',
    triggerUtc: '2026-12-31T12:00:00Z',
    escalationLevel: 0,
    createdByUserAccountId: 'u-1',
    createdUtc: '2026-12-01T00:00:00Z',
    updatedUtc: '2026-12-01T00:00:00Z',
    ...overrides,
  };
}

function groupDto(overrides: Partial<ReminderGroupDto> = {}): ReminderGroupDto {
  return { now: [], week: [], later: [], missed: [], ...overrides };
}

describe('ReminderSyncService — M5.2 emlékeztető-tükrözés (opportunista, LAN-only)', () => {
  let isOffline: ReturnType<typeof signal<boolean>>;

  beforeEach(() => {
    isNativePlatformMock.mockReset();
    getPendingMock.mockReset().mockResolvedValue({ notifications: [] });
    cancelMock.mockClear();
    scheduleMock.mockClear();
    isOffline = signal(false);
  });

  function createService(listImpl: () => ReturnType<RemindersApiService['list']>) {
    const remindersApi = { list: vi.fn(listImpl) } as unknown as RemindersApiService;
    const heartbeat = { isOffline } as unknown as HeartbeatService;
    const injector = Injector.create({
      providers: [
        PlatformService,
        { provide: HeartbeatService, useValue: heartbeat },
        { provide: RemindersApiService, useValue: remindersApi },
      ],
    });
    const service = runInInjectionContext(injector, () => new ReminderSyncService());
    return { service, remindersApi };
  }

  it('weben (nem natív) no-op: nem hívja a reminders API-t', async () => {
    isNativePlatformMock.mockReturnValue(false);
    const { service, remindersApi } = createService(() => of(groupDto()));

    await service.syncIfOnline();

    expect(remindersApi.list).not.toHaveBeenCalled();
  });

  it('LAN-hiányban (isOffline=true) no-op, nincs hiba', async () => {
    isNativePlatformMock.mockReturnValue(true);
    isOffline.set(true);
    const { service, remindersApi } = createService(() => of(groupDto()));

    await expect(service.syncIfOnline()).resolves.toBeUndefined();

    expect(remindersApi.list).not.toHaveBeenCalled();
    expect(scheduleMock).not.toHaveBeenCalled();
  });

  it('a reminders API hibája esetén no-op, nincs crash', async () => {
    isNativePlatformMock.mockReturnValue(true);
    const { service } = createService(() => throwError(() => new Error('LAN elveszett a kérés közben')));

    await expect(service.syncIfOnline()).resolves.toBeUndefined();
    expect(scheduleMock).not.toHaveBeenCalled();
  });

  it('online natívon: a "now" + "week" "Scheduled" emlékeztetőit ütemezi, az "allowWhileIdle" exact-alarm igénnyel', async () => {
    isNativePlatformMock.mockReturnValue(true);
    const taskReminder = reminder({ id: 'r-task', taskId: 't-1', triggerUtc: '2026-12-31T12:00:00Z' });
    const deadlineReminder = reminder({ id: 'r-deadline', deadlineId: 'd-1', triggerUtc: '2027-01-03T09:00:00Z' });
    const { service } = createService(() => of(groupDto({ now: [taskReminder], week: [deadlineReminder] })));

    await service.syncIfOnline();

    expect(scheduleMock).toHaveBeenCalledTimes(1);
    const scheduled = scheduleMock.mock.calls[0][0].notifications;
    expect(scheduled).toHaveLength(2);

    const taskNotif = scheduled.find((n: { extra: { actionUrl: string } }) => n.extra.actionUrl === '/tasks/t-1');
    expect(taskNotif).toBeDefined();
    expect(taskNotif.schedule.allowWhileIdle).toBe(true);
    expect(taskNotif.schedule.at).toEqual(new Date('2026-12-31T12:00:00Z'));
    expect(taskNotif.id).toBe(toLocalNotificationId('r-task', 'reminder'));

    const deadlineNotif = scheduled.find((n: { extra: { actionUrl: string } }) => n.extra.actionUrl === '/deadlines/d-1');
    expect(deadlineNotif).toBeDefined();
  });

  it('nem "Scheduled" státuszú emlékeztetőt (pl. Acknowledged) nem ütemez', async () => {
    isNativePlatformMock.mockReturnValue(true);
    const acked = reminder({ id: 'r-acked', taskId: 't-2', status: 'Acknowledged' });
    const { service } = createService(() => of(groupDto({ now: [acked] })));

    await service.syncIfOnline();

    expect(scheduleMock).not.toHaveBeenCalledWith(
      expect.objectContaining({ notifications: expect.arrayContaining([expect.anything()]) }),
    );
    // Üres kívánt-lista esetén a service nem is hívja a schedule-t.
    expect(scheduleMock).not.toHaveBeenCalled();
  });

  it('dedup: a pending reminder-névterű értesítések közül, amik már nincsenek a kívánt listában, törlődnek', async () => {
    isNativePlatformMock.mockReturnValue(true);
    const stillScheduled = reminder({ id: 'r-keep', taskId: 't-keep' });
    const obsoleteId = toLocalNotificationId('r-removed', 'reminder');
    getPendingMock.mockResolvedValue({ notifications: [{ id: obsoleteId, title: 'x', body: 'x' }] });
    const { service } = createService(() => of(groupDto({ now: [stillScheduled] })));

    await service.syncIfOnline();

    expect(cancelMock).toHaveBeenCalledWith({ notifications: [{ id: obsoleteId }] });
  });

  it('dedup: egy MÁSIK névtérből (unread-feed) származó pending id-t nem törli, még ha nincs is a reminder kívánt-listában', async () => {
    isNativePlatformMock.mockReturnValue(true);
    const unrelatedId = toLocalNotificationId('some-feed-item', 'unread-feed');
    getPendingMock.mockResolvedValue({ notifications: [{ id: unrelatedId, title: 'x', body: 'x' }] });
    const { service } = createService(() => of(groupDto()));

    await service.syncIfOnline();

    expect(cancelMock).not.toHaveBeenCalled();
  });
});
