# Android eszköz-tesztmátrix (M7.3)

> Státusz: SABLON — kitöltetlen. Kapcsolódó:
> [08-android-port-terv-full.md](../fable_review_sonnet_implement/08-android-port-terv-full.md)
> M7 kártya, [eszkozos-proba.md](../android/eszkozos-proba.md),
> [ui-test-scenarios.md §9.3](ui-test-scenarios.md).

## Cél

**2 gyártó × 2 Android-verzió × CA-út** kombináció kézi ellenőrzése fizikai
eszközön — a tényleges eszközpark a termék egyetlen fennmaradó, ⛔ **a
felhasználó inputját igénylő** paramétere (08-terv M7.2 kártya "Alapértelmezett
készülékek" megjegyzése). Ez a fájl a mátrix **sablonja** — a család tényleges
készülékeivel töltendő ki, nem helyettesíti az `eszkozos-proba.md` részletes
próba-lépéseit (ez a dokumentum csak az ÖSSZESÍTETT PASS/FAIL mátrixot és a
gyártó-specifikus eltéréseket rögzíti, az egyes próbák lépésről-lépésre
leírása az `eszkozos-proba.md`-ben van).

## Alapértelmezett javasolt készülékpár (⛔ megerősítésre vár)

Ha a család nem ad más eszközt, ez a két alapértelmezett kombináció fedi le a
leginkább eltérő gyártói módosítású Android-réteget (One UI vs. "tiszta"
AOSP-közeli):

| # | Gyártó / modell | Android-verzió | One UI / egyéb skin | Megjegyzés |
|---|---|---|---|---|
| 1 | Samsung (pl. Galaxy A-/S-sorozat) | Android 14 | One UI 6.x | agresszív háttérkorlátozás (Beállítások → Akkumulátor → "Korlátlan" szükséges a pontos emlékeztetőkhöz) |
| 2 | Xiaomi VAGY Google Pixel | Android 10 vagy 11 | MIUI (ha Xiaomi) / AOSP-közeli (ha Pixel) | Xiaomi esetén "Autostart" engedély kell a háttér-pollhoz/alarmokhoz; Pixel esetén nincs ilyen extra lépés |

**Döntés (⛔ a felhasználó erősítse meg):** ha a családban más eszközök
vannak használatban (pl. OnePlus, Huawei/HarmonyOS, Motorola, régebbi/újabb
Android-verzió), **azok lépnek be** e táblázat helyére — a lényeg a **2
gyártó × 2 verzió** lefedettség, nem konkrétan ez a két márka.

## CA-telepítési útvonalak (a mátrix 3. dimenziója)

| Út | Leírás | Mikor releváns |
|---|---|---|
| **user-cert** | `Beállítások → Biztonság → Tanúsítvány telepítése → CA-tanúsítvány` (lásd `eszkozos-proba.md` 2. szakasz) — ez a **termék-út**, amit minden valós családi telepítés használ | minden eszközön, elsődleges próba |
| **QR-alapú kitöltés** | a "Szerver címe" képernyő QR-beolvasó ága (`server-setup-goto-qr`) tölti ki a szerver-URL mezőt, a CA-telepítés attól függetlenül MÉG user-cert úton történik — ez csak a mező-kitöltést gyorsítja, nem külön CA-útvonal | opcionális kényelmi ellenőrzés, nem kötelező kombináció |

> A rendszer-cert (`/system/etc/security/cacerts/`, `adb root`) út **kizárólag
> CI-emulátoron** használt (lásd `android-smoke.yml` — nem automatizálható
> megbízhatóan UI-val, és root nélkül fizikai, nem-rootolt eszközön amúgy sem
> elérhető) — a fizikai eszköz-mátrixban NEM szerepel, mert egy valós családi
> telefont senki nem rootol a CA telepítéséhez.

## A mátrix (töltsd ki minden cella PASS/FAIL/N.A. + dátum + megjegyzés)

| Gyártó / Android-verzió | CA-telepítés (user-cert) | M0.1 TLS | M0.2 betöltés | M0.3 Google-login | M0.4 Q&A | E (fotó/megosztás/offline) | F (értesítések/emlékeztetők) |
|---|---|---|---|---|---|---|---|
| Samsung — Android 14 | | | | | | | |
| Samsung — Android 10/11 | | | | | | | |
| Xiaomi/Pixel — Android 14 | | | | | | | |
| Xiaomi/Pixel — Android 10/11 | | | | | | | |

Minden cellában a megfelelő `eszkozos-proba.md` 4. szakasz szerinti
jegyzőkönyv PASS/FAIL összegzése várt (pl. `PASS` / `FAIL — audience(401)` /
`PASS fallback (nem streamelt)`), a teljes, részletes jegyzőkönyvet a próbát
végző család tagja csatolja mellékletként (a 4 db kitöltött
`eszkozos-proba.md` jegyzőkönyv-blokk).

## Gyártó-specifikus megfigyelések (kitöltendő próba közben)

- **Samsung / One UI:** `Beállítások → Akkumulátor → Alkalmazás akkumulátor-
  használata → Family OS → Korlátlan` nélkül a háttér-poll (M5.1, 60 mp) és a
  zárt app + ütemezett emlékeztető (F.3) szabálytalanul késhet/kimaradhat —
  ez NEM app-hiba, dokumentált gyártói korlát (lásd `docs/android/README.md`
  M5 szakasza).
- **Xiaomi / MIUI:** a "Autostart" engedély (`Biztonság → Engedélyek →
  Autostart`) nélkül hasonló tünet várható, mint Samsungnál — jegyezd fel, ha
  enélkül is működött (eltérő MIUI-verziók eltérően szigorúak).
- **Pixel / "tiszta" Android:** viszonyítási alap — itt a natív
  `AlarmManager`/`WorkManager`-viselkedés a dokumentált, AOSP-szerinti, extra
  gyártói engedély nélkül.

## Mi NEM ennek a sablonnak a feladata

- A próbák lépésről-lépésre leírása — az `eszkozos-proba.md`-ben van.
- Az emulátoros CI-smoke hatóköre (A+B) — lásd `ui-test-scenarios.md` §9.2.
- A kitöltés ütemezése/felelőse — a felhasználó döntése, amint az eszközpark
  megerősítésre kerül.
