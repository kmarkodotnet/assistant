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
