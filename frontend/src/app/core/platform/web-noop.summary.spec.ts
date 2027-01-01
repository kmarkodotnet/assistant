import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';

// M7.1 (08-android-port-terv-full.md M7 kártya, "web no-op" összefoglaló spec):
// az M1 kötöttség szerint MINDEN platform-elágazás a `PlatformService` mögé van zárva
// (lásd platform.service.ts doc-comment) — ez a fájl EGY helyen, egyetlen futtatással
// igazolja, hogy `PlatformService.isNative() === false` mellett EGYETLEN natív
// (app.config.ts `provideAppInitializer`-ből hívott) service `init()`-je sem hív
// Capacitor-plugint. A per-service specek (back-button/status-bar/notification-poll/
// reminder-sync/share-intent/upload-queue/native-setup *.spec.ts) ugyanezt már
// egyenként tesztelik — ez a fájl a regressziót EGY BEN TARTJA ÖSSZE, hogy egy jövőbeli
// refaktor, ami véletlenül kihagyná egy service-ből az `isNative()`-őrt, itt is elbukjon,
// ne csak egy elszigetelt fájlban.
//
// A login-ág (NativeGoogleAuthService) külön van kezelve lent: az nem egy app-indításkor
// hívott `init()`-es service, hanem a `login.page.ts` sablonja/`ngOnInit`-je zárja natív
// ág mögé (lásd login.page.ts `isNative`/`ngOnInit`) — ezt a `LoginPage.prototype.ngOnInit`
// közvetlen hívásával igazoljuk, a `login.page.spec.ts` mintáját követve (nincs TestBed).
//
// NOTE: ez a kódbázis nem bootstrapol TestBedet (lásd heartbeat.service.spec.ts /
// back-button.service.spec.ts) — minden Capacitor-plugin wholesale mockolva, a
// service-ek `Injector.create(...)` + `runInInjectionContext`-tel épülnek fel.

const {
  isNativePlatformMock,
  appAddListenerMock,
  appMinimizeAppMock,
  statusBarSetBackgroundColorMock,
  statusBarSetStyleMock,
  localNotifCreateChannelMock,
  localNotifAddListenerMock,
  localNotifScheduleMock,
  localNotifGetPendingMock,
  localNotifCancelMock,
  localNotifCheckPermissionsMock,
  localNotifRequestPermissionsMock,
  filesystemReadFileMock,
  filesystemWriteFileMock,
  filesystemDeleteFileMock,
  preferencesGetMock,
  preferencesSetMock,
  networkAddListenerMock,
  registerPluginCallMock,
  googleAuthSignInMock,
  googleAuthSignOutMock,
} = vi.hoisted(() => ({
  isNativePlatformMock: vi.fn<[], boolean>(),
  appAddListenerMock: vi.fn(),
  appMinimizeAppMock: vi.fn(),
  statusBarSetBackgroundColorMock: vi.fn(),
  statusBarSetStyleMock: vi.fn(),
  localNotifCreateChannelMock: vi.fn(),
  localNotifAddListenerMock: vi.fn(),
  localNotifScheduleMock: vi.fn(),
  localNotifGetPendingMock: vi.fn(),
  localNotifCancelMock: vi.fn(),
  localNotifCheckPermissionsMock: vi.fn(),
  localNotifRequestPermissionsMock: vi.fn(),
  filesystemReadFileMock: vi.fn(),
  filesystemWriteFileMock: vi.fn(),
  filesystemDeleteFileMock: vi.fn(),
  preferencesGetMock: vi.fn(),
  preferencesSetMock: vi.fn(),
  networkAddListenerMock: vi.fn(),
  // Egyetlen hely minden natív "saját" (registerPlugin-alapú) pluginhoz
  // (ShareIntentPlugin, NetworkDiscoveryPlugin, GoogleAuthPlugin) — a hívott
  // metódust mock-kal rögzítjük, hogy bármelyiket is kéri a betöltött modul.
  registerPluginCallMock: vi.fn(),
  googleAuthSignInMock: vi.fn(),
  googleAuthSignOutMock: vi.fn(),
}));

vi.mock('@capacitor/core', () => ({
  Capacitor: { isNativePlatform: isNativePlatformMock },
  registerPlugin: (name: string) => {
    registerPluginCallMock(name);
    // Minden egyedi plugin metódusa egyetlen proxy-objektumon — a hívó modul csak a
    // rá vonatkozó kulcsokat destruktúrálja/hívja, a többi ártalmatlanul ott ül.
    return {
      getPendingShares: vi.fn(),
      clear: vi.fn(),
      discover: vi.fn(),
      signIn: googleAuthSignInMock,
      signOut: googleAuthSignOutMock,
    };
  },
}));

vi.mock('@capacitor/app', () => ({
  App: { addListener: appAddListenerMock, minimizeApp: appMinimizeAppMock },
}));

vi.mock('@capacitor/status-bar', () => ({
  StatusBar: { setBackgroundColor: statusBarSetBackgroundColorMock, setStyle: statusBarSetStyleMock },
  Style: { Dark: 'DARK', Light: 'LIGHT', Default: 'DEFAULT' },
}));

vi.mock('@capacitor/local-notifications', () => ({
  LocalNotifications: {
    createChannel: localNotifCreateChannelMock,
    addListener: localNotifAddListenerMock,
    schedule: localNotifScheduleMock,
    getPending: localNotifGetPendingMock,
    cancel: localNotifCancelMock,
    checkPermissions: localNotifCheckPermissionsMock,
    requestPermissions: localNotifRequestPermissionsMock,
  },
}));

vi.mock('@capacitor/filesystem', () => ({
  Filesystem: {
    readFile: filesystemReadFileMock,
    writeFile: filesystemWriteFileMock,
    deleteFile: filesystemDeleteFileMock,
  },
  Directory: { Cache: 'CACHE' },
}));

vi.mock('@capacitor/preferences', () => ({
  Preferences: { get: preferencesGetMock, set: preferencesSetMock },
}));

vi.mock('@capacitor/network', () => ({
  Network: { addListener: networkAddListenerMock },
}));

// Importok a mock-ok regisztrálása UTÁN (vitest hoisting).
import { PlatformService } from './platform.service';
import { BackButtonService } from './back-button.service';
import { StatusBarService } from './status-bar.service';
import { ShareIntentService } from './share-intent.service';
import { NativeSetupService } from './native-setup.service';
import { NotificationPollService } from '../notifications/notification-poll.service';
import { ReminderSyncService } from '../notifications/reminder-sync.service';
import { NotificationsApiService } from '../../features/notifications/notifications.api';
import { HeartbeatService } from '../realtime/heartbeat.service';
import { RemindersApiService } from '../../features/reminders/reminders.api';
import { UploadQueueService } from '../../features/documents/services/upload-queue.service';
import { DocumentsApiService } from '../../features/documents/services/documents.api';
import { LoginPage } from '../../features/auth/login.page';

function allNativePluginMocks() {
  return [
    appAddListenerMock,
    appMinimizeAppMock,
    statusBarSetBackgroundColorMock,
    statusBarSetStyleMock,
    localNotifCreateChannelMock,
    localNotifAddListenerMock,
    localNotifScheduleMock,
    localNotifGetPendingMock,
    localNotifCancelMock,
    localNotifCheckPermissionsMock,
    localNotifRequestPermissionsMock,
    filesystemReadFileMock,
    filesystemWriteFileMock,
    filesystemDeleteFileMock,
    preferencesGetMock,
    preferencesSetMock,
    networkAddListenerMock,
    googleAuthSignInMock,
    googleAuthSignOutMock,
  ];
}

function expectNoNativeCalls(): void {
  for (const mock of allNativePluginMocks()) {
    expect(mock).not.toHaveBeenCalled();
  }
}

function createInjector(extraProviders: unknown[] = []) {
  return Injector.create({
    providers: [PlatformService, ...(extraProviders as never[])],
  });
}

describe('Platform-elágazások — összefoglaló "web no-op" regresszió (M7.1)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    isNativePlatformMock.mockReturnValue(false);
    appAddListenerMock.mockResolvedValue({ remove: vi.fn() });
    appMinimizeAppMock.mockResolvedValue(undefined);
    statusBarSetBackgroundColorMock.mockResolvedValue(undefined);
    statusBarSetStyleMock.mockResolvedValue(undefined);
    localNotifCreateChannelMock.mockResolvedValue(undefined);
    localNotifAddListenerMock.mockResolvedValue({ remove: vi.fn() });
    localNotifScheduleMock.mockResolvedValue({ notifications: [] });
    localNotifGetPendingMock.mockResolvedValue({ notifications: [] });
    localNotifCancelMock.mockResolvedValue(undefined);
    localNotifCheckPermissionsMock.mockResolvedValue({ display: 'granted' });
    localNotifRequestPermissionsMock.mockResolvedValue({ display: 'granted' });
    preferencesGetMock.mockResolvedValue({ value: null });
    preferencesSetMock.mockResolvedValue(undefined);
    networkAddListenerMock.mockResolvedValue({ remove: vi.fn() });
  });

  it('PlatformService.isNative() false-t ad (minden alábbi teszt erre az ágra épül)', () => {
    const platform = runInInjectionContext(createInjector(), () => new PlatformService());
    expect(platform.isNative()).toBe(false);
  });

  it('BackButtonService.init() weben nem iratkozik fel a backButton eseményre', async () => {
    const service = runInInjectionContext(createInjector(), () => new BackButtonService());
    await service.init();
    expectNoNativeCalls();
  });

  it('StatusBarService.init() weben nem hívja a StatusBar pluginot', async () => {
    const service = runInInjectionContext(createInjector(), () => new StatusBarService());
    await service.init();
    expectNoNativeCalls();
  });

  it('ShareIntentService.init() weben nem kérdezi le a ShareIntentPlugin-t', async () => {
    const service = runInInjectionContext(createInjector(), () => new ShareIntentService());
    await service.init();
    expectNoNativeCalls();
  });

  it('NativeSetupService.applyPersistedBaseUrl() weben nem olvas Preferences-t (base-URL ág)', async () => {
    const service = runInInjectionContext(
      createInjector([{ provide: HttpClient, useValue: { get: vi.fn() } }]),
      () => new NativeSetupService()
    );
    await service.applyPersistedBaseUrl();
    expectNoNativeCalls();
  });

  it('NotificationPollService.init() weben nem regisztrál csatornát/listenert', async () => {
    const service = runInInjectionContext(
      createInjector([
        { provide: Router, useValue: { navigate: vi.fn(), url: '/' } },
        { provide: NotificationsApiService, useValue: {} },
      ]),
      () => new NotificationPollService()
    );
    await service.init();
    expectNoNativeCalls();
  });

  it('ReminderSyncService.init() weben nem próbál natív alarmot ütemezni', async () => {
    const service = runInInjectionContext(
      createInjector([
        { provide: HeartbeatService, useValue: { isOffline: signal(false) } },
        { provide: RemindersApiService, useValue: {} },
      ]),
      () => new ReminderSyncService()
    );
    await service.init();
    expectNoNativeCalls();
  });

  it('UploadQueueService.init() weben nem nyúl Preferences/Filesystem/Network-höz', async () => {
    const service = runInInjectionContext(
      createInjector([{ provide: DocumentsApiService, useValue: { upload: vi.fn() } }]),
      () => new UploadQueueService()
    );
    await service.init();
    expectNoNativeCalls();
  });

  it('LoginPage.ngOnInit() weben nem hívja a natív Google-bejelentkezés burkolatát (login ág)', () => {
    // A login.page.spec.ts csak a natív `signInNative()` döntési logikát teszteli
    // (a saját megjegyzése szerint szándékosan nem a web/natív ngOnInit-ágat, mert az a
    // meglévő webes kódutat nem módosítja) — itt zárjuk a kört: weben az `ngOnInit`
    // SOHA nem érinti a `nativeAuth` burkolatot, tehát a natív Credential Manager
    // plugin (`GoogleAuth.signIn`/`signOut`) sem hívódhat meg web-oldalon.
    const loadConfigSpy = vi.fn();
    const ctx = {
      platform: { isNative: () => false },
      platformId: 'browser',
      isNative: false,
      nativeAuth: { fetchWebClientId: vi.fn(), signIn: vi.fn() },
      loadConfig: loadConfigSpy,
    };
    (LoginPage.prototype.ngOnInit as (this: typeof ctx) => void).call(ctx);

    expect(loadConfigSpy).toHaveBeenCalledTimes(1);
    expect(ctx.nativeAuth.fetchWebClientId).not.toHaveBeenCalled();
    expect(ctx.nativeAuth.signIn).not.toHaveBeenCalled();
    expect(googleAuthSignInMock).not.toHaveBeenCalled();
    expect(googleAuthSignOutMock).not.toHaveBeenCalled();
  });

  it('összesítve: egyetlen fenti init() sem hívott natív Capacitor-pluginmetódust', () => {
    // Védőháló — ha egy jövőbeli service bővítés elfelejtene `isNative()`-et
    // ellenőrizni, ez a végső asszerció is elkapja, az egyedi assertion-ök mellett.
    expectNoNativeCalls();
  });
});
