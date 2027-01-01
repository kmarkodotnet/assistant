# Android-kliens (Capacitor) — build, telepítés, emberi kapuk

> Kapcsolódó: [ADR-0016](../decisions/ADR-0016-android-capacitor-port.md) (DRAFT,
> ⛔ K1) · teljes terv:
> [08-android-port-terv-full.md](../fable_review_sonnet_implement/08-android-port-terv-full.md) ·
> [08-M0-emberi-elokeszuletek.md](../fable_review_sonnet_implement/08-M0-emberi-elokeszuletek.md)

Ez a dokumentum az **M1** (projekt-alap + build-pipeline) és az **M3**
(hálózat: felderítés, TLS, offline) mérföldkövek állapotát írja le: mit lehet
ma, SDK/eszköz nélkül, Node-ból elkészíteni, és mi igényel embert (fizikai
eszköz, Google Cloud Console, keystore).

## 1. Mi készült el eddig (M1, kódszinten kész)

- `frontend/android/` — Capacitor 7.6.11 Android-projekt, `appId: hu.familyos.app`,
  `appName: "Family OS"`, `minSdk 29 / target+compileSdk 35`.
- `frontend/src/app/core/platform/platform.service.ts` — az egyetlen hely a
  web/natív platform-elágazásra (`isNative()`, `getApiBaseUrl()`,
  `setNativeBaseUrl()`).
- `frontend/src/app/core/api/base-url.interceptor.ts` — a HTTP-interceptor-lánc
  VÉGÉN abszolutizálja a relatív `/api/...`/`/hubs/...` URL-eket natívon; weben
  no-op (a `getApiBaseUrl()` üres stringet ad).
- `Makefile`: `make android-sync` (Angular build → `cap sync android`) és
  `make android-apk` (ugyanaz + `gradlew assembleDebug`).
- `.github/workflows/android.yml`: CI-ból letölthető **debug**-APK minden
  `feature/android-**` push-ra, PR-re és manuális indításra.
- App-ikon/splash: márka-színű (kék) adaptív ikon dokumentum-piktogrammal és
  egyszínű splash-háttér a Capacitor alapértelmezett demó-logója helyett
  (`frontend/android/app/src/main/res/mipmap-*`, `drawable-*/splash.png`).
  Ha a design frissülne, az `@capacitor/assets` csomaggal generálható újra egy
  SVG forrásból (`npx @capacitor-assets/cli generate --android`) — jelenleg
  kézzel előállított PNG-k vannak, eszköz nélküli generáláshoz ez az ajánlott út.
- `frontend/android/app/src/main/res/xml/network_security_config.xml` +
  `AndroidManifest.xml` hivatkozás — kizárólag `src="user"`/`src="system"`
  trust-anchor, `<base-config>`-ban (tehát MINDEN kapcsolatra, IP-címre
  menő LAN-kapcsolatot is beleértve) és a `family-os.local` domain-configban
  is (nincs beégetett CA, cleartext sehol nincs engedélyezve).
- `scripts/init-tls-ca.sh` SAN-bővítés: a generált cert SAN-ja mindig
  tartalmazza a `family-os.local` ÉS `family-os.lan` neveket, `localhost`-ot,
  `127.0.0.1`-et, és opcionálisan (`LAN_IP` env) a szerver LAN-IP-jét.

**Mi NEM készült el / nem M1-scope:** kamera-feltöltés (M4) — külön
mérföldkő-kártya, külön worktree-ben. (A hálózat-felderítés/"Szerver címe"
beállító oldal az M3 kártyán, a natív Google-bejelentkezés az M2 kártyán, az
értesítések az M5 kártyán elkészültek, lásd lent.)

## 1/b. M3 — Hálózat: felderítés, TLS, offline (kész)

- **"Szerver címe" beállító képernyő** (`/setup/server`,
  `frontend/src/app/features/onboarding/pages/first-run-wizard.page.ts`) —
  natívon, ha nincs mentett szerver-URL, az app ide irányít
  (`native-setup.guard.ts`), MIELŐTT bármilyen API-hívás (pl. `GET
  /auth/config`) kimenne. Weben a route a `nativeOnlyGuard`-dal zárva van (a
  gyökérre irányít) — a képernyő weben nem létezik/nem érhető el.
  - URL-mező, előtöltve `https://family-os.local`.
  - **"Keresés a hálózaton"** (opcionális): natív `NetworkDiscovery` plugin
    (`NetworkDiscoveryPlugin.kt`, Android `NsdManager`-alapú, SAJÁT
    implementáció — NEM a `@capacitor-community/zeroconf` csomag; indoklás:
    teljes natív kontroll, nincs extra npm-függőség, Android 10+-on
    (`minSdk 29`) biztosan működik) — siker esetén beírja a talált IP-t a
    mezőbe. Timeout/nincs találat esetén tájékoztató üzenet, a kézi IP marad
    a kötelező minimum.
  - **"Kapcsolat ellenőrzése"**: `GET <url>/healthz/ready` (anonim, a backend
    NEM módosult) — zöld pipa vagy PONTOS hibaok (`tls-error` / `unreachable`
    / `not-family-os` / `not-ready`), lásd `native-setup.service.ts`
    `checkHealth()`. **Korlát:** a `tls-error` ág heurisztikus (böngésző/
    WebView biztonsági okból nem ad vissza részletes hibaszöveget TLS-
    hibánál) — a gyakorlatban hiányzó CA esetén gyakran `unreachable`-ként
    jelenik meg; az eszközös próba-útmutató ezért mindkét ágnál említi a
    CA-telepítést mint lehetséges okot.
  - **"Mentés"**: élesíti a `PlatformService.setNativeBaseUrl()`-t és
    `@capacitor/preferences`-be perzisztálja (NEM `localStorage` — natívon a
    SharedPreferences-re épül, túléli pl. a WebView-cache törlését). App-
    indításkor a mentett URL-t egy `APP_INITIALIZER` (`app.config.ts`,
    AWAIT-elve) tölti vissza, MIELŐTT a router/az első API-hívás elindulna.
  - A Beállítások menüből (`Beállítások → Szerver`, csak natívon látszik)
    bármikor újra megnyitható.
  - Másodlagos, opcionális kényelmi út: QR-kód beolvasása (a webes
    "Beállítások → Mobil" oldal generálja) — a dekódolt szöveg csak kitölti a
    mezőt, utána ugyanúgy ellenőrizni/menteni kell.
- **Offline-jelzés**: a meglévő `HeartbeatService`/`OfflineOverlayComponent`
  újrahasznosítva (nem duplikálva) — a `@capacitor/network`
  `networkStatusChange` eseménye AZONNAL jelez (nem vár a 3 sikertelen
  60s-es pingre). **Javítás ebben a kártyában:** a `HeartbeatService.start()`
  korábban sosehol nem lett meghívva (a polling/listener élettelen volt) —
  most a `ShellComponent.ngOnInit()` indítja, így az offline-overlay
  ténylegesen működik (webes és natív hatás is van, ADR-0003 szerinti
  szöveggel).
- **Hardveres Vissza gomb** (`back-button.service.ts`, `@capacitor/app`):
  ha van router-history, visszalép (`window.history.back()`); a gyökéren
  `App.minimizeApp()` — kilépés-megerősítés NÉLKÜL háttérbe. Kizárólag
  natívon aktiválódik. (A terv eredetileg M6.1-re ütemezte, ide hozva.)
- `docker/avahi/family-os.service` — minimális avahi/mDNS `_familyos._tcp`
  compose-service a `family-os.local` névre (review-köteles, lásd a fájl
  fejlécét).

## 1/c. M2 — Autentikáció: natív Google-bejelentkezés (kódszinten kész)

**Backend-hatás: NULLA** (A4 kötöttség, lásd 08-android-port-terv-full.md §1) —
a `src/FamilyOs.Api/Endpoints/AuthModule.cs`, a `GoogleTokenValidator` és a
`LoginGoogleCommandHandler` egyetlen sora sem változott.

### Web client ID ↔ Android-kliens — mit miért

A Google Console-ban **két különböző "kliens" létezik**, és csak az egyiknek
van köze a kódhoz:

| | Web client ID (`Auth:GoogleClientId`) | Android OAuth-kliens (K2) |
|---|---|---|
| Mire való | Ez validálja a backend `GoogleTokenValidator`-a az `aud` (audience) claim ellen — ez az EGYETLEN elfogadott audience. | Kizárólag a Google felé igazolja, hogy a natív kérés a valódi `hu.familyos.app` csomagból, a megfelelő aláírókulccsal érkezik (csomagnév + SHA-1 párosítás). |
| Hol jelenik meg a kódban | A natív `GoogleAuthPlugin.signIn({ serverClientId })` hívás paramétereként — de **futásidőben**, a `GET /api/v1/auth/config` válaszából (`NativeGoogleAuthService.fetchWebClientId()`), SOHA nem beégetve. | **Sehol.** Az Android-kliens ID-ját nem kell (és nem is szabad) beírni semmilyen forrásfájlba — a Credential Manager a Google Play Services-en keresztül automatikusan a telepített APK aláírókulcsa alapján azonosítja magát. |
| Miért nem kell az Android client ID a kódba | A `GetGoogleIdOption.setServerClientId(...)` paramétere a kapott ID-token **audience**-ét (`aud`) határozza meg — ennek a web client ID-vel kell egyeznie, mert a backend ezt validálja. Ha ide az Android client ID kerülne, a token `aud`-ja az Android-kliens lenne, és a backend `InvalidJwtException`-nel (401) utasítaná el. |
| Regisztráció | Nincs új teendő — ez már létezik a webes loginhoz. | `docs/android/K2-google-console.md` (⛔ K2 emberi kapu) — **a regisztráció a felhasználónál folyamatban van**, csomagnév `hu.familyos.app`. |

### Hibatípusok ↔ okok

| Hiba (JS/felhasználói üzenet) | Forrás | Ok | Teendő |
|---|---|---|---|
| Csendes (nincs üzenet) | Natív, `GoogleAuthPlugin` → `cancelled` | A felhasználó bezárta a fiókválasztót. | Nincs — szándékos, nem hiba. |
| "Nincs Google-fiók beállítva ezen az eszközön…" | Natív → `no_credentials` | Az eszközön nincs Google-fiók, vagy a felhasználó elutasította a kérést. | A felhasználó adjon hozzá Google-fiókot az Android beállításokban. |
| "Ez az eszköz nem támogatja a Google-bejelentkezést…" | Natív → `unsupported` | Nincs (vagy elavult) Google Play szolgáltatás az eszközön — Credential Manager csak Play Services image-en/eszközön működik. | Emulátoron: Google Play Services system image kell (nem AOSP). Fizikai eszközön: Play Services frissítése. |
| "A megadott e-mail cím nincs az engedélyezési listán." | Backend, 403 (`ForbiddenException`) | A Google-fiók e-mailje nincs az `ALLOWED_EMAILS` listában. | A `.env` `ALLOWED_EMAILS`-hez add hozzá az e-mailt (ugyanez a webes loginnál is kell). |
| "A szerver nem fogadta el a bejelentkezést. Ellenőrizd a Google Console web kliens-ID-t." | Backend, 401 (`GoogleTokenValidator` → `InvalidJwtException`) | A `serverClientId` NEM a web client ID — konfigurációs hiba a Google Console-ban vagy a futásidejű `/auth/config`-ban, **NEM backend-hiba és NEM a plugin hibája** (A4). | Ellenőrizd a `GET /api/v1/auth/config` válaszát és hogy ugyanaz a projekt van-e a Console-ban, mint ahol az Android-kliens regisztrálva lett. |
| "Bejelentkezés sikertelen. Kérjük, próbálj újra." | Bármi más (natív `unknown` / váratlan backend-hiba) | Nem kategorizált hiba. | Lásd a natív logcatot / szerver logot a pontos okért. |

### Mit szállít ez a kártya kódszinten

- `frontend/android/app/src/main/java/hu/familyos/app/GoogleAuthPlugin.kt` —
  Credential Manager (`GetGoogleIdOption`) Kotlin-plugin, a
  `NetworkDiscoveryPlugin.kt` mintájára, `MainActivity`-ben regisztrálva.
- `frontend/src/app/core/platform/google-auth.plugin.ts` — TS bridge
  (`registerPlugin('GoogleAuth')`).
- `frontend/src/app/core/auth/native-google-auth.service.ts` — a
  `/auth/config`-hívás + plugin-hívás + hibaklasszifikáció.
- `frontend/src/app/features/auth/login.page.ts` — platform-elágazás
  KIZÁRÓLAG a `PlatformService` mögött: natívon saját gomb
  (`data-testid="login-google-native-btn"`) → `signInNative()`; weben a GIS-
  gomb VÁLTOZATLAN. Mindkét ág ugyanazt az `AuthService.loginWithGoogleToken()`-t
  hívja a kapott idTokennel.
- `frontend/src/app/core/auth/auth.service.ts` `logout()` — natívon a
  szerver-oldali `/auth/logout` UTÁN törli a Credential Manager állapotát
  (`NativeGoogleAuthService.signOut()`) és üríti a `CapacitorHttp` natív
  cookie-jarját (`CapacitorCookies.clearAllCookies()`) — mindkettő
  best-effort, a session tényleges megszüntetését nem blokkolhatja.
- `frontend/capacitor.config.ts` — `plugins.CapacitorHttp.enabled = true`:
  natívon az Angular `HttpClient` hívásait a natív Android HTTP-réteg
  szolgálja ki, saját, WebView-tól független cookie-jarral (ADR-0016 "A
  opció"). A `withCredentialsInterceptor` + `baseUrlInterceptor` lánc ezzel
  együtt is helyesen működik, mert a prefix-ellenőrzések a relatív URL-en
  futnak, a `baseUrlInterceptor` csak a lánc VÉGÉN abszolutizál (X5-döntés,
  M1.3) — a natív HTTP-réteg ezt az abszolút URL-t kapja, a cookie-kezelést
  viszont a saját jarja végzi, függetlenül a `withCredentials` jelzőtől.
- **401-kezelés natívon:** a `http-error.interceptor.ts` a session-401-et
  MINDIG `/login`-ra irányítja (SOHA nem `/setup/server`-re) — ez platform-
  független logika, nincs natív-specifikus elágazás benne, tehát a
  `RevokedSessionChecker` (backend) által kiváltott 401 natívon is helyesen a
  bejelentkező oldalra visz, nem a hálózat-beállító varázslóba. (A
  `nativeSetupGuard` a `/login` route-on csak azt nézi, van-e elmentett
  base-URL — ezt a 401 nem törli, tehát nem lép közbe.)

**Kockázat (dokumentálandó, nem javítandó ebben a kártyában):** a
`CapacitorHttp` natív HTTP-réteg és a `qa-stream` SignalR-kapcsolat
(LongPolling/SSE-transport, lásd 08-android-port-terv-full.md §5) együtt
NEM lett fizikai eszközön igazolva — a SignalR-JS kliens saját XHR/fetch-
hívásokat indít a LongPolling pollingjához, és nem világos eszköz nélkül,
hogy ezeket is lefedi-e a `CapacitorHttp`-patch (ha nem, a `qa-stream`
cookie nélkül hívna, és a meglévő REST-fallback aktiválódna — ami az
ADR-0016 szerint elfogadott best-effort végállapot, tehát NEM blokkoló, de
az M0.4 spike-nak erre is ki kell térnie).

## 1/d. M5 — Értesítések (kódszinten kész)

**Miért nincs hub-fogyasztó:** a backenden a `NotificationsHub` nincs a
fronton bekötve (A2, lásd az 5. szakaszt a port-tervben) — ezt az M5 kártya
szándékosan NEM oldja meg (WebSocket/SignalR natív transport-kérdés külön
spike, M0.4), hanem egy explicit, backend-változás-mentes **előtér-poll-
loopot** épít a meglévő `GET /api/v1/notifications` (`getUnreadCount`) fölé.

- **M5.1 — előtér-poll + rendszer-értesítés**
  (`frontend/src/app/core/notifications/notification-poll.service.ts`):
  natívon (`PlatformService` mögé zárva) **60 másodpercenként** lekérdezi az
  olvasatlan számot. **Intervallum-döntés (zárt, ne módosítsd eseti kérés
  nélkül):** 60s előtérben — akku/frissesség kompromisszum; az
  `@capacitor/app` `appStateChange` eseménye háttérben leállítja, előtérbe
  kerüléskor AZONNAL pollol és újraindítja a loopot. Ha az olvasatlan szám
  nőtt, a legújabb feed-elem(ek) címét/törzsét rendszer-értesítésként mutatja
  (`@capacitor/local-notifications@7.0.7`, csatorna: **"Family OS"**, magyar
  leírással). Android 13+ (API 33) óta a megjelenítéshez futásidejű
  `POST_NOTIFICATIONS` engedély kell — a service csak akkor kér (`prompt`
  státusz esetén), és egy elutasítás után NEM kérdez újra minden pollnál (a
  `checkPermissions()` onnantól `denied`-ot ad, amit a service tiszteletben
  tart). A navbar unread-badge-e (`layout/navbar.component.ts`) natívon a
  poll eredményét tükrözi egy `effect()`-en keresztül; weben változatlanul az
  induláskori egyszeri lekérdezés marad az egyetlen forrás (nulla
  web-regresszió).
- **M5.2 — emlékeztető-tükrözés**
  (`frontend/src/app/core/notifications/reminder-sync.service.ts`):
  app-nyitáskor és előtérbe kerüléskor, **CSAK ha a `HeartbeatService`
  szerint online/LAN-on vagyunk** (ADR-0003: a `GET /api/v1/reminders` csak
  LAN-on érhető el), lekéri a saját felhasználó következő 7 napos
  emlékeztetőit (`now` + `week` csoport, `status === 'Scheduled'`), és
  `LocalNotifications.schedule`-lal natív `AlarmManager`-alarmot állít be
  mindegyikre a `triggerUtc` időpontjára. **Dedup:** a notification-id a
  reminder GUID-jából generált stabil hash (`local-notification-id.util.ts`
  — külön névtér az M5.1 feed-id-któl, hogy a kettő dedup-ja sose
  keresztezze egymást); minden szinkronnál a már ütemezett, de a friss
  listában már nem szereplő (lezárt/törölt/skip-elt) emlékeztetőket törli
  (`LocalNotifications.cancel`), a többit újra-ütemezi. LAN-hiányban csendes
  no-op, nincs hibaüzenet/crash. **Exact-alarm:** `allowWhileIdle: true`-val
  ütemezünk; a pontos (nem csak "kb. akkor") kézbesítéshez Android 12+-on a
  `SCHEDULE_EXACT_ALARM` különleges engedély kell — ezt NEM kényszerítjük,
  a **Beállítások → Személyes beállítások** oldalon (`preferences.page.ts`)
  jelenik meg az állapot + egy gomb, ami a rendszer saját
  "Pontos riasztások" képernyőjét nyitja meg
  (`LocalNotifications.changeExactNotificationSetting()`). Enélkül a plugin
  automatikusan egy inexact (pár perces csúszást megengedő) ütemezésre esik
  vissza — ez dokumentált, elfogadott natív fallback, nem hiba.
  **Tudatos korlát (backlog, NEM ebben a kártyában):** 6 óránkénti
  háttér-WorkManager-szinkron nem készült — a `@capacitor/local-
  notifications`-nek nincs WorkManager-API-ja, ehhez saját natív Kotlin-kód
  (BroadcastReceiver/Worker) kellene, Capacitor-pluginon kívül. Emiatt a
  "zárt app mellett is szól" ígéret csak a LEGUTÓBB (app-nyitáskor/előtérbe
  kerüléskor) LAN-on szinkronizált emlékeztetőkre igaz.
- **M5.3 — deep link** (`NotificationPollService.handleActionPerformed`,
  egyetlen `localNotificationActionPerformed` listener mindkét forrásra):
  koppintásra `router.navigateByUrl(actionUrl)`. A backend ténylegesen
  kibocsátott `ActionUrl`-mintáit (`grep ActionUrl src/`) ellenőrizve
  (`frontend/src/app/core/notifications/action-url-routes.spec.ts`):
  - `/documents`, `/documents/{id}`, `/dashboard`, `/search?q=...&mode=Command`
    — **valós route-ok**.
  - **`/tasks/{id}` és `/deadlines/{id}` (DueReminderDispatcher.GetActionUrl)
    NEM valós route-ok** — a `tasks.routes.ts`/`deadlines.routes.ts` csak egy
    `""` path-ot definiál, nincs `:id` child; a Router ezért a `**`
    catch-all-ra esik, és a gyökérre (dashboard) irányít a konkrét
    feladat/határidő helyett. Ez a feed-oldal (`NotificationsPage.open()`)
    weben/natívon egyaránt érintett, NEM M5-specifikus hiba — javítása
    (`:id` detail-route + a `TasksPage`/`DeadlinesPage` paraméter-kezelése) a
    tasks/deadlines feature-ök scope-ja, ezért ez a kártya csak
    **dokumentálja**, nem javítja.
- **M5.4 — ntfy/FCM:** szándékosan NEM készült — push-szolgáltató (FCM) vagy
  önhosztolt ntfy bevezetése backend- és infra-változással járna (APNs/FCM-
  kulcs, külön szerver-komponens), ami túlmutat ezen a mérföldkövön és
  ellentmond a LAN-only/offline-first elvnek (ADR-0003). Backlog: **cr260712-05**.

**Natív függőség:** `@capacitor/local-notifications@7.0.7` (pinnelt, a
telepített `@capacitor/core@7.6.11`-gyel kompatibilis `>=7.0.0` peer-dep
mellett).

**Manifest (`frontend/android/app/src/main/AndroidManifest.xml`):**
`POST_NOTIFICATIONS` és `SCHEDULE_EXACT_ALARM` explicit `<uses-permission>`
sor (a `RECEIVE_BOOT_COMPLETED`/`WAKE_LOCK`-ot a plugin saját manifestje
amúgy is hozzá-merge-eli a saját `LocalNotificationRestoreReceiver`-éhez).
## 1/e. M4 — Natív dokumentum-bevitel (kódszinten kész)

**Backend-hatás: NULLA.** A natív feltöltés a MEGLÉVŐ `POST /api/v1/documents`
útra megy, `Idempotency-Key`-jel — a `src/FamilyOs.Api/Endpoints/DocumentsModule.cs`
egyetlen sora sem változott.

### M4.1 — Kamera-feltöltés

- `frontend/src/app/core/platform/camera-capture.service.ts` — `@capacitor/camera`
  (pinnelt `^7.0.5`). A natív "📷 Fotózás" gomb a feltöltő oldalon
  (`document-upload.page.ts`), KIZÁRÓLAG `PlatformService.isNative()` mögött.
- **⚠️ TERMÉK-PARAMÉTER (NE módosítsd csendben):**
  `CAMERA_MAX_LONG_EDGE_PX = 3000`, `CAMERA_JPEG_QUALITY = 85`
  (`camera-capture.service.ts`). Konzervatívabb, mint a v1.0-terv eredeti
  2500px-je, mert az agresszív átméretezés rontja az OCR-pontosságot (F8
  munka tapasztalata). A `Camera.getPhoto({ width: 3000, height: 3000, ... })`
  bounding-box paraméter natívon méretezi át a fotót úgy, hogy az arány
  megmaradjon és a HOSSZABB él kerüljön 3000 px alá/fölé.
  **A/B-próba terve (még NEM futtatva — eszköz kell hozzá):** néhány valós
  (eszközről fotózott) számlát/dokumentumot kell feldolgoztatni a meglévő OCR
  (`Tesseract`) pipeline-on két változatban — (a) a jelenlegi 3000px/q85
  kimenet, (b) az eredeti, tömörítés nélküli fotó —, és összevetni a kinyert
  szöveg pontosságát (pl. kézi referencia-szöveggel diff). Ha a 3000px/q85
  mérhetően rontja az OCR-t, a paramétert itt, ÚJ A/B-eredménnyel dokumentálva
  szabad csak emelni (pl. 3500px-re) — nem csendben.
- **HEIC/bármi → JPEG:** a kamera-forrás gyakorlatban szinte mindig JPEG-et ad
  (`photo.format === 'jpeg'`) — ekkor nincs extra lépés. Ha mégsem (pl.
  eszköz-specifikus eltérés, galéria-eredetű HEIC), egy canvas-alapú
  újrakódolás fut (`image-reencode.util.ts`, `createImageBitmap` + `canvas.
  toBlob('image/jpeg', …)`). **Korlát:** a Chromium-alapú Android WebView
  HEIC-dekódolása NEM garantált — ha az újrakódolás elbukik, az EREDETI blob
  megy tovább (a backend MIME-whitelist-je HEIC-et is enged, A5/A6), tehát ez
  nem hiba, csak a JPEG-konzisztencia marad el ritka esetben.
- Fájlnév: `foto-YYYYMMDD-HHmmss.jpg` (`buildFileName()`).
- A kész `File` a MEGLÉVŐ `DocumentsFacade.uploadFiles()` úton megy tovább —
  nincs külön upload-kód a kamera-ághoz.

### M4.2 — Share-target (megosztás más appokból)

- `frontend/android/app/src/main/java/hu/familyos/app/ShareIntentPlugin.kt` —
  egyedi Kotlin-plugin (a `NetworkDiscoveryPlugin.kt` mintájára), MERT a
  `@capacitor/app` `appUrlOpen` eseménye NEM elég `ACTION_SEND`/
  `SEND_MULTIPLE`-höz (csak deep-link URL-eket ad át). A `MainActivity.
  onCreate`/`onNewIntent` fogja be a bejövő intenteket, a `content://`
  forrásokat az app cache-mappájába másolja (`getPendingShares()`/`clear()`).
- `AndroidManifest.xml` — két új `<intent-filter>` a `MainActivity`-n:
  `android.intent.action.SEND` és `SEND_MULTIPLE`, MIME `application/pdf` és
  `image/*` (lásd lent a pontos sorokat).
- `frontend/src/app/core/platform/share-intent.service.ts` — app-indításkor
  ÉS minden `resume`-nál (`@capacitor/app`) lekérdezi a pending megosztásokat,
  `File`-lá alakítja (`@capacitor/filesystem` `readFile`, pinnelt `^7.1.9`).
  `AppComponent` egy `effect()`-tel az upload-oldalra navigál, ha van
  várakozó megosztás.
- **A felhasználó MEGERŐSÍTI a feltöltést** — a megosztott fájlok egy
  "Megosztott fájlok várnak feltöltésre" panelen jelennek meg
  (`document-upload.page.ts`, `data-testid="share-intent-panel"`) "Feltöltés"/
  "Elvetés" gombbal; NINCS automatikus feltöltés.
- **Korlát (jelentve, nem ez a kártya oldja meg):** a `content://` URI-k
  olvasásához az Android 13+ `READ_MEDIA_IMAGES`/Android 14+
  `READ_MEDIA_VISUAL_USER_SELECTED` jogosultság NEM garantált
  minden forrás-appnál a `Intent.EXTRA_STREAM` URI önmagában (a legtöbb
  "Megosztás" flow `grantUriPermissions`-t ad a célalkalmazásnak a konkrét
  URI-ra, tehát a mi esetünkben jellemzően NEM kell extra permission) — ha az
  eszközös próbán mégis `SecurityException`-t tapasztalsz, az M5/koordinátor
  feladata eldönteni, kell-e a fenti két `<uses-permission>` sort hozzáadni
  (ezeket szándékosan NEM ez a kártya adta hozzá, lásd a feladatkiosztás
  korlátait).

### M4.3 — Fájlválasztó (SAF) a WebView alatt

A meglévő `<input type="file" multiple>` (`dropzone.component.ts`) a
Capacitor `BridgeActivity` alapértelmezett `WebChromeClient`-jén keresztül
működik — ez beépített Capacitor-viselkedés, nem igényelt kódváltoztatást.
**Eszközön ellenőrizendő:** a multiple-select ténylegesen több fájlt ad-e
vissza egy SAF-választásból (ez csak fizikai eszközön/emulátoron
igazolható, lásd `eszkozos-proba.md` "E" próbája).

### M4.4 — Offline feltöltési sor

- `frontend/src/app/features/documents/services/upload-queue.service.ts` —
  sikertelen (hálózati, `AppError.code === 'http_0'`) feltöltés a
  `DocumentsFacade.uploadFiles()`-ből idekerül: a fájl tartalma
  `@capacitor/filesystem` cache-ébe (`Directory.Cache/upload-queue/…`), a
  metaadat (sha256, Idempotency-Key, próbálkozás-számláló)
  `@capacitor/preferences`-be.
- **Döntés (A5 — FONTOS, ne értsd félre):** a hosszú offline-retry
  duplikáció elleni VALÓDI védelme a szerver `Sha256`-dedupja
  (`DuplicateDocumentChecker`, `Document.Sha256` unique index) — az
  `Idempotency-Key` az `IdempotencyMiddleware` `IMemoryCache`-ében él
  (per-process, órák múlva kiürül), tehát CSAK a rövid távú (retry-vihar)
  védelem. Emiatt a **409 Conflict ("már feltöltve") választ ez a service
  SIKERKÉNT kezeli** és kiveszi a sorból — nem hibaként, és NEM azért, mert
  az Idempotency-Key önmagában elég lenne.
- Automatikus retry: `@capacitor/network` `networkStatusChange('connected')`
  → `drainQueue()`. (Saját listener, NEM nyúl a `HeartbeatService`-hez —
  `core/realtime/**` más mérföldkő (M5) területe.)
- UI: "N feltöltés vár (offline)" banner + listaelemenkénti "Törlés" gomb
  (`data-testid="upload-queue-banner"`/`"upload-queue-item"`/
  `"upload-queue-remove-btn"`) a feltöltő oldalon.

### Natív függőségek (M4, pinnelve)

| Csomag | Verzió |
|---|---|
| `@capacitor/camera` | `^7.0.5` |
| `@capacitor/filesystem` | `^7.1.9` |

### AndroidManifest — M4 változások (amit EZ a kártya adott hozzá)

```xml
<intent-filter>
    <action android:name="android.intent.action.SEND" />
    <category android:name="android.intent.category.DEFAULT" />
    <data android:mimeType="application/pdf" />
    <data android:mimeType="image/*" />
</intent-filter>
<intent-filter>
    <action android:name="android.intent.action.SEND_MULTIPLE" />
    <category android:name="android.intent.category.DEFAULT" />
    <data android:mimeType="application/pdf" />
    <data android:mimeType="image/*" />
</intent-filter>
```

**Amit ez a kártya SZÁNDÉKOSAN NEM adott hozzá** (más mérföldkő/koordinátor
területe): semmilyen `<uses-permission>` sort (lásd M4.2 korlát fent) — a
meglévő `CAMERA` jogosultság (M3.3, QR-hoz) elég az `@capacitor/camera`
híváshoz, extra médiajogosultságra az M4.1/M4.2 kódja nem támaszkodik.

## 2. Lokális build — SDK/eszköz NÉLKÜL (amit egy fejlesztő gép mindig tud)

```bash
cd frontend
npm ci --legacy-peer-deps
npm test                 # vitest — PlatformService, base-url interceptor, "Szerver címe"
                          # képernyő (native-setup.service, native-setup/native-only guard,
                          # first-run-wizard), back-button.service, heartbeat.service,
                          # natív Google-login (NativeGoogleAuthService, login.page
                          # signInNative — siker/cancelled/403/401), AuthService.logout
                          # natív ága, NotificationPollService (M5.1 poll-loop + engedély-
                          # dedup), ReminderSyncService (M5.2 ütemezés-dedup), ActionUrl→
                          # route leképezés (M5.3)
npm run build:prod
npx cap sync android      # Android SDK nélkül is fut (csak fájlokat másol/generál)
```

Ez ellenőrzi, hogy a webes build és a Capacitor-szinkron hibátlan — de **nem**
futtat Gradle-t, tehát APK-t sem ad. Ehhez Android SDK + JDK 21 kell (lásd 3.).

## 3. Lokális APK-build — Android Studio / SDK telepítéssel

1. Telepítsd az **Android Studio Ladybug (2024.2)+**-t (tartalmazza a
   szükséges SDK-platformokat és a parancssori eszközöket is).
2. JDK: **Temurin 21** (a Capacitor 7.6.11 auto-generált
   `capacitor.build.gradle`-je ezt írja elő — ne tegyél fel másikat
   elsődlegesnek, a `JAVA_HOME`-nak erre kell mutatnia).
3. Gradle/AGP verziót NE módosítsd kézzel — pinnelve:
   `frontend/android/gradle/wrapper/gradle-wrapper.properties` (Gradle 8.11.1),
   `frontend/android/build.gradle` (AGP 8.7.2). Ezek a CI-ban reprodukálható
   buildhez kellenek.
4. Build:
   ```bash
   make android-apk
   # vagy kézzel:
   cd frontend && npm run build:prod && npx cap sync android
   cd android && ./gradlew assembleDebug
   ```
   Eredmény: `frontend/android/app/build/outputs/apk/debug/app-debug.apk`.
5. Emulátorhoz **kötelezően Google Play Services image** kell (nem AOSP) — a
   későbbi (M2) Credential Manager natív login csak ezen működik.

## 4. CA telepítése a telefonra és a szerver-URL beállítása

A család otthoni szervere **önaláírt belső CA-t** használ (nincs publikus
Let's Encrypt — LAN-only elv, ADR-0003). A natív kliens **kizárólag a
`src="user"` bizalmi utat** fogadja el (`network_security_config.xml`,
M3.1 — lásd a terv 2. szakaszát), tehát a CA-t egyszer, kézzel kell
telepíteni minden eszközre:

1. Generáld/frissítsd a szerver tanúsítványát a statikus LAN-IP-vel:
   ```bash
   LAN_IP=192.168.1.50 ./scripts/init-tls-ca.sh family-os.local
   ```
   (A SAN ettől függetlenül mindig tartalmazza a `family-os.local`/`.lan`
   neveket is — a fenti hívás csak a LAN-IP-t és a CN-t adja hozzá/állítja be.)
2. Másold a `docker/nginx/certs/ca.crt`-t az eszközre (pl. e-mailben, vagy
   `adb push ca.crt /sdcard/Download/`).
3. Androidon: **Beállítások → Biztonság → Titkosítás és hitelesítő adatok →
   Tanúsítvány telepítése → CA-tanúsítvány** → válaszd ki a fájlt.
4. A szerver-URL megadása: az app első indításkor automatikusan a **"Szerver
   címe"** képernyőre visz (lásd 1/b. szakasz) — írd be a LAN-IP-t vagy a
   `family-os.local` nevet, nyomd meg a **"Kapcsolat ellenőrzése"**-t (zöld
   pipa = OK), majd a **"Mentés"**-t. Később a **Beállítások → Szerver**
   menüpontból bármikor módosítható.

## 5. Emberi kapuk (K1–K4) — mire vár emberre

| Kapu | Mikor | Mi a teendő | Státusz |
|---|---|---|---|
| **K1** | M0 után | [ADR-0016](../decisions/ADR-0016-android-capacitor-port.md) elfogadása — a spike-jegyzőkönyvek (M0.1–M0.4) fizikai eszközön futtatandók, utána ember dönt. | ⛔ **DRAFT, elfogadásra vár** |
| **K2** | M0.3 előtt | Google Cloud Console — Android OAuth-kliens regisztrálása `hu.familyos.app` csomagnévvel + a debug-keystore SHA-1-gyel (`./gradlew signingReport`).  **Útmutató: [K2-google-console.md](K2-google-console.md), debug SHA-1 benne.** | ⛔ **folyamatban a felhasználónál** (a kódoldal, M2, kódszinten kész — lásd 1/c. szakasz) |
| **K3** | M8.1 | Release-keystore létrehozása + CI-secretbe töltése. **Keystore-t SOHA ne tegyél repóba.** Útmutató: [release-keystore.md](release-keystore.md). | ⛔ **folyamatban a felhasználónál** (a kódoldal — `signingConfigs.release`, feltételes CI-job — kódszinten kész, lásd 7. szakasz) |
| **K4** | M8.1 után | A release-keystore SHA-1-jének regisztrálása ugyanabban az OAuth-kliensben (különben a release-build logina rejtélyesen bukik). Ugyanott: [release-keystore.md](release-keystore.md#2-sha-1-kinyerése-k4-hez). | ⛔ **nem indulhat K3 előtt** |

## 6. Mi marad eszközre az M0-ból

> Lépésről lépésre próba-útmutató és jegyzőkönyv: [eszkozos-proba.md](eszkozos-proba.md).

Az M0.1–M0.4 spike-ok (névfeloldás+CA fizikai eszközön, Capacitor
hello-world, natív Google Sign-In, qa-stream SignalR-spike) **fizikai Android-
eszközt és embert igényelnek** — ezeket ez a kártya nem tudta elvégezni. Az
ADR-0016 "Spike-eredmények" szakasza tartalmazza a kitöltendő jegyzőkönyv-
sablont; ennek kitöltése után léphet az ADR Elfogadva státuszba (K1).

## 7. M8 — Kiadás és üzemeltetés (kódszinten kész, K3/K4 emberi kapura vár)

A K3/K4 EMBERI kapukon kívüli rész (08-android-port-terv-full.md M8 kártya, M8.1–M8.4):

- **M8.1 — release-signing.** `frontend/android/app/build.gradle`:
  `signingConfigs.release` CSAK akkor jön létre, ha mind a négy
  `FAMILYOS_RELEASE_KEYSTORE`/`_PASSWORD`/`_KEY_ALIAS`/`_KEY_PASSWORD` env be van
  állítva (helyben vagy CI-ból) — lásd [release-keystore.md](release-keystore.md)
  (keystore létrehozása, SHA-1 kinyerése, GitHub secretek, rotáció). `versionCode`/
  `versionName` a `frontend/package.json` `version` mezőjéből generálódik
  (felülírható `FAMILYOS_VERSION_NAME`/`FAMILYOS_VERSION_CODE`-dal). `minifyEnabled
  false` marad (Capacitor-ajánlás — a kód 99%-a bundle-elt web-tartalom, az R8 csak a
  natív réteget rövidítené, kockázattal). `.github/workflows/android.yml`
  `android-release-apk` job-ja feltételes: amíg a négy CI-secret hiányzik, minden
  lépése SKIP és a futás summary-jában megjelenik egy "K3 hiányzik" figyelmeztetés;
  meglétük esetén `assembleRelease` + `apksigner verify` + `app-release` artifact.
- **M8.2 — `/downloads/` disztribúció.** `docker/nginx/family-os.conf` `location
  /downloads/` (statikus fájlok, `application/vnd.android.package-archive` MIME az
  `.apk`-hoz) egy `downloads` named Docker-volume-ból szolgál ki
  (`docker-compose.yml`) — a kép build-idejű `docker/nginx/downloads/index.html`-je
  (magyar nyelvű letöltő-oldal, beágyazott, előre generált SVG QR-kód a
  `https://family-os.local/downloads/family-os.apk` címre, NINCS külső CDN/kliens-JS)
  az ELSŐ konténerindításkor automatikusan átmásolódik az üres volume-ba (Docker
  named-volume-seed). Az APK/CA tényleges publikálása: `make android-publish
  APK=<út>` / `make android-publish-ca` (lásd a gyökér `Makefile`-t) —
  `docker compose cp`-vel írja a futó `web` konténerbe, NEM igényel image-rebuildet.
  A webes Beállítások → "Mobil" fül (`mobile-setup.page.ts`, M3.4-ből örökölt QR+link
  oldal) innentől valódi tartalmat szolgál ki; a fül natívon el van rejtve
  (`settings.page.ts`, `@if (!isNative())`) — a telefonon, már az appban ülve nincs
  értelme a "párosítsd a telefonodat" oldalnak.
  **Nincs korábbi 09-es terv erre** (a `09-hordozhato-telepitokeszlet.md` egy MÁSIK,
  Tauri-alapú desktop-telepítő terve, nem az APK-disztribúcióé) — ez a minimális
  nginx+volume+Makefile-megoldás ennek a kártyának a saját, önálló döntése.
- **M8.3 — verzió-banner.** `frontend/src/app/core/version/` (`SystemVersionApiService`,
  `VersionCheckService`, `UpdateBannerComponent`, `version-compare.util.ts`) — a MÁR
  LÉTEZŐ `GET /api/v1/system/version`-t (auth kell) fogyasztja, NEM implementálja újra.
  `VersionCheckService.init()`-et a `ShellComponent.ngOnInit()` hívja (a
  `HeartbeatService.start()` mintájára) — ez a "auth után" kikötés gyakorlati
  megvalósítása, mert a Shell kizárólag a bejelentkezett nézet mögött mountolódik.
  Induláskor + minden előtérbe kerüléskor (`@capacitor/app` `appStateChange`) újra
  ellenőriz; eltérő verziónál egy nem-blokkoló, bezárható banner jelenik meg a
  `/downloads/`-ra mutató linkkel. Weben a service minden metódusa no-op
  (`PlatformService.isNative()` mögött) — nincs banner. Commit-embedding (build-időben
  beégetett git SHA) NEM készült — nincs hozzá meglévő build-lépés, és új bevezetése
  túlmutatna ezen a kártyán; az összevetés kizárólag a `version` mezőt nézi.
- **M8.4 — DELIVERY.md.** Lásd [DELIVERY.md](../DELIVERY.md) "11. Mobilalkalmazás
  (Android)" szakaszát — családtag-telepítés lépésről lépésre, a négy emberi kapu
  állapota.

**Amit ez a kártya NEM tett meg** (emberi vagy eszközös feladat, lásd fent): a
release-keystore tényleges létrehozása (K3), a release SHA-1 Console-regisztrációja
(K4), és a release-aláírt APK-n a natív Google-login fizikai eszközön való igazolása
(ami a DoD szerint K4 UTÁN esedékes — a debug-login nem helyettesíti).


## Ismert natív csapda — CapacitorHttp és relatív URL-ek

A `CapacitorHttp` (M2.4) minden `HttpClient`-hívást a natív rétegre terel; RELATÍV URL-t
(`./assets/i18n/hu.json`) a natív oldal nem tud feloldani, ezért a fordítások üresen
maradtak (az emulátoros smoke fogta meg, 2027-01-01). Megoldás: a fordítás build-időben beágyazva (`StaticTranslateLoader`, `app.config.ts`), nincs
HTTP-betöltés; a base-url interceptor pedig csak a `/api/`, `/hubs/`, `/healthz` útvonalakat
abszolutizálja, az app saját assetjeit nem.
