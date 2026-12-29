# Android port (Capacitor) — TELJES Sonnet-implementációs spec

> Státusz: IMPLEMENTÁCIÓS SPEC v2.0 (FULL) · Dátum: 2026-07-18
> Egyesíti és lezárja: [`08-android-port-terv.md`](08-android-port-terv.md) (v1.0 kártyák)
> + [`08-android-port-terv-hianyossagok.md`](08-android-port-terv-hianyossagok.md) (teljességi review).
> Architektúra-igazságforrás: [`../architecture.md`](../architecture.md),
> [`../domain-model.md`](../domain-model.md), [`../frontend-structure.md`](../frontend-structure.md).
> Kapcsolódó: ADR-0003 (mobil csak LAN — VÁLTOZATLAN), ADR-0008 (workers realtime),
> cr260712-05 (push), [`09-hordozhato-telepitokeszlet.md`](09-hordozhato-telepitokeszlet.md).

---

## 0. Miért ez a doksi és hogyan használd

Ez a dokumentum a **végrehajtási igazságforrás** az Android-porthoz. A v1.0 terv jó
mérföldkő-struktúrát adott, de a teljességi review 11 BLOKKOLÓ és 9 SÚLYOS rést talált,
amelyek mellett egy önállóan dolgozó Sonnet-subagent **elakadna, rosszat tippelne, vagy
csendben inkonzisztens eredményt gyártana**. Ez a FULL-verzió mindegyik rést **feloldja**:
vagy konkrét, kódbázissal egyeztetett recepttel, vagy egy előre meghozott, indokolt
termék-döntéssel (CLAUDE.md: „minden mást dönts el magad és dokumentáld").

**Csak három dolog marad valódi emberi művelet** (nem pótolható több részletezéssel — lásd
[3. szakasz](#3-emberi-kapuk-négy-kapu)): Google Cloud Console-regisztrációk, a
release-keystore létrehozása, és a valós teszt-eszközök megnevezése.

### Sonnet-munkamódszer (minden kártyához kötelező)

A [`00-README-sonnet-utasitasok.md`](00-README-sonnet-utasitasok.md) „Globális szabályai"
érvényesek. Kiemelten:

1. **Olvasás előbb.** A kártya „Olvasd el először" fájljait NYISD MEG. Ne találgass
   API-szignatúrát — nézd meg a kódban.
2. **Zárt döntések.** Minden választás előre eldőlt (`Döntés:` jelöléssel). Ha a döntés a
   valósággal ütközik (hivatkozott fájl/endpoint nem létezik), **ÁLLJ MEG és jelentsd** —
   ne improvizálj.
3. **Egy kártya = egy ág + 1–2 commit.** A subagentnek CSAK az adott kártyát + a
   „Olvasd el először" listát add át, soha a teljes doksit.
4. **⛔ jelölés** = emberi kapu: a munka DRAFT-ig mehet, aktiválás/merge emberi jóváhagyással.
5. **Kapuk lezárás előtt:** `dotnet build` 0 warning + `dotnet test` zöld (backend-érintésnél);
   `pnpm test` (vitest) zöld (frontend-érintésnél); a kártya „Ellenőrzés" parancsai zölden;
   conventional commit.
6. **Elakadás:** 2 sikertelen próbálkozás után ÁLLJ MEG, írj 3 soros összefoglalót
   (mit próbáltál · hibaüzenet · hipotézis). Ne iterálj vakon.

---

## 1. Architekturális kötöttségek (amit a portnak tiszteletben kell tartania)

Ezek a kódbázisból/architektúrából eredő **kemény korlátok** — a subagent NE sértse meg őket.

| # | Kötöttség | Forrás | Következmény a portra |
|---|---|---|---|
| A1 | **SignalR hubokat KIZÁRÓLAG az `Api` process hosztolja**, a `Workers` MVP-ben nem push-ol (no-op notifier). | architecture.md §12, ADR-0008 | A worker-oldali események (dokumentum-feldolgozás vége) a UI-ra **polling/refresh** útján jutnak — nincs valós idejű push a feldolgozásra. A portnak ehhez kell igazodnia (nincs „feldolgozás kész" push). |
| A2 | **Egyetlen FE-oldali SignalR-fogyasztó a `/hubs/qa-stream`** (streamelt Q&A). A `NotificationsHub`/`DocumentsHub` létezik a backenden, de a fronton **semmi nem fogyasztja**. | `frontend/.../qa-stream.service.ts` (07-llm munka) | A v1.0 „2 hub polling-fallback" mondata **elavult** — lásd [5. szakasz](#5-signalr-a-natív-úton--a-valóság). |
| A3 | **Session cookie:** `__Host-family-os-session`, `Secure`, `SameSite=Lax`, HttpOnly, 30 napos sliding. Dev-en (HTTP) a `__Host-` prefix nem működik → dev-cookie-név a kivétel. | architecture.md §8.1, Infrastructure DI | A natív úton a cookie-jarnak ezt kell tartania; a `__Host-` prefix HTTPS-t követel (a belső CA HTTPS ezt adja). |
| A4 | **A backend audience egyetlen web client ID** (`Auth:GoogleClientId`); `GoogleTokenValidator` egyre validál. | architecture.md §8.1, GoogleTokenValidator | A natív Credential Manager `serverClientId`-ja **a web client ID** kell legyen → „Backend-hatás: NULLA". Bármi más `aud` → `InvalidJwtException`. |
| A5 | **Tartalom-hash dedup** a `Document.Sha256` unique indexen (`WHERE DeletedUtc IS NULL`) + `DuplicateDocumentChecker`. Az `IdempotencyMiddleware` `IMemoryCache`-t használ (per-process, lejáró). | domain-model.md §1.3, architecture.md §8.5 | A hosszú offline-retry duplikáció elleni **valódi** védelme a Sha256 dedup, NEM az Idempotency-Key (az csak rövid távú retry-vihar ellen véd) — lásd M4.4. |
| A6 | **Upload flow:** `POST /api/v1/documents` (multipart) → `Document(ProcessingStatus=Pending)` + `AiProcessingJob(ExtractText, Queued)` egy tranzakcióban → 201 + Document DTO. A pipeline aszinkron (Workers). | architecture.md §11.1 | A natív feltöltés ugyanezt az endpointot hívja, változatlanul; a feldolgozás állapotát a UI **pollozza** (A1). |
| A7 | **`ProblemDetails` (RFC 9457) minden API-hibára**, magyar `detail`. | architecture.md §8.2 | A natív hibakezelés (error-interceptor) ugyanazt a ProblemDetails-t kapja — nem kell külön natív hibaformátum. |
| A8 | **`Origin` enum + „AI nem aktivál automatikusan"** elv. Az `AiSuggested` rekordok jóváhagyásig inaktívak. | domain-model.md §0, §4 | A natív feltöltésből származó dokumentumok facet/task-javaslatai ugyanúgy jóváhagyásra várnak — a port ehhez nem nyúl. |

**Nulla-backend-változás elv.** A teljes Android-port úgy tervezett, hogy a backend
**változatlan** marad. Ha bármely kártyánál úgy tűnik, backend-módosítás kell:
**ÁLLJ MEG és jelentsd** (ez majdnem mindig téves natív hívást jelent, nem valódi
backend-hiányt — lásd A4).

---

## 2. Zárt döntések (NE nyisd újra)

A v1.0 tábla + a review által kikényszerített feloldások, egyben.

| Kérdés | Döntés | Indok |
|---|---|---|
| Technológia | **Capacitor** (ADR-0016) | ~95% kód-újrafelhasználás; natív Google Sign-In; belső CA `networkSecurityConfig`-gal kezelhető. |
| Session-stratégia | **A opció: `@capacitor/http`** natív cookie-jarral | Nincs backend-változás; `__Host-`/SameSite a natív rétegben rendben. |
| **Kanonikus hosztnév** | **`family-os.local`** az EGÉSZ stackre (⚠️ feloldás — lásd X4) | `.lan` nem mDNS-névtér; a `.local` mDNS-kompatibilis. Az `init-tls-ca.sh` default, a `networkSecurityConfig` domain és a 09-terv ehhez igazodik. |
| **TLS SAN** | A szerver-cert SAN-ja **`DNS:family-os.local` ÉS `IP:<statikus-LAN-IP>`** (⚠️ feloldás — M3-b) | Az NsdManager IP-t ad vissza; ha az app IP-re csatlakozik, a SAN-ban benne kell lennie az IP-nek. Statikus/DHCP-foglalt szerver-IP kötelező. |
| **Beégetett CA** | **ELHAGYVA.** A terjesztett APK CSAK a `src="user"` utat használja (⚠️ feloldás — D2) | Egyetlen CI-APK nem tartalmazhatja minden család egyedi (`init-tls-ca.sh`-generált) CA-ját → a `@raw/family_ca` hamis biztonságérzet. A család a saját CA-ját telepíti. |
| SignalR a natív úton | **qa-stream hub**, transport = **LongPolling/SSE** (nem WS); hiba esetén a `QaStreamService` **már ma is** REST-fallbackre esik (⚠️ feloldás — X3/D1) | A WebView WebSocket-transport nem enged egyéni cookie-fejlécet → a WS-cookie-header út kivitelezhetetlen. LongPolling/SSE-n a cookie a HTTP-fejlécben megy, a CapacitorHttp jar viszi. |
| Értesítés-mechanizmus | **Előtér-poll-loop** (`getUnreadCount`, 60s) az InApp értesítésekre (⚠️ feloldás — M5-a) | A `NotificationsHub`-ot a front nem fogyasztja; poll-loop egyszerűbb és backend-változás-mentes. FCM TILOS (privacy). |
| TLS bizalmi lánc | `network_security_config.xml`: **csak `src="user"` + `src="system"`**, kizárólag `family-os.local` domainre | Egyszeri user-CA-telepítés; rotációnál a user-CA út él. |
| Terjesztés | sideload APK a szerverről (nginx `/downloads/` + QR); Play Store NEM cél | Családi kör. A `/downloads`-t a **09-terv birtokolja** (X6), a 08 csak fogyasztja. |
| Verziók (toolchain) | **Pinnelt** — lásd [4. szakasz](#4-fejlesztői-környezet-pinnelt-verziók) | AGP/Gradle/JDK inkompatibilitás és reprodukálhatatlan CI-build ellen (X1). |
| minSdk / targetSdk / compileSdk | **29 / 35 / 35** (Android 10 min, Android 15 target) | WebView-szórás kezelése + friss Play-policy (X1 termék-döntés meghozva). |
| M1.4 CI-build | **debug-aláírt APK** (nem release) | A release-keystore csak M8.1-ben jön létre (M1-a). |
| Biometrikus zár + `FLAG_SECURE` (v1.0 M2.5) | **BACKLOG** (nem MVP-scope) (⚠️ feloldás — M2-b) | Elkerüli a Maestro-screenshot ütközést; nem blokkoló funkció. |
| Offline | csak jelzés + feltöltési sor; teljes offline munka NEM cél | ADR-0003. |
| iOS | nem tervezett (a választás nem zárja ki) | — |

---

## 3. Emberi kapuk (négy kapu)

A v1.0 három kaput sorolt; a review egy negyediket tárt fel (M8-b). **Mind a négy
⛔ EMBERI művelet** — a subagent DRAFT-ig viheti, de nem hajthatja végre:

| # | Kapu | Mikor | Mit kell tenni |
|---|---|---|---|
| K1 | **ADR-0016 elfogadása** | M0.1 után | A spike-jegyzőkönyvekkel megírt ADR-DRAFT emberi jóváhagyása. |
| K2 | **Google Cloud Console — Android OAuth-kliens** | M0.3 előtt | Android-kliens regisztrációja `hu.familyos.app` csomagnévvel + a **debug**-keystore SHA-1-gyel; ha a consent screen „Testing" → teszt-userek allowlistázása. (Recept: [M0-b](#m0b--google-cloud-console-recept-blokkoló-feloldva).) |
| K3 | **Release-keystore + CI-secret** | M8.1 | Keystore létrehozása, CI-secretbe töltése (titok a repóba SOHA). |
| K4 | **Google Cloud Console — release SHA-1** (ÚJ, M8-b) | M8.1 UTÁN | A **release**-keystore SHA-1-jének (`./gradlew signingReport`) regisztrálása ugyanabban az Android OAuth-kliensben — különben a release-APK loginja rejtélyesen bukik (a debug működött). |

**Egyetlen fennmaradó termék-input (nem kód):** a valós teszt-eszközök megnevezése
(gyártó/modell/Android-verzió) az M7.3-hoz — lásd [M7.3](#m7--tesztelés-és-minőségkapuk-függ-m2m6). Alapértelmezés a doksiban megadva.

---

## 4. Fejlesztői környezet (pinnelt verziók)

**BLOKKOLÓ-feloldás (X1).** A subagent NE „a legfrissebbre" tippeljen — az AGP/Gradle/JDK
inkompatibilitást és reprodukálhatatlan CI-t okoz. A CI és a lokális dev EZEKET használja:

| Komponens | Pinnelt érték | Megj. |
|---|---|---|
| Capacitor | **7.6.8** (M1-ben installálva) | `@capacitor/core`, `/android`, `/cli` azonos verzió. |
| Node | **20 LTS** | a `cap` CLI-hez és az Angular buildhez. |
| Csomagkezelő | **npm** (a repo `package-lock.json` + Makefile alapján) | ⚠️ a frontend-structure §1.1 pnpm-et ír, de a repo valósága npm; a `pnpm-lock.yaml` elavult. Egységesítés backlog-tétel. |
| **JDK** | **21** (Temurin) ⚠️ **JAVÍTVA** | Az X1 „JDK 17" feltevése TÉVES: a Capacitor 7.6.8 az auto-generált `capacitor.build.gradle`-be (`DO NOT EDIT`, `cap sync` felülírja) `VERSION_21`-et ír → a build JDK 21-et követel. Kézzel tartósan nem javítható. |
| Android Gradle Plugin | **8.7.2** | JDK 21-gyel kompatibilis. |
| Gradle | **8.11.1** (wrapper-pin) | `frontend/android/gradle/wrapper/gradle-wrapper.properties`. |
| compileSdk / targetSdk | **35 / 35** | Android 15. |
| minSdk | **29** | Android 10. |
| Android Studio | **Ladybug (2024.2)+** | referencia IDE; a CI headless Gradle-t használ. |

> **Megjegyzés (M1 tapasztalat):** a JDK 21-et véglegesnek vesszük (Capacitor 7 marad — a
> Capacitor 6-ra visszalépés indokolatlan regresszió). A tényleges `gradle assembleDebug`
> egy JDK 21 + Android SDK-val ellátott környezetet igényel — az M1 kódszinten kész és
> tesztelt, de az APK-build futtatása CI/valós gépen még **igazolandó** (lásd M1-státusz).

**Emulátor-stratégia (X2 — SÚLYOS, feloldva).**

- **Kötelezően `Google Play Services` (nem AOSP) system image** — a Credential Manager
  login csak ezen működik.
- **Melyik lépés hol fut:**

  | Lépés | Emulátor | Fizikai eszköz | Ok |
  |---|---|---|---|
  | M0.2 (hello-world, HTTPS) | ✅ | ✅ | mindkettőn |
  | M0.3 (Google Sign-In) | ✅ (Play image) | ✅ (ajánlott záró) | Credential Manager Play-image kell |
  | M0.4 (SignalR/qa-stream) | ✅ | — | hálózati spike |
  | M1–M6 fejlesztés | ✅ (elsődleges) | alkalmi | gyorsabb iteráció |
  | M7.2 Maestro-smoke | ✅ | — | CI-ban emulátor |
  | M7.3 tesztmátrix | — | ✅ (valós készülékek) | gyártó-szórás |

- **CA-telepítés emulátorra** (más, mint fizikai eszközön): user-cert út (ajánlott,
  megegyezik a termék-úttal):
  ```bash
  adb push family-os-ca.crt /sdcard/Download/
  # Beállítások → Biztonság → Titkosítás → Tanúsítvány telepítése → CA-tanúsítvány
  ```
  vagy system-cert író módban (csak dev-diagnosztikához): `adb root; adb remount;`
  a `/system/etc/security/cacerts/` alá (hash-elt névvel). **A termék-út a user-cert**
  (`networkSecurityConfig src="user"`), a smoke ezt validálja.
- **Emulátor → szerver címzés (M7.2/M7-a):** az emulátor a hostot `10.0.2.2`-n éri el
  (host-loopback). Mivel a cert SAN `family-os.local` + LAN-IP-re szól, a smoke-környezet
  vagy (i) a hoston `family-os.local`-t a `10.0.2.2`-re mutató hosts-bejegyzéssel + a
  cert SAN-ban `IP:10.0.2.2`-vel fut, vagy (ii) a smoke-compose egy dedikált,
  `family-os.local` SAN-nal és a szerver LAN-IP-jével generált teszt-CA-t használ. **Döntés:**
  a smoke a (ii) utat használja — a `make android-smoke` a teszt-CA-t az emulátorra telepíti,
  és a szervert a compose belső hálózatán `family-os.local`-ként címzi (részletes recept M7.1-ben).

---

## 5. SignalR a natív úton — a valóság

**BLOKKOLÓ (X3) + SÚLYOS (D1) egyesített feloldás.** A v1.0 terv rossz hubokat célzott.

- A backenden 3 hub létezik, de a fronton **csak a `/hubs/qa-stream`** van bekötve
  (`qa-stream.service.ts`, 07-llm munka). A `NotificationsHub`/`DocumentsHub` **nincs
  fogyasztva** (A2).
- **A WS-transport egyéni cookie-fejléce NEM opció** — a WebView/SignalR-JS nem enged
  egyéni fejlécet a WebSocket-handshake-en. Ezt NE próbáld (napokat vinne el).
- **Döntés (natív transport):** a `qa-stream` kapcsolat **LongPolling/SSE** transportot
  használ natívon (`skipNegotiation: false`), ahol a session-cookie a sima HTTP-fejlécben
  utazik → a CapacitorHttp jar viszi. Ha ez sem áll össze, a `QaStreamService`
  **már ma REST-fallbackre esik** hiba esetén (a kód kommentje szerint) — ez a natív
  fallback, **nem kell újraépíteni**.
- **Értesítések (M5):** mivel a `NotificationsHub` nincs fogyasztva, az M5.1 **nem**
  hub-fogyasztót köt be, hanem egy **előtér-poll-loopot** (`getUnreadCount`, 60s) — ez
  backend-változás-mentes és egyszerű.

**Base-URL ↔ interceptor huzalozás (X5 — SÚLYOS, feloldva).** Az FE **relatív** URL-eket
használ (`/api/...`, `/hubs/qa-stream`, `/healthz`). A `withCredentialsInterceptor`
prefixre kapcsol (`req.url.startsWith('/api/') || startsWith('/healthz')`). Ha a base-URL-t
az interceptor-lánc ELŐTT abszolutizálod, a prefix **nem talál** → a natív úton **csendben
kikapcsol a `withCredentials`** (session elveszik), és a trace-id/error-interceptor kimaradhat.

> **Döntés (huzalozási sorrend):** a base-URL abszolutizálását egy interceptor a **lánc
> VÉGÉN** végzi, hogy a prefix-ellenőrzések relatív URL-en fussanak. A `qa-stream`
> `withUrl('/hubs/qa-stream')` bázisát is a `PlatformService.getApiBaseUrl()` mögé kell
> kötni. Ezt az M1.2/M1.3 rögzíti, és unit-teszt védi (M7.1).

---

## 6. Egységesített függőségi gráf (S1 feloldva)

A v1.0 gráf rejtett függéseket takart: **M1 minden natív mérföldkő előfeltétele** (ott jön
létre az android-projekt + `PlatformService`), és M2 eszközön való működéséhez M3.1 (TLS/CA)
is kell.

```
M0 (spike-ok + döntések) ──► M1 (scaffold + PlatformService)
                               │
        ┌──────────────────────┼───────────────┬───────────────┐
        ▼                       ▼               ▼               ▼
   M2 (auth)              M3 (hálózat/TLS)   M6 (UX)      (M2 után nyílik:)
   függ: M0.3, M1,        függ: M1              függ: M1     M4 (capture) függ: M2
         M3.1 (teszthez)                                     M5 (értesítés) függ: M2
        └───────────────► M7 (teszt) függ: M2–M6 ─────────► M8 (release) függ: mind
```

**A párhuzamosítás CSAK M1 (+ a natív login M2) után nyílik.** Egy külön worktree-ben
induló M4/M5-subagent az M1 scaffold nélkül azonnal elakadna.

| Mérföldkő | Effort | Függés (javított) |
|---|---|---|
| M0 | 1–2 nap | – |
| M1 | 2 nap | M0 |
| M2 | 2–3 nap | M0.3, **M1**, M3.1 (teszteléshez) |
| M3 | 2 nap | M1 |
| M4 | 2–3 nap | M2 (+M1) |
| M5 | 2 nap | M2 (+M1) |
| M6 | 2 nap | M1 |
| M7 | 2 nap | M2–M6 |
| M8 | 1 nap | mind |

**Összesen ~16–19 nap.** Kritikus út: M0 spike-ok → M1 → M2. M3∥M6 M1 után, M4∥M5 M2 után
párhuzamosítható külön worktree-ben.

---

# Mérföldkő-kártyák

Minden kártya önálló subagent-feladat. A `Döntés:` sorok zártak. A blokkoló hiányok
feloldva a lépésekbe építve.

---

## M0 — Döntés és spike-ok (1–2 nap) — MINDEN MÁS ELŐFELTÉTELE

**Ág:** `spike/android-m0` (a spike-kód ELDOBHATÓ — nem merge-minőség). **Modell:** sonnet.

**Olvasd el először:** ADR-0003 · `scripts/init-tls-ca.sh` (CA + SAN generálás) ·
`Infrastructure/DependencyInjection.cs` (cookie: `__Host-family-os-session`, Secure,
SameSite=Lax) · `GoogleTokenValidator` (audience) · `frontend/` dist-struktúra ·
`qa-stream.service.ts` (SignalR-fogyasztó + REST-fallback) · e doksi [1.](#1-architekturális-kötöttségek-amit-a-portnak-tiszteletben-kell-tartania) és [5.](#5-signalr-a-natív-úton--a-valóság) szakasza.

**Sorrend a végrehajtás szerint (nem az M0.1-gyel kezdesz!):**

### M0.1 — Névfeloldás + CA fizikai eszközre (M0-a + M0-c feloldva) · előfeltétel

**Döntés:** M0-ban NINCS mDNS (az csak M3). A névfeloldás egyszerűen:
1. A szervernek **statikus/DHCP-foglalt LAN-IP**-t adj.
2. Az `init-tls-ca.sh`-t úgy futtasd, hogy a cert SAN tartalmazza:
   `DNS:family-os.local, DNS:localhost, IP:127.0.0.1, IP:<statikus-LAN-IP>`
   (jelenleg a script csak `127.0.0.1`-et tesz be — bővítsd a spike erejéig).
3. Az app egyelőre **az IP-re** csatlakozik (`https://<statikus-LAN-IP>`), a SAN-egyezés miatt a TLS zöld.
4. **CA-telepítés (boldog út):** a `.crt`-t másold az eszközre → Beállítások → Biztonság →
   Tanúsítvány telepítése → CA-tanúsítvány (user-cert). `networkSecurityConfig src="user"`
   Android 7+-on ezt olvassa.

✓ **PASS:** `GET https://<ip>/healthz/ready` 200 az app WebView-jából, TLS-hiba nélkül.
✗ **FAIL:** CA/DNS hibakeresés MAX 2 kör, utána jelentés (ne ragadj körben).

### M0.2 — Capacitor hello-world fizikai eszközön

Meglévő Angular buildből Capacitor-héj, az M0.1 IP-alapú URL-lel.
✓ dokumentumlista-oldal betölt az appban (a session még nincs — csak elérés).

### M0-b — Google Cloud Console recept (BLOKKOLÓ, feloldva) · ⛔ a regisztráció emberi (K2)

A Credential Manager úthoz PONTOSAN ez kell:
- A `GetGoogleIdOption`/`GetSignInWithGoogleOption` `setServerClientId(...)`-ja a **web**
  client ID (NEM az Android-kliensé) — csak így lesz az `aud` a meglévő web client ID (A4).
- Az „Android OAuth-kliens SHA-1-gyel" a **csomagnév + aláíró-kulcs** párosításhoz kell
  (nem az audience-hez). Csomagnév: `hu.familyos.app`.
- **Két SHA-1 regisztrálandó:** most a **debug**-keystore-é (`./gradlew signingReport`),
  később (K4) a **release**-é. Enélkül a login rejtélyesen bukik build-típusonként.
- Ha a consent screen „Testing": a teszt-userek e-mailjeit **allowlistázni** kell.
- **Futásidejű web client ID:** a `GET /api/v1/auth/config` már ma szolgáltatja a web
  client ID-t → a natív modul futásidőben onnan kérje el, **ne égesd be**.

### M0.3 — Natív Google Sign-In teljes kör

Credential Manager → idToken (`aud` = web client ID) → `POST /api/v1/auth/login/google`
→ session-cookie a CapacitorHttp jarba → `GET /auth/me` 200.
✓ **PASS:** a teljes kör lefut; a jar tartja a `__Host-family-os-session` cookie-t.
✗ **FAIL:** ha az `aud` nem a web client ID → `InvalidJwtException`. **ÁLLJ MEG — emberi
döntés** (lásd döntési fa). NE következtess „backend-módosítás kell"-re (A4).

### M0.4 — qa-stream SignalR spike (X3/D1 szerint)

**A `/hubs/qa-stream`-et célozd** (NEM a documents/notifications hubot). Transport:
**LongPolling/SSE** (`skipNegotiation:false`), a cookie a HTTP-fejlécben, a jar viszi.
✓ **PASS:** streamelt Q&A-token megérkezik az appban.
✗ **FAIL (nem blokkoló):** rögzítsd az ADR-be, hogy natívon a `QaStreamService`
REST-fallbackje él (best-effort stream — DoD-1). NE mérd a WS-header utat (kivitelezhetetlen).

### M0.5 — ADR-0016 DRAFT (⛔ K1)

A spike-jegyzőkönyvekkel: technológia + session (A opció) + qa-stream transport-eredmény
+ névfeloldás/SAN-döntés + CA-út (`src="user"`) + értesítési lépcső. ADR DRAFT kész → ⛔ emberi elfogadás.

**M0 fallback-döntési fa:**
```
M0.3 login OK?
├─ NEM (audience nem oldható) → ÁLLJ MEG, emberi döntés (a terv a natív loginon áll)
└─ IGEN → M0.4 qa-stream OK?
    ├─ IGEN → A opció teljes (LongPolling/SSE) → ADR-be
    └─ NEM → A opció + qa-stream REST-fallback (már létező) → ADR-be (nem blokkoló)
```
> Megjegyzés: a v1.0 „B opció: remote URL" út elhagyva — az A opció mindkét spike-eredménynél
> működik (a REST-fallback miatt). B-t csak akkor nyisd, ha az M0.3 alapjaiban bukik (jar nem tart sessiont).

---

## M1 — Projekt-alap és build-pipeline (2 nap) — Függ: M0

**Ág:** `feature/android-m1-scaffold` · **Modell:** sonnet.

**Olvasd el először:** `frontend/angular.json` + `package.json` (build-target) · a FE
http-interceptorok (`trace-id`, `http-error`, **`withCredentials`** — figyelem: a v1.0 ezt
kihagyta!) · `qa-stream.service.ts` (`withUrl` bázisa) · `Makefile` · e doksi [4.](#4-fejlesztői-környezet-pinnelt-verziók) és [5.](#5-signalr-a-natív-úton--a-valóság) szakasza.

**Lépések / elfogadás:**
1. **M1.1** `frontend/android/` Capacitor-projekt; `capacitor.config.ts`: appId
   `hu.familyos.app`, `androidScheme: 'https'`; minSdk 29 / target 35 / compile 35;
   a [4.](#4-fejlesztői-környezet-pinnelt-verziók) verziók pinnelve (AGP/Gradle/JDK). ✓ `npx cap run android` működik emulátoron.
2. **M1.2** `PlatformService` (`isNative()`, `getApiBaseUrl()`); a base-URL **futásidejű**,
   nem build-konstans. **Platform-elágazás KIZÁRÓLAG e service mögött** (login, upload,
   back, base-URL — máshol tilos). ✓ web-build viselkedése változatlan (vitest zöld).
3. **M1.3** Base-URL abszolutizálás **a lánc VÉGÉN** (X5-döntés): a prefix-ellenőrzések
   (`withCredentials`, trace-id) relatív URL-en fussanak, majd egy záró interceptor teszi
   abszolúttá a `getApiBaseUrl()`-lel. A `qa-stream` `withUrl` bázisát is ide kösd.
   ✓ natív úton dokumentumlista betölt ÉS a session-cookie megy (`withCredentials` aktív).
4. **M1.4** CI: `make android-apk` — Angular build → `cap sync` → `gradle assembleDebug`
   → **debug-aláírt** APK artifact (M1-a: a release-keystore csak M8.1-ben jön). ✓ CI-ból
   letölthető **debug**-APK. **TILOS** ad-hoc keystore-t a repóba tenni.
5. **M1.5** App-ikon, splash, magyar app-név. ✓ natív megjelenés eszközön.

**Ellenőrzés:** `pnpm test` zöld (a PlatformService + interceptor-lánc unit-tesztje);
`npx cap sync` hibamentes; CI-artifact letölthető.

**Tilos:** FE-funkciók logikai módosítása; backend-változás; release-aláírás.

---

## M2 — Autentikáció (2–3 nap) — Függ: M0.3, M1, M3.1(teszthez)

**Ág:** `feature/android-m2-auth` · **Modell:** sonnet.

**Olvasd el először:** a login-oldal FE-komponense (GIS-gomb) · `GoogleTokenValidator` ·
`GET /api/v1/auth/config` · a 401-interceptor + `RevokedSessionChecker` · `GET /auth/me` ·
M0.3 spike-jegyzőkönyv · e doksi A3/A4 kötöttségei.

**Lépések / elfogadás:**
1. **M2.1** DELIVERY/telepítési doksi: a web client ID (`Auth:GoogleClientId`) ↔ Android-kliens
   viszonya; a natív modul a `GET /auth/config`-ból veszi a web client ID-t (M0-b). ✓ dokumentálva.
   (⛔ a regisztráció emberi — K2.)
2. **M2.2** Kotlin Credential Manager modul + Capacitor-bridge: `GoogleAuth.signIn(): idToken`;
   `setServerClientId(<web client ID>)`. ✓ natív fiókválasztó megjelenik.
3. **M2.3** Login-oldal elágazás `PlatformService`-en: natív → bridge, web → GIS-gomb
   (VÁLTOZATLAN). ✓ mindkét platformon működő login; web-login vitest zöld.
4. **M2.4** Session-életciklus: 401-interceptor a natív úton; logout = cookie-jar ürítés;
   `RevokedSessionChecker` viselkedés (revokált session az appban is kiléptet). ✓ ki/be
   stabil; revokált session → automatikus logout.

**Backend-hatás: NULLA (A4) — és a törékenység rögzítendő.** A NULLA KIZÁRÓLAG akkor áll,
ha a `serverClientId` a **web** client ID. Bármi más `aud` → `InvalidJwtException`, és a
subagent tévesen „backend kell"-re következtethet. Ha ez történik: **ÁLLJ MEG** és
ellenőrizd a `serverClientId`-t, ne a backendet.

**Ellenőrzés:** `pnpm test` zöld (login-elágazás mock); manuális kör emulátoron
(Play-image) + fizikai eszközön.

**Tilos:** backend-módosítás; biometrikus zár/`FLAG_SECURE` (backlogba került — 2. tábla).

---

## M3 — Hálózat: felderítés, TLS, offline (2 nap) — Függ: M1

**Ág:** `feature/android-m3-network` · **Modell:** sonnet.

**Olvasd el először:** `init-tls-ca.sh` (SAN!) · docker-compose nginx-szekció ·
`GET /api/v1/system/heartbeat` + `HeartbeatService` (60s ping, 3 hiba után offline) ·
FE `offline-overlay` · a 09-terv gépnév/avahi szekciója · e doksi 2. tábla (hosztnév/SAN/CA).

**Lépések / elfogadás:**
1. **M3.1** `network_security_config.xml` — PONTOSAN ez (⚠️ `@raw/family_ca` ELHAGYVA, D2):
   ```xml
   <domain-config>
     <domain includeSubdomains="true">family-os.local</domain>
     <trust-anchors>
       <certificates src="user"/>
       <certificates src="system"/>
     </trust-anchors>
   </domain-config>
   ```
   ✓ belső CA-s HTTPS zöld a `src="user"` úton.
2. **M3.2** Compose: avahi/mDNS `_familyos._tcp` a **`family-os.local`** néven
   (⚠️ NEM `.lan` — X4). **Ez a 09-terv birtokában van (X6)** — ha a 09/L hosztnév+avahi
   már bement, azt fogyaszd; ha nem, jelezd a sorrend-függést és ne duplikáld. ✓ NSD megtalálja.
3. **M3.3** Első-indítás varázsló teljes fallback-lánccal (M3-c): mDNS-keresés (NsdManager)
   → találat → **az NSD IP-jére** csatlakozás (a cert SAN tartalmazza az IP-t, M3-b) →
   (mDNS-bukás: AP-izoláció/mesh) → **kézi IP-megadás** → utolsó mentsvár: **QR** a pontos
   URL-lel (a QR IP-alapú URL-t is tud). ✓ friss telefonon ≤ 2 perc a működésig.
4. **M3.4** Webes „Mobil" beállítás-oldal: QR (szerver-URL + CA-letöltés + APK-link).
   ✓ QR-ról végigvihető onboarding (a CA-letöltés is innen — M0-c előrehivatkozás).
5. **M3.5** Azonnali offline-jelzés (M3-d feloldva): a Capacitor **Network plugin**
   `networkStatusChange` eseménye → **azonnal** `isOffline.set(true)` (NEM vár a 3 sikertelen
   pingre, ami ~3 perc késés lenne); visszatéréskor `HeartbeatService.retry()`. Overlay-szöveg
   ADR-0003 szerint: „Otthoni hálózat szükséges." ✓ Wi-Fi-elhagyáskor azonnali jelzés.

**Ellenőrzés:** HTTPS zöld az emulátoron user-CA-val; offline-overlay azonnal vált Wi-Fi
ki/be-kapcsolásra.

**Tilos:** a cert SAN LAN-IP-jét DHCP-változónak hagyni (statikus/foglalt IP kell, M3-b).

---

## M4 — Natív dokumentum-bevitel (2–3 nap) — Függ: M2 (+M1)

**Ág:** `feature/android-m4-capture` · **Modell:** sonnet.

**Olvasd el először:** `POST /api/v1/documents` + `Idempotency-Key` (architecture §11.1,
§8.5) · `DuplicateDocumentChecker` + `Document.Sha256` unique index (domain §1.3, A5) ·
`IdempotencyMiddleware` (IMemoryCache — per-process!) · a FE upload-oldal · Capacitor
Camera/Share plugin doksi · a `Document` MimeType-whitelist (pdf, jpeg, png, heic, txt, docx).

**Lépések / elfogadás:**
1. **M4.1** Kamera-feltöltés: Camera plugin → tömörítés → meglévő upload endpoint
   `Idempotency-Key`-jel. **Döntés (M4-b, tömörítés):** hosszabb él **max 3000 px**, JPEG
   **q=85** (konzervatívabb, mint a v1.0 2500px — az F8 OCR-munka szerint az agresszív
   átméretezés rontja az OCR-t). **HEIC-bemenet:** modern kamerák HEIC-et adnak → **konvertáld
   JPEG-re** feltöltés előtt (a whitelist enged HEIC-et is, de a pipeline-konzisztenciáért JPEG).
   ⚠️ A 3000px/q85 **termék-paraméter, amit az OCR-pipeline-nal validálni kell** — az
   M4.1 záró lépése egy A/B próba (3000px vs eredeti) néhány valós számlán; ha romlik az OCR,
   jelentsd (ne csendben állítsd). ✓ fotó → pipeline elindul.
2. **M4.2** Share-target intent-filter (M4-c): pontos MIME-lista `application/pdf` + `image/*`;
   `SEND` és **`SEND_MULTIPLE`** (több-fájlos megosztás) is → upload-képernyő előtöltve. ✓ bármely
   appból megosztott PDF/kép feltöltődik.
3. **M4.3** Fájlválasztó (SAF) ellenőrzése WebView alatt a meglévő upload-oldalon. ✓ fájlból is megy.
4. **M4.4** Feltöltési sor offline-hoz: sikertelen upload → Preferences-be sorolva, LAN-ra
   érve retry. **Döntés (A5, M4-a):** a **hosszú offline-retry duplikáció elleni védelme a
   szerver-oldali `Sha256`-dedup** (`DuplicateDocumentChecker`) — az `Idempotency-Key` csak
   a **rövid távú** (retry-vihar) védelem, mert az `IMemoryCache` kulcs órák múlva kiürül.
   NE állítsd, hogy az Idempotency-Key önmagában elég a késleltetett sorra. ✓ reptéri módban
   fotózott számla otthon magától, duplikátum nélkül felmegy.

**Ellenőrzés:** kamera-mock → 201 + pipeline indul; ugyanaz a fájl kétszer → egy Document
(Sha256-dedup); offline sor → visszatéréskor felmegy.

**Tilos:** upload-endpoint módosítása; kép-előfeldolgozás az OCR-hez (F8 scope);
a tömörítési paraméter csendes megváltoztatása validáció nélkül.

---

## M5 — Értesítések (2 nap) — Függ: M2 (+M1)

**Ág:** `feature/android-m5-notifications` · **Modell:** sonnet.

**Olvasd el először:** `NotificationFeed` entitás (domain §1.5-változásjegyzék,
database-schema 4.17.1) · `getUnreadCount()` a navbarban (⚠️ egyszer fut init-kor, NINCS
folyamatos poll — X3/M5-a) · `ActionUrl` mező · `GET /api/v1/reminders` · A1/A2 kötöttségek.

**Lépések / elfogadás:**
1. **M5.1** Local Notifications plugin + **előtér-poll-loop** (M5-a döntés): egy explicit
   `getUnreadCount` poll **60 mp-enként** (nem hub-fogyasztó — az A2 miatt nincs mit
   fogyasztani); új értesítésnél rendszer-értesítés (toast helyett). Az intervallum/akku
   kompromisszum termék-döntés: **60s előtérben, háttérben leáll** (App plugin state).
   ✓ új InApp értesítés → rendszer-értesítés.
2. **M5.2** Emlékeztető-tükrözés (M5-b feloldva): a saját user közelgő reminder-ei →
   AlarmManager-előjegyzés. **Döntés:** a `GET /reminders` **csak LAN-on** érhető el
   (ADR-0003) → a sync **opportunista, csak LAN-on** (app-nyitáskor + 6 óránként WorkManager,
   de LAN-hiányban no-op). A „zárt app mellett is szól" **csak az utoljára LAN-on előtöltött**
   reminderekre igaz. **Exact-alarm engedély:** Android 12+-on `SCHEDULE_EXACT_ALARM`/
   `USE_EXACT_ALARM` kell + Android 13/14 futásidejű kérés. ✓ zárt app mellett is szól a
   legutóbb szinkronizált reminder.
3. **M5.3** Értesítés-koppintás → deep link a feed `ActionUrl`-jére (M5-c: ellenőrizd, hogy
   minden `ActionUrl` valós in-app Angular-route). ✓ navigáció helyes.
4. **M5.4** ntfy-integráció NEM készül — backlog-hivatkozás cr260712-05.

**Ellenőrzés:** mock unread → rendszer-értesítés 60s-en belül; exact-alarm engedély kérés
Android 13/14-en; LAN-hiányban a sync no-op (nincs crash).

**Tilos:** FCM bármilyen formában; backend-értesítési logika módosítása; `NotificationsHub`
backend-oldali bekötése (A2 — nem scope).

---

## M6 — Mobil UX-kör (2 nap) — Függ: M1

**Ág:** `feature/android-m6-ux` · **Modell:** sonnet (részek haikura adhatók).

Kiindulás (már JÓ): bottom-nav létezik (`bottom-dashboard`, `bottom-search`… testid-k),
viewport meta rendben, offline-overlay + heartbeat kész (frontend-structure §1.2/§12).

**Olvasd el először:** a bottom-nav komponens · az admin táblázat-nézetek (audit-log, ai-jobs) ·
a lista-akció komponensek (reminder-gombok, doc-card).

**Lépések / elfogadás:**
1. **M6.1** Android back-gomb ↔ Angular Router (App plugin, `PlatformService` mögött);
   gyökér-oldalon dupla-back kilépés. ✓ intuitív navigáció.
2. **M6.2** Safe-area (notch), status-bar szín, billentyűzet-resize. **PASS-kritérium
   (M6-a feloldva):** jegyzőkönyv-sablon + konkrét ellenőrzőlista (safe-area px mérve,
   nincs tartalom a notch alatt, billentyűzet nem takar input mezőt), 2 eszközön. ✓ jegyzőkönyv kitöltve.
3. **M6.3** Táblázatos admin-nézetek: görgethető konténer VAGY kártya-nézet mobilon.
   ✓ nincs vízszintes oldal-scroll (mérve).
4. **M6.4** Touch-célok **≥ 48dp** a lista-akciókon (mérve, nem szemre). ✓ ellenőrzőlista + javítások.

**Ellenőrzés:** vizuális jegyzőkönyv 2 eszközön az ellenőrzőlistával; nincs horizontális scroll.

**Tilos:** desktop-nézetek átformálása; design-rendszer csere.

---

## M7 — Tesztelés és minőségkapuk (2 nap + folyamatos) — Függ: M2–M6

**Ág:** `test/android-m7` · **Modell:** sonnet.

**Olvasd el először:** a `PlatformService` + interceptor-lánc · `docs/qa/ui-test-scenarios.md`
§2 · `backlog.md` „Playwright @smoke — 8/54" tétel · ADR-0018 (test-login Production-tiltás) ·
e doksi [4.](#4-fejlesztői-környezet-pinnelt-verziók) emulátor-szekció.

**Lépések / elfogadás:**
1. **M7.1** Platform-elágazások unit-tesztje (`PlatformService` mock) + **az X5
   interceptor-sorrend regressziós tesztje** (natív base-URL mellett a `withCredentials`
   AKTÍV marad) vitestben; a Playwright-készlet a web-rétegé marad. ✓ `pnpm test` zöld.
2. **M7.2** Maestro smoke-flow emulátoron — **teljes környezeti recept (M7-a feloldva):**
   - `ASPNETCORE_ENVIRONMENT=Development` (a `test-login` Productionben feltétel nélkül 404 — ADR-0018),
   - `ALLOWED_EMAILS` + `BOOTSTRAP_ADMIN_EMAIL` a teszt-userre állítva,
   - **Google Play Services** emulátor-image,
   - a smoke-compose teszt-CA-t generál `family-os.local` SAN-nal + a szerver belső IP-jével,
     és az emulátorra telepíti (user-cert, `adb push` + Beállítások, [4. szakasz](#4-fejlesztői-környezet-pinnelt-verziók)),
   - az emulátor a szervert `family-os.local`-ként éri el a compose-hálón.
   - Flow: `test-login` → dokumentumlista → kamera-mock-upload → reminder-értesítés.
   - Mivel a `FLAG_SECURE`/biometrikus zár **backlogba került** (2. tábla), nincs
     screenshot-ütközés — ha valaki mégis bekötné, a smoke ott ne screenshotoljon.
   ✓ `make android-smoke` zöld a CI-ban.
3. **M7.3** Kézi tesztmátrix: **2 gyártó × 2 Android-verzió (10/14) × CA-út.**
   **Alapértelmezett készülékek** (⛔ a felhasználó erősítse meg a valós eszközparkot — az
   egyetlen fennmaradó termék-input): pl. Samsung (One UI, Android 14) + Xiaomi/Pixel
   (Android 10/11). Ha a család más eszközöket használ, azok lépnek be. ✓ jegyzőkönyv a `docs/qa/` alá.
4. **M7.4** `docs/qa/ui-test-scenarios.md` Android-szakasz. **A konfliktus MÁR fennáll
   (M7-c):** a `backlog.md` szerint a Playwright @smoke **8/54 tesztje bukik** (elavult
   locatorok), és az ADR-0018 szerint a §2 (test-login) frissítendő. Tehát **előbb tisztázd**
   a meglévő §2 + a 8 elavult locator állapotát (hivatkozva a backlog tételre), és csak utána
   told be az Android-szakaszt. Ha ezek még nyitottak, jelentsd és ne told be. ✓ Android-szakasz
   csak tiszta §2 fölé kerül.

**Ellenőrzés:** `pnpm test` zöld; `make android-smoke` zöld; tesztmátrix-jegyzőkönyv kitöltve.

---

## M8 — Kiadás és üzemeltetés (1 nap) — Függ: mind

**Ág:** `feature/android-m8-release` · **Modell:** sonnet.
**⛔ EMBERI KAPUK:** K3 (release-keystore + CI-secret) · K4 (release SHA-1 a Cloud Console-ban).

**Olvasd el először:** `GET /api/v1/system/version` (`Program.cs`, `RequireAuthenticated`,
válasz `{version, commit}` — **MÁR LÉTEZIK ÉS TESZTELT**, `SystemVersionTests`) · nginx
`/downloads` (09-terv birtokában) · `docs/DELIVERY.md`.

**Lépések / elfogadás:**
1. **M8.1** Keystore-kezelési doksi (hol él, ki fér hozzá, rotáció); CI-secret hivatkozás.
   ✓ dokumentálva (K3, titok a repóba SOHA). **Közvetlenül utána (K4):** a release-keystore
   SHA-1 (`./gradlew signingReport`) regisztrálása az Android OAuth-kliensben — enélkül a
   release-login bukik (M8-b). Rögzítsd K4-et a DELIVERY-ben mint negyedik emberi kapu.
2. **M8.2** nginx `/downloads/` + APK-publikálás CI-ból. **A `/downloads` a 09-terv
   birtokában (X6)** — ha a 09/L1 disztribúció megvan, azt fogyaszd; ne duplikáld. ✓ QR-ról telepíthető.
3. **M8.3** App-oldali verzió-banner. **Az előfeltétel MÁR TELJESÜLT (M8-a):** a
   `GET /api/v1/system/version` már él (auth kell, válasz `{version, commit}`, a verzió az
   assembly informational versionből). **Csak fogyaszd, ne implementáld újra.** ✓ frissítés-jelzés működik.
4. **M8.4** `docs/DELIVERY.md` + telepítési útmutató: CA-telepítés képekkel (user-cert út),
   párosítás (mDNS/IP/QR fallback-lánc M3.3 szerint), a 4 emberi kapu. ✓ családtag-teszt:
   külső segítség nélküli telepítés a **release-aláírt** APK-val.

**Ellenőrzés:** `helm`/`compose` érintés esetén a megfelelő lint zöld; a release-APK-n a
natív login fizikai eszközön igazolva (K4 után).

---

## Definition of Done (javított)

- [ ] **ADR-0016 elfogadva** (⛔ K1).
- [ ] **Négy emberi kapu** végigvíve: K1 (ADR), K2 (debug SHA-1), K3 (release-keystore),
      **K4 (release SHA-1)** — dokumentálva a DELIVERY-ben.
- [ ] **Aláírt, CI-ból származó RELEASE-APK**, QR-os telepítési út, verzió-jelzés
      (a meglévő `system/version`-ből).
- [ ] **A natív Google-login a release-aláírt APK-n, fizikai eszközön igazolva** (DoD-2 —
      a debug ≠ release SHA-1 miatt nem elég a debug-login).
- [ ] Login → feltöltés (kamera + megosztás, Sha256-dedup) → keresés/Q&A →
      reminder-értesítés flow eszközön demózva.
- [ ] **Keresés/Q&A: a nem-streamelt REST-fallback az elfogadási minimum** (DoD-1); a
      streamelt qa-stream natívon **best-effort** (LongPolling/SSE) — a stream hiánya nem kudarc.
- [ ] LAN-elhagyás/visszatérés **azonnal** kezelt (Network plugin → offline-overlay,
      ADR-0003 üzenettel), nem a ~3 perces heartbeat-késéssel.
- [ ] Maestro-smoke zöld a teljes környezeti recepttel; tesztmátrix kitöltve (megerősített eszközökön).
- [ ] `family-os.local` kanonikus hosztnév végig konzisztens (cert SAN + networkSecurityConfig
      + avahi + 09-terv); a cert SAN a **LAN-IP-t is** tartalmazza.
- [ ] DELIVERY.md + qa-doksik frissítve; **web-regresszió nulla** (Playwright + vitest zöld);
      az X5 interceptor-sorrend regressziós teszt zöld.

---

## Függelék — a review-rések feloldásának térképe

| Rés (hianyossagok.md) | Súly | Hol oldódik fel ebben a doksiban |
|---|---|---|
| X1 toolchain | BLOKKOLÓ | [4. szakasz](#4-fejlesztői-környezet-pinnelt-verziók) (pinnelt verziók) |
| X2 emulátor | SÚLYOS | [4. szakasz](#4-fejlesztői-környezet-pinnelt-verziók) (emulátor-mátrix) |
| X3 SignalR-drift | BLOKKOLÓ | [5. szakasz](#5-signalr-a-natív-úton--a-valóság), M0.4, M5.1 |
| X4 `.lan` vs `.local` | BLOKKOLÓ | 2. tábla (kanonikus hosztnév = `family-os.local`) |
| X5 URL-újraírás vs interceptor | SÚLYOS | [5. szakasz](#5-signalr-a-natív-úton--a-valóság) + M1.3 + M7.1 |
| X6 08↔09 koordináció | KÖZEPES | 2. tábla + M3.2/M8.2 (09 birtokol, 08 fogyaszt) |
| D1 WS-cookie kivitelezhetetlen | SÚLYOS | [5. szakasz](#5-signalr-a-natív-úton--a-valóság) (LongPolling/SSE) |
| D2 beégetett CA | SÚLYOS | 2. tábla + M3.1 (`@raw` elhagyva, csak `src="user"`) |
| M0-a névfeloldás | BLOKKOLÓ | M0.1 (statikus IP + SAN) |
| M0-b Cloud Console | BLOKKOLÓ | M0-b recept + K2 |
| M0-c CA-telepítés | KÖZEPES | M0.1 (user-cert recept) |
| M1-a keystore vs assembleRelease | BLOKKOLÓ | M1.4 (`assembleDebug`) |
| M1-b SHA-1 regisztráció | BLOKKOLÓ | M0-b + K2/K4 |
| M2-b FLAG_SECURE scope | KÖZEPES | 2. tábla (backlogba) |
| M2-c M2 rejtett függése | SÚLYOS | [6. szakasz](#6-egységesített-függőségi-gráf-s1-feloldva) (gráf) |
| M3-a `@raw` provenance | BLOKKOLÓ | M3.1 (elhagyva) |
| M3-b NSD-IP vs SAN | BLOKKOLÓ | 2. tábla (SAN + IP) + M3.3 |
| M3-c mDNS-fallback | SÚLYOS | M3.3 (teljes fallback-lánc) |
| M3-d azonnali offline | KÖZEPES | M3.5 (Network plugin) |
| M4-a idempotency-ablak | KÖZEPES | M4.4 (Sha256-dedup, A5) |
| M4-b 2500px/HEIC | KÖZEPES | M4.1 (3000px/q85 + HEIC→JPEG + OCR-validáció) |
| M4-c share MIME | KISEBB | M4.2 (MIME + SEND_MULTIPLE) |
| M5-a nincs FE-fogyasztó | SÚLYOS | M5.1 (előtér-poll-loop) |
| M5-b WorkManager csak LAN + exact-alarm | SÚLYOS | M5.2 |
| M5-c ActionUrl | KISEBB | M5.3 |
| M6-a szubjektív PASS | KISEBB | M6.2/M6.4 (mért ellenőrzőlista) |
| M7-a Maestro-környezet | BLOKKOLÓ | M7.2 (teljes recept) |
| M7-b eszközmátrix | ⛔ döntés | M7.3 (alap + emberi megerősítés) |
| M7-c TD5 konfliktus | KÖZEPES | M7.4 (előbb §2 tisztázás) |
| M8-a system/version kész | KISEBB | M8.3 (csak fogyaszd) |
| M8-b release SHA-1 (4. kapu) | BLOKKOLÓ | 3. szakasz K4 + M8.1 |
| M8-c /downloads átfedés | KÖZEPES | M8.2 (09 birtokol) |
| DoD-1 Q&A best-effort | KÖZEPES | DoD |
| DoD-2 release-login | SÚLYOS | DoD + M8.1 K4 |
</content>
</invoke>
