# Code review — Android (Capacitor) port, teljes lánc (M1→M3→M2→M6→M5→M4)

- Ág: `feature/android-m4-capture` @ 2950b3b · Bázis: `code-review-fix` (merge-base b901d11) · 20 commit, 145 fájl
- Kontraktok: 08-android-port-terv-full.md (A1–A8, zárt döntések), ADR-0016 (ELFOGADVA), docs/android/README.md

## Döntés: REJECT — 3 blokkoló. A lánc egyébként érett, a blokkolók pontszerűen javíthatók.

## Blokkoló

1. **`frontend/android/app/src/main/res/xml/network_security_config.xml:16-22` — a user-CA bizalom csak
   `family-os.local`-ra szól, nincs `<base-config>`.** minSdk 29 / target 35 mellett az alapértelmezett
   base-config KIZÁRÓLAG `system` anchort tartalmaz, tehát a felhasználó által telepített családi CA nem
   érvényes IP-címre menő kapcsolatra. A dokumentált fő útvonal viszont éppen az IP:
   `NetworkDiscoveryPlugin.kt:22-26` ("a natív kliens a feloldott IP-CÍMRE csatlakozik"),
   `native-setup.service.ts:91-98` (https://IP), `first-run-wizard.page.ts:63` (placeholder 192.168.1.50),
   README §4:441 ("írd be a LAN-IP-t"), valamint a QR (`mobile-setup.page.ts`, location.origin).
   Következmény: TLS-hiba minden IP-alapú kapcsolódásnál, az app nem tud csatlakozni.
   Javítás: explicit `<base-config cleartextTrafficPermitted="false">` user+system anchorral (és ADR-0016 §4
   hatókörének frissítése), VAGY az IP-út elhagyása (akkor az mDNS→IP és a QR-flow is törlendő).

2. **`documents.facade.ts:114` — az `appErr?.code === http_0` ág sosem illeszkedik, az offline sor holt kód.**
   A `http-error.interceptor.ts:40` a kódot `body?.type ?? http_ + status`-ként képzi; transport-szintű
   hibánál az `err.error` egy `ProgressEvent`, melynek `.type` értéke "error", tehát a kód is "error" lesz.
   Így az M4.4 elfogadási kritérium ("reptéri módban fotózott számla otthon magától felmegy") nem teljesül,
   a felhasználó azonnali hibát lát. A teszt (`documents.facade.spec.ts:72`) kézzel injektál http_0-t,
   ezért nem fogja meg. Javítás: `status === 0` alapú ág (az AppError kapjon `status` mezőt) + teszt a
   VALÓDI interceptor-láncon át.

3. **`ShareIntentPlugin.kt:70-72` — path traversal a content-provider `DISPLAY_NAME`-jéből.**
   A `File(shareDir, timestamp-name)` szanitizálás nélkül fűz; a timestamp-prefix csak a VEZETŐ "../"-t
   semlegesíti, az "a/../../../shared_prefs/CapacitorStorage.xml" viszont kilép a cache-ből és felülírja az app
   saját SharedPreferences-ét, benne a `familyos.native.baseUrl`-lel (`native-setup.service.ts:8`). Egy
   rosszindulatú telepített app így átirányíthatja a klienst (és a session-cookie-t) saját szerverre. Ugyanez a
   hiba a JS-rétegben: `upload-queue.service.ts:81`. Javítás: csak a basename használata (elérésiút-elválasztók
   és ".." szűrése) + canonical-path tartalmazás-ellenőrzés MINDKÉT rétegben.

## Súlyos

4. **`reminder-sync.service.ts:111`** — `actionUrl: /tasks/{id}` ill. `/deadlines/{id}`; az ág saját tesztje
   (`action-url-routes.spec.ts:60-68`) kimondja, hogy ezek NEM létező route-ok, a koppintás a catch-all-on a
   gyökérre visz, az M5.3 "navigáció helyes" nem teljesül. A teszt elvárásként rögzíti a hibát, nem bukik el
   rajta. Javítás: a létező lista-route-ok (`/tasks`, `/deadlines`), amíg nincs `:id` child.
5. **`app.config.ts:59-86` + `reminder-sync.service.ts:52`** — az APP_INITIALIZER-eket az Angular szinkronban
   hívja, és csak utána `Promise.all`-ozza, tehát a fire-and-forget initializerek az `applyPersistedBaseUrl()`
   (Preferences.get await) BEFEJEZÉSE ELŐTT futnak. A `syncIfOnline()` szinkron subscribe-ol a
   `GET /api/v1/reminders`-re, a `baseUrlInterceptor` még üres base-URL-t lát, a kérés a WebView originre megy
   és csendben elbukik: hidegindításkor az emlékeztető-tükrözés sosem fut le. Javítás: a függő initializerek
   láncolása egyetlen, az `applyPersistedBaseUrl()`-t awaitelő initializerbe.
6. **`ShareIntentPlugin.kt:45-88,116`** — a content-URI → cache másolás a UI-szálon fut (`onCreate`/`onNewIntent`),
   méretkorlát és MIME-whitelist-ellenőrzés nélkül (a `resolver.getType` értékét nem validálja): ANR nagy
   megosztásnál, majd OOM a `binary-codec.ts:41` base64-nél. A `clear()` csak a memóriabeli listát üríti, a
   másolt cache-fájlokat SOHA nem törli, így korlátlanul nő a cache (ugyanígy az árva upload-queue fájlok).
7. **`upload-queue.service.ts:133-160`** — nincs retry-vihar-védelem: az `attempts` nő, de sehol nem használt;
   nincs backoff, nincs max-próbálkozás, és egy nem újrapróbálható 4xx (400/413/415) ÖRÖKRE a sorban marad,
   minden hálózatváltásnál és appindításnál újraküldve. A `draining` csak a párhuzamosság ellen véd.

## Közepes

8. `GoogleAuthPlugin.kt:50` — `CoroutineScope(Dispatchers.Main)` SupervisorJob/handler nélkül, és csak a `GetCredential*`/parsing kivételek vannak elkapva: bármely más Throwable megöli a scope-ot (a későbbi `signIn`-ek soha nem settle-elnek, a `login.page.ts` spinner örökre pörög) és crasheli az appot.
9. `qa-stream.service.ts:24-30` — az ADR-0016 §5 / X3-D1 döntése (transport = LongPolling/SSE, NEM WS) nincs implementálva: a `withUrl()` transport/`skipNegotiation` nélkül natívon először WS-t próbál, amin a session-cookie nem megy át; a connection a base-URL-lel cache-elődik (szerver-cím váltás után elavul).
10. `AndroidManifest.xml:5` — `allowBackup="true"`: az Android Auto Backup a CapacitorHttp cookie-jart (`__Host-family-os-session`) és a Preferences-t a Google Drive-ra menti, szemben az ADR-0003/0016 "semmi nem kerül külső felhőbe" elvvel (amit a `login.privacy` a felhasználónak ígér).
11. `heartbeat.service.ts:14-21` + `shell.component.ts:38` — a `start()` nem idempotens, a shell minden logout→login ciklusban újra mountolódik: ciklusonként egy 60 s-es interval és egy Network-listener szivárog (root singleton, az `ngOnDestroy` nem fut).
12. `notification-poll.service.ts:131-139` — a teljes `body` a rendszer-értesítésbe kerül, a csatorna `importance: 4`, `visibility` nincs állítva, így a tartalom a zárolási képernyőn is látszik. Javasolt `visibility: 0`.

## Alacsony

13. `tailwind.css:14-27` + `button.component.ts:29` — a min. 48x48-as `::after` MINDEN `ui-button`-ra rákerült; kisebb elemeknél átlóg a szomszédra (navbar harang vs. név) és elnyelheti annak kattintását, desktopon is.
14. `app.component.ts:21-25` + `document-upload.page.ts:99` — a `/documents/upload`-on állva újabb megosztás nem hoz létre új komponenst (azonos URL), a `consume()` nem fut, a fájlok pendingben ragadnak; kijelentkezve megosztva az authGuard `/login`-ra visz.
15. `Makefile:127-128` "JDK 17", a pinnelt/CI-követelmény JDK 21 (`android.yml:35`); `variables.gradle:18` még "Kotlin 1.9.24"-et ír (ma 2.4.21).
16. `android.yml:97` — a várt debug SHA-1 a workflow-ba égetve (secret-rotációnál néma CI-bukás); a workflow main push-ra nem fut, merge után a default ágon nincs APK-kapu.
17. `NetworkDiscoveryPlugin.kt:38,71,80` — a `resolved` flag két szálról íródik `@Volatile` nélkül; pending `discover()` közbeni újabb hívás felülírja a `pendingCall`-t (elhagyott JS-promise).

## Ellenőrzött pontok (rendben)

- **Nulla backend-változás:** `git diff code-review-fix...HEAD -- src/ tests/` ÜRES.
- **Platform-elágazás:** `isNativePlatform()/getPlatform()` csak `platform.service.ts:17` (grep tiszta).
- **A4:** nincs beégetett client ID (grep); `serverClientId` futásidőben `GET /api/v1/auth/config`-ból (`native-google-auth.service.ts:30-35`); a Kotlin plugin nem ismer client ID-t.
- **A3/X5:** a `baseUrlInterceptor` a lánc VÉGÉN (`app.config.ts:34-39`), a prefix-ellenőrzések relatív URL-en futnak, a `withCredentials` natívon nem kapcsol ki; logoutkor a jar ürül.
- **A5/A6:** 409 = siker és kikerül a sorból, az Idempotency-Key nincs hosszú távú védelemként feltüntetve, a conflict-típus egyezik (`ExceptionToProblemDetailsMiddleware.cs:92`); az upload-endpoint érintetlen.
- **Titok:** nincs .keystore/.jks/base64-kulcs a diffben; a Preferences csak szerver-URL-t és sor-metaadatot tárol; a CI a debug-kulcsot secretből állítja vissza.
- **Poll:** `resume()` duplikáció-védett (`intervalId` őr), háttérben `pause()`; engedélykérés csak prompt státusznál; a ReminderSync LAN-hiányban/hibánál csendes no-op.
- **Manifest:** permissionök minimálisak, intent-filterek pontosak (SEND + SEND_MULTIPLE, application/pdf + image/*), exported flagek Android 12+-ra helyesek, FileProvider nem exportált.
- **Web-regresszió:** a natív kód végig PlatformService mögött no-op; az interceptor weben érintetlen URL-t ad; az audit-log kártyanézet `sm:hidden`/`hidden sm:block` (a tábla 640px felett változatlan).
- **Doksi:** 60 s poll, 3000px/q85, SAN-bővítés, Kotlin 2.4.21 egyezik a kóddal (kivéve a 15. pont kommentjeit).
- **Teszt:** 376 vitest zöld; hiányzó esetek: backoff/max-attempt, fájlnév-traversal, initializer-sorrend, a http_0 kódszármaztatás valódi interceptorral.

# 2. kör — `feature/android-m8-release` @ 564bab8 (M7 + M8 ráépülve)

- Bázis: `code-review-fix` · 27 commit, 175 fájl · új: M7 (tesztek/smoke) + M8 (release-signing, /downloads, verzió-banner)

## Döntés: APPROVE WITH FIXES — blokkoló nincs; N1 és N4 merge előtt javítandó (egysoros), N5 a release-APK átadása (K3/K4) előtt.

## 1. körös findingok státusza

| # | Finding | Státusz | Hol |
|---|---|---|---|
| B1 | network_security_config base-config | JAVÍTVA | `network_security_config.xml:26-31` (user+system base+domain, cleartext false) |
| B2 | `http_0` holt offline-ág | JAVÍTVA | `app-error.model.ts:28`, `http-error.interceptor.ts:73`, `network-error.util.ts:19`, `documents.facade.ts:116`; regresszió valódi HttpErrorResponse(status:0)-val: `documents.facade.spec.ts:33-36` |
| B3 | path traversal a DISPLAY_NAME-ből | JAVÍTVA mindkét rétegben | `ShareFileNaming.kt:53-68` (basename + pontpont + vezérlőkarakter-szűrés), `ShareIntentPlugin.kt:189-191` (uuid cache-név), `upload-queue.service.ts:109` |
| S4 | /tasks/{id} nem létező route | JAVÍTVA (BUG-15 merge) | tasks/deadlines.routes `:id` child; `action-url-routes.spec.ts:60-68` most pozitív elvárás |
| S5 | APP_INITIALIZER sorrend | JAVÍTVA | `native-bootstrap.service.ts:44-56` (await, majd allSettled), `app.config.ts:55` egyetlen initializer |
| S6 | ShareIntent UI-szál / méret / MIME / cache-szivárgás | JAVÍTVA | `ShareIntentPlugin.kt:92,121,176-214` (IO-scope, MIME-fehérlista, 30 MB bounded copy), `:220-232` árva-takarítás, `:262-285` clear() töröl |
| S7 | retry-vihar, nincs backoff/max | JAVÍTVA | `upload-queue.service.ts:23-24,154-174,214-230` + UI `document-upload.page.ts:54-68` (Sikertelen / Újra / Törlés) |
| K8 | GoogleAuth scope SupervisorJob nélkül | NYITVA | `GoogleAuthPlugin.kt:50` (csak a GetCredential-ágak catchelve) |
| K9 | qa-stream transport (ADR 5. szakasz: nem WS) | NYITVA | `qa-stream.service.ts:29-31` |
| K10 | allowBackup=true | NYITVA - lásd N5 | `AndroidManifest.xml:5` |
| K11 | heartbeat.start() nem idempotens | NYITVA | `heartbeat.service.ts:16-20` (az M8 VersionCheck ugyanide került, de az started flaggel védett) |
| K12 | értesítés-tartalom a zárolási képernyőn | NYITVA | `notification-poll.service.ts:164` (importance:4, visibility nincs) |
| A13 | 48px pszeudo-elem minden gombon | JAVÍTVA | `tailwind.css:16-28` opt-in tap-target osztály |
| A14 | azonos URL-re érkező újabb megosztás | NYITVA | `app.component.ts:22-26` + `document-upload.page.ts:118` (mezőinicializátor, csak konstruáláskor fut) |
| A15 | JDK 17 / Kotlin 1.9.24 kommentek | JAVÍTVA | `Makefile:128`, `variables.gradle:20-21` |
| A16 | beégetett debug SHA-1 / nincs main-kapu | RÉSZBEN | `android.yml:99` beégetve marad; PR-kapu most main+code-review-fix (`:13-14`), push main-re továbbra sem fut |
| A17 | resolved mező Volatile nélkül | JAVÍTVA | `NetworkDiscoveryPlugin.kt:42-43,64` (+ superseded pendingCall reject) |

## Új findingok (M7/M8)

**Súlyos**

- **N1. Permanens hamis verzió-banner.** `frontend/package.json:3` = 0.1.0, a backend GET /api/v1/system/version viszont az assembly informational version-t adja (`Program.cs:216-233`), amit semmi nem állít be (`Directory.Build.props` — nincs Version property), tehát 1.0.0. A `version-compare.util.ts:128` puszta string-egyenlőtlenséget néz, így natívon MINDEN indításkor/előtérbe kerüléskor látszik az "Új verzió érhető el" sáv. Ez ellentmond a `DELIVERY.md:908-912` és `docs/android/README.md:500-511` ígéretének. Javítás: közös verzióforrás (Directory.Build.props Version = package.json version) VAGY szemver-összevetés ("csak ha a szerver ÚJABB").
- **N2. A B3 regressziós JVM teszt sosem fut.** Sem az `android.yml`, sem az `android-smoke.yml`, sem a `Makefile` nem hív gradlew test / testDebugUnitTest-et — a path-traversal kaput őrző `ShareFileNamingTest.kt` nincs CI-kapuban (csak assembleDebug fut).
- **N3. A Maestro-flow-k valószínűleg nem illeszkednek.** `01-setup-server.yaml:21,23,28,32,36` és `02-test-login.yaml:22` id-matcherrel hivatkozik data-testid attribútumokra; a WebView akadálymentesítési fáján a Chromium a HTML id attribútumot adja resource-id-ként, a data-testid-t nem. A workflow nem kötelező kapu, de a `docs/qa/ui-test-scenarios.md` 9.2 és a tesztmátrix "A+B próba zöld" állítása így nincs igazolva. Javítás: id attribútum a 6 elemre, vagy szöveg-alapú matcher.

**Közepes**

- **N4. Hamis gitignore-állítás a K3-útmutatóban.** `docs/android/release-keystore.md:26` szerint a .gitignore keystore/jks mintákkal véd — valójában `frontend/android/.gitignore:57-58` KI VAN KOMMENTEZVE, a gyökér .gitignore-ban pedig nincs ilyen minta. A K3 végrehajtásakor egy repóba másolt release-keystore nem lenne ignorálva.
- **N5. allowBackup=true a kiadásra szánt APK-ban** (`AndroidManifest.xml:5`): az Auto Backup a CapacitorHttp cookie-jart és a Preferences-t a Google Drive-ra menti — szemben az ADR-0003/0016 "semmi nem kerül külső felhőbe" ígéretével. Ez a K10 megismétlése, de M8-cal már a családnak ÁTADOTT csomagot érinti: allowBackup=false (+ dataExtractionRules) a K3/K4 előtt kötelező.
- **N6. ADR-státusz ellentmondás.** `docs/android/README.md:3,452` és `docs/DELIVERY.md:25,892` DRAFT-ként (K1-re várva) írja az ADR-0016-ot, miközben `ADR-0016:3` szerint ELFOGADVA, K1 teljesítve (2026-12-29). Maga az ADR is két helyen DRAFT-ról beszél (`:116,:179`).

**Alacsony**

- **N7.** `Makefile:1-5` — a .PHONY folytatósor duplikálva, a második sor TAB-bal kezdődik a .PHONY szabály után (make recipe-ként nyeli le); android-publish / android-publish-ca ezért nincs a .PHONY-ban.
- **N8.** `frontend/android/maestro/01-setup-server.yaml:25` beégetett https://10.0.2.2:8443-at vár, de a `Makefile:141-152` helyi android-smoke előfeltétel-listája a docker-compose.smoke.yml override NÉLKÜLI indítást írja (web a 443-on) — a helyi futtatás így elbukna.
- **N9.** `frontend/android/app/src/test/java/hu/familyos/app/ShareFileNamingTest.kt` nyers NUL/BEL bájtot tartalmaz stringliterálban (1693. bájt), ezért a git binárisként kezeli - nincs diffelhető review; unicode-escape (u0000 / u0007) lenne helyes.
- **N10.** A server-szintű error_page 404 /index.html (`docker/nginx/family-os.conf:98`) a /downloads/ alatti hiányzó fájlra is az Angular index.html-t adja (még nem publikált family-os.apk esetén HTML töltődik le APK helyett).
- **N11.** A downloads named volume seedelése csak az ELSŐ indításkor történik; egy későbbi index.html-változás image-rebuild után sem jut ki a volume-ba (a doksi ezt nem említi).

## Ellenőrzött pontok (rendben)

- **Nulla backend-változás:** `git diff code-review-fix...HEAD -- src/ tests/` ÜRES. **Platform-elágazás:** Capacitor.isNativePlatform() kizárólag `platform.service.ts:17`.
- **Release-signing titokkezelés:** a jelszavak csak az assembleRelease lépés env-jében (`android.yml:194-197`); GITHUB_ENV-be csak a keystore ÚTVONALA kerül (`:189`); a release-jobban nincs jelszavas keytool -list; az artifact csak az APK; signingConfigs.release csak mind a 4 env meglétekor jön létre (`app/build.gradle:36,68,85`), különben a release build-type aláíratlan és a job SKIP (`android.yml:120,128-135`).
- **CI-smoke:** a compose-jelszavak add-mask-olva (`android-smoke.yml:50-57`), a set -x melletti `ci-smoke.sh`-ban nincs titok, az adb root csak az emulator-runner script-jéből fut; KVM-lépés (`:42-47`), 8443 override (`docker-compose.smoke.yml`), nem kötelező kapu (nincs needs-bekötés, nincs continue-on-error sem).
- **nginx /downloads/:** autoindex off, csak a saját alias-könyvtár, helyes apk MIME; a QR-oldalon NINCS kliens-oldali JS (csak inline style, amit a CSP style-src unsafe-inline-ja enged) és nincs külső CDN — CSP-kompatibilis.
- **VersionCheck:** auth után, a Shell ngOnInit-jéből (`shell.component.ts:51-54`), idempotens (`version-check.service.ts:56`), hibára csendes (`:87-91`), weben no-op; a banner nem blokkol.
- **Determinisztikus verziózás:** versionCode/versionName a package.json-ból, env-ből felülírható (`app/build.gradle:11-24`) — a képlet monoton.
- **Web-regresszió:** `base-url.interceptor.spec.ts:98-119` (web változatlan) és `:125-176` (teljes lánc natív base-URL mellett, 401 -> AppError + /login navigáció), `web-noop.summary.spec.ts` 7 natív service-re egyszerre.
