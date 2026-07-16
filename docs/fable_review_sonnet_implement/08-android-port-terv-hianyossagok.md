# Android port terv — dokumentációs hiányosság-elemzés

> Státusz: REVIEW-OUTPUT v1.0 · Dátum: 2026-07-16
> Tárgy: [`08-android-port-terv.md`](08-android-port-terv.md) teljességi
> (nem kód-) felülvizsgálata.
> Cél: a terv 100%-os készre vitele, hogy egy-egy kártyát önállóan végrehajtó
> Sonnet-subagent NE akadjon el, NE tippeljen rosszat, NE hozzon csendben
> jóvá nem hagyott termék-döntést, és NE gyártson inkonzisztens eredményt.

Ez a dokumentum **nem módosítja** az eredeti tervet — csak a réseket katalogizálja.
Minden tételnél: **(a)** mi hiányzik/kétértelmű · **(b)** mit tippelne rosszul a
subagent · **(c)** konkrét javaslat. Ahol **emberi/termék-döntés** kell (nem
pótolható több részletezéssel), az külön jelölve: **⛔ DÖNTÉS KELL**.

## Súlyossági jelölés
- **BLOKKOLÓ** — a subagent elakad vagy garantáltan rosszat/inkonzisztenst gyárt.
- **SÚLYOS** — rossz irányú döntés vagy a kódbázissal ütköző feltevés.
- **KÖZEPES** — pontosítandó, különben minőség/karbantarthatóság sérül.
- **KISEBB** — finomítás.

A kalibrációként MÁR AZONOSÍTOTT három rés (M0.3 Cloud Console-recept hiánya,
fejlesztői toolchain-szekció hiánya, emulátor-stratégia hiánya) itt csak
kiegészítésekkel szerepel — nem ismételve.

---

## 0. Keresztmetszeti (több mérföldkövet érintő) hiányok

### X1 — Fejlesztői toolchain/környezet szekció hiánya · BLOKKOLÓ · ⛔ részben DÖNTÉS KELL
(Kalibrációs rés #2 — kiegészítés.) Sehol nincs rögzítve: Android Studio verzió,
compileSdk/targetSdk (a terv csak minSdk 29-et mond), NDK, JDK-verzió (a Capacitor
7 + AGP 8 JDK 17-et vár), Gradle/AGP-kompatibilitás, Capacitor major verzió, Node-
verzió a `cap` CLI-hez.
- **(b)** A subagent minden verziót „a legfrissebbre" tippel, ami AGP/Gradle/JDK
  inkompatibilitást okozhat, és az M1.4 CI-build reprodukálhatatlanná válik.
- **(c)** Külön „Fejlesztői környezet" szekció a fenti verziók pinjelt értékeivel;
  a targetSdk/compileSdk konkrét szám (⛔ a targetSdk termék-döntés: pl. 34 vs 35).

### X2 — Emulátor-stratégia · SÚLYOS
(Kalibrációs rés #3 — kiegészítés.) A `Google Play Services` image kötelező a
Credential Manager loginhoz; a custom CA emulátorra telepítése (adb / writable
system) más, mint fizikai eszközön; és az M1-től érdemes emulátort használni.
- **(c)** Adj „Emulátor vs fizikai eszköz" mátrixot: mely lépés melyiken fut, és a
  CA-telepítés parancssora emulátorra (`adb root; adb remount; /system/etc/security/cacerts`
  vagy user-cert + networkSecurityConfig `src="user"`).

### X3 — SignalR-valóság drift: a terv rossz hubokat céloz · BLOKKOLÓ
A terv session-stratégiája és értesítés-lánca feltételezi, hogy a feed/értesítés
SignalR-en jön, és a fallback „a **2 hubnál** (documents + notifications) polling".
A jelenlegi kódbázis viszont (a terv utáni 07-llm munka, `qa-stream.service.ts`):
- Az **egyetlen** FE-oldali SignalR-fogyasztó a **`/hubs/qa-stream`** (streamelt
  Q&A). A kódkomment szó szerint: *„NotificationsHub/DocumentsHub exist on the
  backend but nothing here has ever consumed them."*
- Tehát a terv által védeni kívánt „2 hub" a fronton **nincs is használatban**, a
  ténylegesen terhelő SignalR-út (Q&A-streaming, ami a DoD „keresés/Q&A" pontja) a
  tervben **egyáltalán nincs említve**.
- **(b)** A subagent az M0.4 spike-ot a documents/notifications hubra futtatja
  (ami amúgy sem hív semmit a fronton) → „zöld" eredmény, miközben a valóban
  fontos Q&A-streaming natív úton lehet, hogy nem működik. Vagy fordítva: a Q&A
  streamet kudarcnak veszi, holott van beépített REST-fallback (lásd DoD-1).
- **(c)** M0.4-et **qa-stream hubra** kell átfogalmazni. Rögzítendő, hogy a
  `QaStreamService.ensureConnected()` hibája esetén a hívó **már ma is** nem-
  streamelt REST-válaszra esik vissza (a kód kommentje szerint) — ez a natív
  fallback, nem kell újraépíteni. A „2 hub polling-fallback" mondat elavult, törlendő.

### X4 — mDNS TLD-konfliktus: `family-os.lan` mDNS-sel nem feloldható · BLOKKOLÓ
- Az `init-tls-ca.sh` a cert SAN-ját `family-os.lan`-ra állítja (default), és az
  egész 08-terv erre a névre épül (networkSecurityConfig, TLS).
- Az mDNS/avahi (M3.2, `_familyos._tcp`) szabvány szerint **kizárólag a `.local`
  TLD-t** hirdeti/oldja fel. A `.lan` **nem** mDNS-névtér.
- A társ-terv (`09-hordozhato-telepitokeszlet.md`) ezt már `<hostname>.local`-ként
  írja, és kifejezetten „a 08/M3.2-vel KÖZÖS" építőelemként hivatkozza — vagyis a
  két terv a hosztnévben (`.lan` vs `.local`) **ellentmond egymásnak**.
- **(b)** A subagent felteszi a `family-os.lan`-t hirdető avahi-t, ami soha nem fog
  feloldódni a telefonon; vagy `.local`-ra vált, de akkor a **cert SAN nem
  egyezik** (`family-os.lan`), és a TLS-hostnév-ellenőrzés bukik.
- **(c)** ⛔ DÖNTÉS KELL: egységes kanonikus hosztnév a teljes stackre
  (javaslat: `family-os.local`), és ehhez az `init-tls-ca.sh` default + a
  networkSecurityConfig `<domain>` + a 09-terv összehangolása. E nélkül az M0.2 és
  M3 egésze megbukik. Lásd még M0-a és M3-b.

### X5 — Base-URL-újraírás vs meglévő interceptorok prefix-ellenőrzése · SÚLYOS
Az FE **relatív** URL-eket használ (`/api/...`, `/hubs/qa-stream`, `/healthz`).
A `withCredentialsInterceptor` (amit a terv NEM említ — csak trace-id + error-
interceptort) a cookie-t így kapcsolja be:
`if (req.url.startsWith('/api/') || req.url.startsWith('/healthz')) …withCredentials:true`.
Az M1.2 `PlatformService.getApiBaseUrl()` a natív úton abszolút URL-t (pl.
`https://family-os.local/api/...`) fog képezni.
- **(b)** Ha a base-URL-t az interceptor-lánc ELŐTT abszolútra írja át, a
  `startsWith('/api/')` **nem talál** → a natív úton **csendben kikapcsol** a
  `withCredentials` (session-cookie elveszik), a trace-id és az error-interceptor
  is kimaradhat. A subagent hosszan keresné, miért nincs session.
- **(c)** Rögzítsd a huzalozási sorrendet: vagy (i) a base-URL-t egy interceptor a
  lánc VÉGÉN abszolutizálja (a prefix-ellenőrzések relatív URL-en fussanak), vagy
  (ii) a `withCredentialsInterceptor` prefix-egyeztetése bővüljön a natív bázis-
  URL-re is. A `qa-stream` `withUrl('/hubs/qa-stream')` szintén abszolút bázist
  igényel natívon — ezt is a PlatformService mögé.

### X6 — 08 és 09 terv koordinálatlan közös építőelemei · KÖZEPES
Az avahi/mDNS (M3.2 ↔ 09/gépnév), az nginx `/downloads` (M8.2 ↔ 09-disztribúció),
a CA-kezelés és a `GET /system/version` (M8.3 ↔ 09/L1) **mindkét tervben** szerepel,
eltérő megfogalmazással; mindkét terv még implementálatlan.
- **(b)** Külön worktree-kben párhuzamosan fejlesztve a compose (avahi), az nginx-
  konfig és a hosztnév-konvenció ütközik/duplázódik.
- **(c)** ⛔ DÖNTÉS KELL: melyik terv „birtokolja" a közös építőelemeket (avahi,
  downloads, hosztnév), a másik csak fogyasztja. Rögzítsd a sorrendet (pl. a 09/L
  hosztnév+avahi előfeltétele a 08/M3-nak).

---

## 1. „Zárt döntések" tábla

### D1 — „SignalR cookie-header kézi beállítás a WS-handshake-nél" technikailag kétes · SÚLYOS
A tábla és M0.4 azt írja, a WebSocket-handshake-nél kézzel állítjuk be a cookie-
fejlécet. A böngésző/WebView **nem enged egyéni fejlécet** a natív WebSocket-
transporton — a SignalR JS kliens (amit a `qa-stream` használ) sem. Ez ismert, kemény
korlát; a „kézi header" megközelítés a standard úton valószínűleg kivitelezhetetlen.
- **(b)** A subagent napokat tölthet egy megvalósíthatatlan megközelítéssel.
- **(c)** A spike-nak explicit alternatívákat kell mérnie: (i) SignalR `skipNegotiation:false`
  + LongPolling/ServerSentEvents transport (ezeken a cookie a sima HTTP-fejlécben
  megy, és a CapacitorHttp jar viheti), vagy (ii) `accessTokenFactory` + query-string
  token — de ez backend-változás (token-alapú auth a hubon), ami ütközik a
  „Backend-hatás: NULLA" elvvel. Rögzítsd, hogy a WS-transport egyéni fejléce
  NEM opció.

### D2 — „Beégetett CA" vs per-család CA-generálás — architektúra-ellentmondás · SÚLYOS · ⛔ DÖNTÉS KELL
A tábla és M3.1 „user-CA **és** beégetett CA együtt"-öt ír (`@raw/family_ca`). De az
`init-tls-ca.sh` **családonként egyedi** CA-t generál a szerveren. Egy **CI-ból
buildelt, letöltésre kínált egyetlen APK** (M8.2) csak EGY beégetett CA-t tartalmazhat
— az nem lehet minden család egyedi CA-ja. Vagyis a beégetett CA egy self-hosted,
per-család terméknél vagy a fejlesztő CA-ját tartalmazná (haszontalan/félrevezető),
vagy per-család APK-buildet igényelne.
- **(b)** A subagent beégeti a fejlesztői `docker/nginx/certs/ca.crt`-t, ami a
  felhasználók gépén generált CA-val NEM egyezik → a beégetett út sosem bízik meg a
  valós szerverben, csak a user-telepített út működik (a beégetés hamis biztonságérzet).
- **(c)** ⛔ DÖNTÉS KELL: (A) a terjesztett APK CSAK a `src="user"` utat használja
  (a család telepíti a saját CA-ját), a `@raw/family_ca` elhagyva; vagy (B) a 09-
  telepítő per-család buildeli/injektálja a CA-t az APK-ba. „B" jelentős pipeline-
  munka. A jelenlegi „egyetlen CI-APK + beégetett CA" kombináció önellentmondó.

### D3 — „nincs backend-változás" a session A-opciónál — megerősítve, de alul-huzalozott · KISEBB
A `GoogleTokenValidator` olvasata megerősíti: `Audience = [Auth:GoogleClientId]`
(web client ID) — ha a Credential Manager `setServerClientId(WEB_CLIENT_ID)`-t
használ, a backend **változatlanul** validál. Az állítás igaz. De a CapacitorHttp ↔
Angular `HttpClient` ↔ `withCredentialsInterceptor` huzalozás alul-specifikált (lásd X5).

---

## 2. M0 döntési fa és M0 mérföldkő

### M0-a — Névfeloldás az M0.2-ben (csirke-tojás a felderítéssel) · BLOKKOLÓ
M0.2 fizikai eszközön `https://family-os.lan`-t követel, DE a felderítés (mDNS) csak
M3.2. Hogyan oldódik fel a név a telefonon M0-ban? Az Android nem old fel `.lan`-t
(X4), és mDNS `.local`-t is csak korlátozottan (app-szintű NsdManager, nem rendszer-
szintű resolver). Nincs `/etc/hosts` a nem-rootolt Androidon.
- **(b)** A subagent nem tudja elérni a szervert az M0.2-ben, és a FAIL-teendő
  „CA/DNS hibakeresés" körökben ragad.
- **(c)** Rögzíts egy M0-specifikus, egyszerű névfeloldást: pl. statikus szerver-IP
  + a cert SAN-ban `IP:<lan-ip>` (az `init-tls-ca.sh` jelenleg csak `127.0.0.1`-et
  tesz a SAN-ba!), és az app egyelőre az IP-re csatlakozik; VAGY a router DNS-ében
  `family-os.local` A-rekord. Ez egyben M3-b előfeltétele.

### M0-b — M0.3 Cloud Console-recept · BLOKKOLÓ · ⛔ részben DÖNTÉS KELL
(Kalibrációs rés #1 — kiegészítés.) A kiegészítendő konkrétumok:
- A Credential Manager `GetGoogleIdOption`/`GetSignInWithGoogleOption`
  `setServerClientId(...)`-ja a **web** client ID legyen (nem az Android-kliensé) —
  csak így lesz az `aud` a meglévő web client ID (a `GoogleTokenValidator` ezt várja).
- Tisztázandó, hogy az „Android OAuth-kliens SHA-1-gyel" valójában **mire kell**
  a Credential Manager úton (a token audience a web client ID; az Android-kliens a
  csomagnév+SHA-1 párosításhoz). A terv egymondatos utalása félrevezet.
- **Két** SHA-1 regisztrálandó: a **debug** keystore (napi dev/emulátor) ÉS a
  **release** keystore (M8.1 után) ujjlenyomata — különben a release-buildben a
  login bukik (lásd M8-b).
- Ha az OAuth consent screen „Testing" státuszú (családi appnál valószínű): a
  teszt-userek e-mailjeit **allowlistázni kell** a Cloud Console-ban, különben a
  login még az app előtt elhasal.
- **(c)** Írj lépésről-lépésre receptet (⛔ a tényleges regisztráció emberi kapu),
  és rögzítsd, hogy a `GET /api/v1/auth/config` végpont már ma szolgáltatja a web
  client ID-t — a natív modul futásidőben onnan is elkérheti, nem kell beégetni.

### M0-c — CA-telepítés fizikai eszközre nincs specifikálva · KÖZEPES
A FAIL-teendő „CA/DNS hibakeresés"-t emleget, de a boldog út (CA-telepítés a
telefonra) receptje hiányzik: hova kerül, user-cert (Beállítások → Biztonság →
Tanúsítvány telepítése) vs system-cert, és hogy a `network_security_config`
`src="user"` útja Android 7+-on kell.
- **(c)** Rövid recept + az M3.4 QR-os CA-letöltés ide-előrehivatkozása.

### M0 — sorrend/számozás · KISEBB
A lépések M0.2 → M0.3 → M0.4 → M0.1 sorrendben számozottak (az ADR M0.1, de utolsó).
- **(c)** Számozd a végrehajtási sorrend szerint, hogy a subagent ne az M0.1-gyel
  kezdjen.

---

## 3. M1 — Projekt-alap és build

### M1-a — `assembleRelease` aláírt APK, de a keystore csak M8.1-ben jön létre · BLOKKOLÓ
M1.4 elfogadása: „aláírt APK artifact" a CI-ból. De az aláíró keystore létrehozása
M8.1 (emberi kapu, a terv legvégén).
- **(b)** A subagent az M1.4-nél elakad (nincs keystore), vagy csendben generál
  egy ad-hoc keystore-t és beteszi a repóba — ami titok-a-repóban szabálysértés.
- **(c)** M1.4 használjon `assembleDebug`-ot (debug-keystore, ami az Android SDK-ból
  jön), vagy egy CI-titokból injektált **ideiglenes** aláírót; az igazi release-
  aláírás M8.1 után kösse be. Rögzítsd, hogy M1.4 kimenete **debug-APK**, nem release.

### M1-b — csomagnév + debug ÉS release SHA-1 a Cloud Console-ban · BLOKKOLÓ
Az appId `hu.familyos.app` (M1.1). A natív login (M2) csak akkor működik, ha ez a
csomagnév **és a build aláíró SHA-1-je** regisztrálva van az Android OAuth-kliensben.
Debug-buildben a debug-keystore SHA-1-je, release-ben a release-é — a kettő eltér.
- **(b)** A subagent M2-ben debug-buildben tesztel; ha csak a release-SHA-1 van
  regisztrálva (vagy fordítva), a login rejtélyesen bukik.
- **(c)** Rögzítsd, hogy már M0/M1 fázisban a **debug** SHA-1-et is regisztrálni kell
  (`./gradlew signingReport`), a release-SHA-1-et pedig M8.1 után (lásd M8-b).

---

## 4. M2 — Autentikáció

### M2-a — „Backend-hatás: NULLA" megerősítve, de a törékenység rögzítendő · KISEBB
Igaz (D3). Kiegészítés: rögzítsd, hogy a NULLA kizárólag akkor áll fenn, ha a
Credential Manager `serverClientId`-ja a **web** client ID; bármely más audience →
a `GoogleJsonWebSignature.ValidateAsync` `InvalidJwtException`-t dob, és a subagent
tévesen „backend-módosítás kell"-re következtethet (holott csak a natív hívás rossz).

### M2-b — M2.5 biometrikus zár + `FLAG_SECURE` scope és Maestro-ütközés · KÖZEPES
M2.5 „Opció" — nem eldöntött, hogy a DoD része-e. Emellett a `FLAG_SECURE` a
dokumentum-nézeten **letiltja a képernyőképet**, ami az M7.2 Maestro-smoke
screenshot-alapú lépéseit megtörheti.
- **(c)** ⛔ DÖNTÉS KELL: M2.5 in-scope vagy backlog? Ha in-scope, rögzítsd, hogy a
  `FLAG_SECURE` csak a dokumentum-nézeten aktív, és a Maestro-flow ne ott
  screenshotoljon (vagy dev-buildben kikapcsolható legyen).

### M2-c — M2 valós függése M1-re ÉS M3-ra · SÚLYOS
A gráf szerint M2 csak M0.3-tól függ. Valójában M2.2/M2.3 az M1-ben scaffoldolt
android-projektet és a `PlatformService`-t igényli, M2 eszközön való teszteléséhez
pedig az M3 TLS/CA-konfig kell (különben az eszköz el sem éri a szervert HTTPS-en).
- **(c)** Egészítsd a függőségi gráfot: M2 → {M0.3, M1, (teszteléshez) M3.1}.

---

## 5. M3 — Hálózat, TLS, offline

### M3-a — `@raw/family_ca` provenance + per-család CA · BLOKKOLÓ
Lásd D2. Konkrétan hiányzik: a fájl forrása (`docker/nginx/certs/ca.crt`, PEM),
ki és mikor másolja a `res/raw/`-ba, PEM vagy DER, commitolt-e. És a per-család
probléma (D2) miatt a beégetett út egy közös APK-ban elvi zsákutca.
- **(c)** D2 döntése után: ha „user-only" út — töröld a `@raw/family_ca`-t a
  mintából; ha per-család build — írd le a CA-injektálás pipeline-lépését.

### M3-b — NSD IP vs cert SAN — TLS-hostnév-ellenőrzés bukik · BLOKKOLÓ
Az NsdManager egy **IP-t** ad vissza. A szerver-cert SAN-ja viszont
`DNS:family-os.lan, DNS:localhost, IP:127.0.0.1` — a **LAN-IP nincs benne**. Ha az
app IP-re csatlakozik, a TLS-hostnév-ellenőrzés bukik; ha névre, akkor a nevet fel
kell oldani (X4/M0-a).
- **(b)** A subagent „megtalálja" a szervert NSD-vel, de a HTTPS-kapcsolat
  hostname-mismatch miatt elhasal, és nem érti, miért.
- **(c)** ⛔ DÖNTÉS KELL a stratégiáról: (i) az `init-tls-ca.sh` SAN-ja bővüljön a
  LAN-IP-vel (de DHCP-nél változhat → statikus IP kell), vagy (ii) az app a névre
  csatlakozzon és a nevet a router-DNS/mDNS oldja fel konzisztensen a cert SAN-nal.
  E döntés nélkül M3 egésze nem működik.

### M3-c — mDNS-fallback teljessége · SÚLYOS
M3.3 „fallback: kézi URL + QR", de: (1) számos router (AP-izoláció, mesh, IGMP-
snooping) blokkolja az mDNS-t — nincs leírva, mi történik ilyenkor; (2) a „kézi URL"
maga is a megoldatlan névfeloldásba fut (M3-b). A fallback nincs a végéig
specifikálva (a task explicit kérdése).
- **(c)** Specifikáld a teljes fallback-láncot: mDNS → (bukás) → kézi IP-cím
  megadása + IP-t tartalmazó cert (M3-b (i) út) → utolsó mentsvár: QR a pontos
  URL-lel. Rögzítsd, hogy a QR-nak IP-alapú URL-t is kell tudnia.

### M3-d — „azonnali" offline-jelzés vs 60s×3 heartbeat-késleltetés · KÖZEPES
A `HeartbeatService` 60 mp-enként pingel, és 3 hiba után jelez offline-t (≈3 perc
késleltetés). M3.5 „azonnali, érthető jelzés"-t kér a Wi-Fi-elhagyáskor,
`ConnectivityManager` alapján — de a natív esemény → `HeartbeatService` híd
(pl. `HeartbeatService.retry()`/azonnali offline-jelzés) nincs specifikálva.
- **(c)** Írd le a hidat: a Capacitor Network plugin `networkStatusChange` eseménye
  → azonnal `isOffline.set(true)` (nem várva a 3 sikertelen pingre), visszatéréskor
  `retry()`.

---

## 6. M4 — Natív dokumentum-bevitel

### M4-a — Idempotency-Key ephemeral cache vs hosszú offline-retry · KÖZEPES
M4.4: a késleltetett offline-retry ellen az Idempotency-Key „véd". De az
`IdempotencyMiddleware` `IMemoryCache`-t használ (per-process, lejáró) — egy órákkal/
napokkal későbbi retry (reptéri mód → otthon) idejére a kulcs **kiürül a cache-ből**,
tehát nem véd a duplázás ellen. A valódi hosszú távú védelem a **content-hash
`DuplicateDocumentChecker`** (a DI-ban jelen van).
- **(c)** Fogalmazd át: a hosszú offline-retry duplázás elleni védelme a szerver-
  oldali tartalom-hash dedup, az Idempotency-Key csak a rövid távú (retry-vihar)
  védelem. Ne állítsd, hogy az Idempotency-Key önmagában elég a késleltetett sorra.

### M4-b — 2500px+JPEG tömörítés OCR-hatása + HEIC · KÖZEPES · ⛔ részben DÖNTÉS KELL
M4.1 „hosszabb él max ~2500px, JPEG". A friss F8 OCR-munka szerint a szkennelt/
telefonos képek OCR-e már így is határeset; az agresszív átméretezés+JPEG-
újratömörítés ronthatja az OCR-t. Emellett a modern Android-kamerák HEIC-et adnak —
a HEIC → JPEG konverzió nincs említve.
- **(c)** ⛔ DÖNTÉS KELL: a 2500px/JPEG-minőség termék-paraméter, amit az OCR-
  pipeline-nal validálni kell (ne a subagent találja ki). HEIC-bemenet kezelése
  (konverzió vagy elvetés) rögzítendő.

### M4-c — Share-target MIME-lista · KISEBB
M4.2 „PDF/kép" — az intent-filter pontos MIME-listája (`application/pdf`, `image/*`)
és a több-fájlos megosztás (`SEND_MULTIPLE`) kezelése nincs rögzítve.

---

## 7. M5 — Értesítések

### M5-a — nincs FE-oldali értesítés-fogyasztó és nincs folyamatos poll · SÚLYOS
(X3 következménye.) M5.1 „előtérben érkező SignalR/polling esemény → rendszer-
értesítés". A valóság: a `NotificationsHub`-ot a front **nem fogyasztja**, és a
`getUnreadCount()` a `navbar`-ban **egyszer** fut (init-kor `subscribe`), nincs
folyamatos poll.
- **(b)** A subagent feltételezi, hogy létezik előtér-értesítési esemény, amit csak
  „rendszer-értesítéssé" kell alakítania — holott azt az egész mechanizmust (poll-
  loop vagy hub-fogyasztó) előbb létre kell hozni. Intervallum/akku-hatás
  meghatározatlan.
- **(c)** Rögzítsd, hogy M5.1 vagy (i) natív úton bekötteti a `NotificationsHub`-ot
  (backend-változás nélkül, ha a WS-cookie megoldott — lásd D1), vagy (ii) egy
  explicit előtér-poll-loop (`getUnreadCount`, pl. 60 mp) az új értesítésekre.
  Az intervallum és az akku-kompromisszum termék-döntés.

### M5-b — WorkManager-sync csak LAN-on + exact-alarm engedély · SÚLYOS
M5.2: „6 óránként (WorkManager)" reminder-sync + „zárt app mellett is szól
(hálózat nélkül is)". De: (1) a `GET /api/v1/reminders` **csak a home-LAN-on**
érhető el (ADR-0003) — a 6 órás sync otthonon kívül **bukik**; a „hálózat nélkül is
szól" csak az utoljára LAN-on előtöltött reminderekre igaz. (2) Az AlarmManager
pontos ébresztéséhez Android 12+-on `SCHEDULE_EXACT_ALARM`/`USE_EXACT_ALARM`
engedély kell — nincs említve.
- **(c)** Fogalmazd át: a sync csak LAN-on történik (opportunista), a pontos alarm
  a legutóbbi sync adatából dolgozik. Add hozzá az exact-alarm engedélyt és annak
  Android 13/14 futásidejű kérését.

### M5-c — ActionUrl → in-app route · KISEBB
Az `ActionUrl` app-relatív út (pl. `/documents` — a backlog szerint). A deep link
Angular-routerbe való leképezésének helyessége (minden ActionUrl valós in-app
útvonal-e) ellenőrizendő.

---

## 8. M6 — Mobil UX

### M6-a — szubjektív PASS-kritériumok · KISEBB
M6.2/M6.4 „vizuális átvizsgálás 2 eszközön" — objektív kritérium nélkül a subagent
nem tudja, mikor „kész". A „2 eszköz" konkrétsága összefügg M7-b-vel.
- **(c)** Jegyzőkönyv-sablon + konkrét ellenőrzőlista (safe-area px, min. touch-
  méret mérése), hogy a PASS ellenőrizhető legyen.

---

## 9. M7 — Tesztelés és minőségkapuk

### M7-a — M7.2 Maestro-környezet receptje hiányzik · BLOKKOLÓ
M7.2 emulátoron `test-login`-nal fut. De az `ADR-0018` szerint a `test-login`
Production-ben **feltétel nélkül 404** — a smoke-hoz a backend Development-módban
kell fusson, beállított `ALLOWED_EMAILS` + `BOOTSTRAP_ADMIN_EMAIL`-lel, és az
emulátornak el kell érnie a TLS-hosztot a telepített CA-val. Ez a teljes környezeti
recept (`make android-smoke`: melyik compose-profil, milyen env, hogyan éri el az
emulátor a `family-os.local`-t + CA) hiányzik. Emellett a `FLAG_SECURE` (M2.5)
töri a screenshotokat.
- **(b)** A subagent felállít egy emulátort, de a login 404-el (Production-backend),
  vagy nem éri el a szervert, és a `make android-smoke` sosem lesz zöld.
- **(c)** Írd le a smoke-környezetet: `ASPNETCORE_ENVIRONMENT=Development`,
  `ALLOWED_EMAILS`/`BOOTSTRAP_ADMIN_EMAIL` a teszt-userre, Google Play Services
  emulátor-image, CA-telepítés parancssora, és hogyan címzi az emulátor a szervert
  (10.0.2.2 host-loopback vs LAN-IP + cert-SAN). Rögzítsd a `FLAG_SECURE`-kikapcsolást
  dev-buildben.

### M7-b — M7.3 eszközmátrix konkrétumai · needs-decision · ⛔ DÖNTÉS KELL
„2 gyártó × 2 Android-verzió (10/14) × CA-út" — de mely gyártó/modell, honnan
beszerezve. Ez a család tényleges eszközparkjától függ.
- **(c)** ⛔ DÖNTÉS KELL: a felhasználó adja meg a valós célkészülékeket (gyártó/
  modell/verzió). A subagent ezt nem találhatja ki.

### M7-c — M7.4 03/TD5 konfliktus MÁR fennáll · KÖZEPES
M7.4 „ha a 03/TD5 még nem ment be, jelezd a konfliktust". A `backlog.md` szerint a
konfliktus **már valós**: a Playwright @smoke 8/54 tesztje bukik (elavult
locatorok), és az `ADR-0018` szerint a `docs/qa/ui-test-scenarios.md` §2 frissítendő
(test-login viselkedés). Tehát nem „ha", hanem „van" konfliktus.
- **(c)** Rögzítsd, hogy az Android-szakasz hozzáadása előtt a meglévő
  ui-test-scenarios.md §2 (test-login) és a 8 elavult locator állapotát tisztázni
  kell; hivatkozz a backlog „Playwright @smoke — 8/54" tételére.

---

## 10. M8 — Kiadás és üzemeltetés

### M8-a — M8.3 előfeltétele (02/C-A3) MÁR TELJESÜLT · KISEBB (pozitív, de rögzítendő)
A `GET /api/v1/system/version` **már létezik** (`Program.cs`, `RequireAuthenticated`,
válasz: `{ version, commit }`), tesztelt (`SystemVersionTests`). Tehát a
„02/C-A3 kártya kész (ha nincs, előbb azt)" bizonytalanság feloldható.
- **(b)** A subagent a bizonytalan megfogalmazás miatt vagy blokkolónak véli, vagy
  újraimplementálja a végpontot.
- **(c)** Frissítsd: „a végpont már él, csak fogyaszd; auth kell hozzá; a válasz
  `{version, commit}`; a verzió az assembly informational version-ből (git-tag)".

### M8-b — release-keystore SHA-1 újraregisztrálása a Cloud Console-ban — HIÁNYZÓ 4. emberi kapu · BLOKKOLÓ
M8.1 létrehozza a release-keystore-t. Az M1-b/M0-b szerint a natív loginhoz a build
aláíró SHA-1-jét regisztrálni kell az Android OAuth-kliensben. A release-keystore
SHA-1-je **csak M8.1 után** létezik — tehát a release-buildben a login csak akkor
működik, ha a release-SHA-1-et is beregisztrálják a Cloud Console-ban. Ez egy
**negyedik emberi Cloud Console-lépés**, ami nincs a felsorolt 3 kapu között.
- **(b)** A release-APK-ban a login rejtélyesen bukik (a debug működött), a
  subagent nem tudja, hogy Cloud Console-lépés hiányzik.
- **(c)** Vedd fel a 4. emberi kapuként: „M8.1 után a release-keystore SHA-1
  (`signingReport`) regisztrálása az Android OAuth-kliensben". Kösd a DoD-hoz
  (DoD-2).

### M8-c — /downloads átfedés a 09-tervvel · KÖZEPES
Lásd X6. M8.2 nginx `/downloads` + APK-publikálás ütközhet a 09/L1-disztribúcióval.
- **(c)** X6 koordinációs döntése szerint.

---

## 11. Ütemterv és kritikus út

### S1 — rejtett/alul-specifikált függőségek · SÚLYOS
A tábla szerint M2/M4/M5 csak M0.3-tól/M2-től függ, de **mind igényli az M1-et** (az
android-projekt + `PlatformService` ott jön létre), és M2 eszközön való működéséhez
M3.1 (TLS/CA) is kell (M2-c). Az „M3∥M4∥M5∥M6 párhuzamosítható" állítás így csak
akkor igaz, ha M1 (és a natív login M2) már kész.
- **(b)** Egy külön worktree-ben induló M4/M5-subagent az M1 android-scaffold nélkül
  azonnal elakad.
- **(c)** Frissítsd a gráfot: M1 minden natív mérföldkő előfeltétele; M2 →
  {M0.3, M1, M3.1}; a párhuzamosítás csak M1+M2 után nyílik.

---

## 12. Definition of Done

### DoD-1 — „keresés/Q&A demózva" natív SignalR best-effort · KÖZEPES
A streamelt Q&A a `qa-stream` hubon megy; natívon a WS-cookie kérdéses (D1). A
`QaStreamService` már ma REST-fallbackre esik hiba esetén.
- **(c)** A DoD mondja ki: a **streamelt** Q&A best-effort; a **nem-streamelt REST-
  fallback** működése az elfogadási minimum. Így a subagent nem veszi kudarcnak,
  ha a stream natívon nem jön össze.

### DoD-2 — nincs kritérium a RELEASE-buildben működő natív loginra · SÚLYOS
A DoD általánosan „login … demózva"-t ír. De a debug-SHA-1 ≠ release-SHA-1 (M1-b,
M8-b) miatt a login működhet debugban és bukhat a terjesztett release-APK-ban.
- **(c)** Egészítsd a DoD-ot: „a natív Google-login a **CI-ból származó, release-
  aláírt** APK-n, fizikai eszközön igazolva" (az M8-b Cloud Console-lépés után).

---

## Összegzés — súlyosság szerint

**BLOKKOLÓ (11):** X1 (toolchain), X3 (SignalR-valóság drift), X4 (mDNS `.lan`
vs `.local`), M0-a (névfeloldás M0.2-ben), M0-b (Cloud Console-recept), M1-a
(keystore vs assembleRelease sorrend), M1-b (SHA-1 regisztráció), M3-a (`@raw`
CA provenance/per-család), M3-b (NSD-IP vs cert-SAN), M7-a (Maestro-környezet),
M8-b (hiányzó 4. emberi kapu: release-SHA-1).

**SÚLYOS (9):** X2 (emulátor), X5 (URL-újraírás vs interceptor), D1 (WS-cookie
header kivitelezhetetlensége), D2 (beégetett CA vs per-család), M2-c (M2 rejtett
függése M1/M3-ra), M3-c (mDNS-fallback teljessége), M5-a (nincs FE értesítés-
fogyasztó/poll), M5-b (WorkManager csak LAN + exact-alarm), S1 (ütemterv rejtett
függőségek), DoD-2 (release-login kritérium). 

**KÖZEPES (8):** X6 (08↔09 koordináció), M0-c (CA-telepítés recept), M2-b
(FLAG_SECURE/Maestro), M3-d (azonnali offline vs heartbeat), M4-a (idempotency-
ablak), M4-b (2500px/JPEG OCR + HEIC), M7-c (TD5 már-fennálló konfliktus),
M8-c (/downloads átfedés), DoD-1 (Q&A best-effort).

**KISEBB (7):** D3, M0-számozás, M2-a, M4-c, M5-c, M6-a, M8-a (02/C-A3 már kész).

**Külön emberi/termék-döntést igényel (⛔):** X1 (targetSdk), X4 (kanonikus
hosztnév), X6 (terv-tulajdonjog), D2 (CA-stratégia), M0-b (Cloud Console tényleges
lépések), M2-b (M2.5 scope), M3-b (IP-vs-név TLS-stratégia), M4-b (tömörítési
paraméter + HEIC), M7-b (eszközmátrix konkrét készülékei).

**Kódbázissal megerősített ténymegállapítások:** a `system/version` (02/C-A3)
végpont már él és tesztelt (M8-a); a `GoogleTokenValidator` audience-ellenőrzése
egyetlen web client ID-re szól, tehát a „Backend-hatás: NULLA" auth-oldalon igaz,
de törékeny; a cookie-konfig (`__Host-family-os-session`, Secure, SameSite=Lax)
a tervvel egyezik; a `withCredentialsInterceptor` és a `qa-stream` egyetlen
SignalR-fogyasztóként való léte a terv utáni 07-llm munka eredménye, amivel a
terv több feltevése ütközik.
