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
  trust-anchor a `family-os.local` domainre (nincs beégetett CA).
- `scripts/init-tls-ca.sh` SAN-bővítés: a generált cert SAN-ja mindig
  tartalmazza a `family-os.local` ÉS `family-os.lan` neveket, `localhost`-ot,
  `127.0.0.1`-et, és opcionálisan (`LAN_IP` env) a szerver LAN-IP-jét.

**Mi NEM készült el / nem M1-scope:** natív Google Sign-In (M2),
kamera-feltöltés (M4), értesítések (M5) — ezek külön mérföldkő-kártyák, külön
worktree-ben. (A hálózat-felderítés/"Szerver címe" beállító oldal az M3
kártyán elkészült, lásd lent.)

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

## 2. Lokális build — SDK/eszköz NÉLKÜL (amit egy fejlesztő gép mindig tud)

```bash
cd frontend
npm ci --legacy-peer-deps
npm test                 # vitest — PlatformService, base-url interceptor, "Szerver címe"
                          # képernyő (native-setup.service, native-setup/native-only guard,
                          # first-run-wizard), back-button.service, heartbeat.service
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
| **K2** | M0.3 előtt | Google Cloud Console — Android OAuth-kliens regisztrálása `hu.familyos.app` csomagnévvel + a debug-keystore SHA-1-gyel (`./gradlew signingReport`).  **Útmutató: [K2-google-console.md](K2-google-console.md), debug SHA-1 benne.** | ⛔ nem indult (M2 scope) |
| **K3** | M8.1 | Release-keystore létrehozása + CI-secretbe töltése. **Keystore-t SOHA ne tegyél repóba.** | ⛔ nem indult (M8 scope) |
| **K4** | M8.1 után | A release-keystore SHA-1-jének regisztrálása ugyanabban az OAuth-kliensben (különben a release-build logina rejtélyesen bukik). | ⛔ nem indult (M8 scope) |

## 6. Mi marad eszközre az M0-ból

> Lépésről lépésre próba-útmutató és jegyzőkönyv: [eszkozos-proba.md](eszkozos-proba.md).

Az M0.1–M0.4 spike-ok (névfeloldás+CA fizikai eszközön, Capacitor
hello-world, natív Google Sign-In, qa-stream SignalR-spike) **fizikai Android-
eszközt és embert igényelnek** — ezeket ez a kártya nem tudta elvégezni. Az
ADR-0016 "Spike-eredmények" szakasza tartalmazza a kitöltendő jegyzőkönyv-
sablont; ennek kitöltése után léphet az ADR Elfogadva státuszba (K1).
