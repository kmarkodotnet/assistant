# Mobil UX-ellenőrzőlista — M6.2 safe-area, billentyűzet, státuszsor

> M6.2 (08-android-port-terv-full.md, M6-a feloldás): a "szubjektív PASS" helyett
> **mért** ellenőrzőlista, 2 fizikai eszközön. Az `env(safe-area-inset-*)` paddingok
> a shellen (fejléc: `navbar.component.ts`, alsó navigáció: `bottom-nav.component.ts`),
> a `viewport-fit=cover` (`index.html`) és a natív státuszsor-szín (`StatusBarService`)
> ekkor kész, de csak emulátoron/fizikai eszközön ellenőrizhető ténylegesen, hogy a
> notch/kijelző-kivágás alatt NINCS tartalom, és a billentyűzet nem takarja a bevitel
> mezőt. Töltsd ki **két** eltérő gyártó/kijelző-kivágású eszközön.

## Előfeltétel

- Friss APK (`make android-apk` vagy CI-artifact) telepítve a két teszteszközre.
- Bejelentkezve, a dashboard/shell nézet látszik (nem a login/setup képernyő).
- Chrome DevTools remote debug (`chrome://inspect`) opcionálisan bekapcsolva a
  WebView DOM-vizsgálathoz, ha egy mérés bizonytalan.

## 1. Safe-area — fejléc (status bar alatt)

1. Tartsd a telefont **álló** tájolásban. Nézd meg, hogy a fejléc ("Family OS" felirat,
   kereső, csengő-ikon) teljes magasságában **a kijelző-kivágás/notch ALATT** kezdődik-e
   — semmilyen szöveg/ikon ne lógjon a kamera-kivágás/státuszsor mögé.
2. Mérd meg (DevTools → Elements → a `<header>` elem → Computed → `padding-top`) a
   ténylegesen alkalmazott `padding-top` értéket. Ez az `env(safe-area-inset-top)`
   futásidejű értéke — jegyezd fel px-ben.
3. Forgasd **fekvő** tájolásba (ha az app engedi a forgatást; ha nem, hagyd ki ezt a
   lépést és jelöld "N/A"-nak). Nézd meg, hogy a fejléc bal/jobb szélén (ahol a
   kijelző-kivágás oldalra kerülhet) nincs-e levágott tartalom.

## 2. Safe-area — alsó navigáció (gesztus-sáv/rendszer-navigáció felett)

1. Nézd meg, hogy az alsó navigáció (5 ikon: Áttekintő, Keresés, Javaslatok,
   Emlékeztetők, Dokumentumok) **teljes egészében a gesztus-sáv/rendszer-navigációs
   sáv FÖLÖTT** van — egyik ikon/felirat se takarja a rendszer-sáv, és a rendszer-sáv
   se takarja az ikonokat.
2. Mérd meg a `<nav>` elem Computed `padding-bottom` értékét (DevTools) — ez a
   `max(0.5rem, env(safe-area-inset-bottom))` kiértékelt eredménye. Jegyezd fel px-ben.
3. 2-ujjas gesztus-navigáció ESETÉN: húzd fel a gesztus-sávot (app-váltó előnézet) —
   ellenőrizd, hogy visszatéréskor az alsó navigáció pozíciója nem "ugrik".

## 3. Billentyűzet nem takar bemeneti mezőt

Teszteld MINDHÁROM helyen (eltérő pozíció a képernyőn):

1. **Navbar keresés** (`data-testid="navbar-search"`, a fejlécben, felül) — koppints
   bele, nyisd meg a billentyűzetet.
2. **Feljegyzés létrehozása** (`data-testid="notes-create-btn"` → cím mező, a
   dialógus közepén) — koppints a cím mezőbe.
3. **Feljegyzés tartalom** (`textarea`, a dialógus alján) — koppints bele, görgess
   ha kell.

Mindhárom esetben:
- ✓ PASS: a mező **látható marad** a billentyűzet felett (az oldal felgördül vagy a
  elrendezés összenyomódik — `adjustResize` viselkedés), a kurzor/gépelt szöveg nem
  tűnik el a billentyűzet mögött.
- ✗ FAIL: a mező a billentyűzet MÖGÉ kerül, vagy az elrendezés nem változik a
  billentyűzet megjelenésekor. **Ha FAIL, első lépésként ellenőrizd, hogy az
  `AndroidManifest.xml`-ben az adott Activity-n szerepel-e
  `android:windowSoftInputMode="adjustResize"`** — ez NEM ebben a kártyában (M6) készül
  (tiltott fájl: `frontend/android/**`), hanem az AndroidManifest/Kotlin-oldali
  munkának a felelőssége. Ha hiányzik, ez a valószínű ok — jelezd a jegyzőkönyvben,
  NE próbáld CSS-ből megoldani.

## 4. Státuszsor színe a témához igazodik

1. Világos rendszer-témában: a státuszsor háttere **fehér** (`#ffffff`), az
   óra/akkumulátor-ikonok **sötétek** (olvashatók).
2. Váltsd sötét rendszer-témára (*Beállítások → Kijelző → Sötét téma*), majd nyisd meg
   újra az appot (vagy állítsd előtérbe): a státuszsor háttere **sötét** (`#111827`),
   az óra/akkumulátor-ikonok **világosak**.
3. ✗ FAIL, ha a státuszsor fekete marad világos témában (vagy fordítva), VAGY ha az
   ikonok nem olvashatók a háttér felett (alacsony kontraszt).

## 5. Táblázatos admin-nézetek (M6.3, kereszt-ellenőrzés, ha van admin-jogod)

1. Nyisd meg `/admin/audit-log`-ot **<640px széles** nézetben (a telefon normál
   portré-szélessége ált. ennél keskenyebb). ✓ PASS: kártyák listája látszik
   (dátum/esemény/felhasználó/entitás soronként), NEM egy vízszintesen görgethető
   táblázat.
2. Próbálj **vízszintesen** húzni az OLDALON (ne egy elemen belül) — ✓ PASS: az oldal
   NEM mozdul oldalra.
3. Forgasd fekvőbe (ha ≥640px szélesség adódik) — ✓ PASS: visszavált a táblázatos
   nézetre, oszlopfejlécekkel.

## 6. Érintési célok (M6.4, szúrópróba)

1. Nyisd meg a *Feladatok* oldalt, keress egy "Jóváhagy"/"Elutasít" gombpárt
   (`data-testid="task-approve"`/`task-reject"`) egy keskeny kártyán. Koppints a gomb
   **szélére** (nem a közepére) — ✓ PASS: a koppintás így is találatot ad (a láthatatlan
   `tap-target` pszeudo-elem miatt a találati terület nagyobb, mint a látható gomb).
2. Ugyanez az alsó navigáció ikonjaival: koppints az ikon és a felirat közötti résbe —
   ✓ PASS: a koppintás a megfelelő fület nyitja meg.

## Jegyzőkönyv (másold ki, töltsd ki eszközönként, küldd vissza)

```
Eszköz #1:          gyártó / típus / Android-verzió / kijelző-kivágás típusa (notch/lyuk/nincs):
APK:                build-azonosító vagy dátum:

1. Safe-area fejléc    padding-top mérve: ___ px   tartalom a kivágás alatt kezdődik: igen/nem
2. Safe-area alsó nav  padding-bottom mérve: ___ px   nincs átfedés rendszer-sávval: igen/nem
3. Billentyűzet        navbar-search: PASS/FAIL   notes-create cím: PASS/FAIL   notes textarea: PASS/FAIL
                       (FAIL esetén: AndroidManifest adjustResize jelen van-e, ha tudható: igen/nem/nem ellenőrizhető)
4. Státuszsor szín     világos téma: PASS/FAIL   sötét téma: PASS/FAIL
5. Admin-táblázat      <640px kártyanézet: PASS/FAIL   nincs oldal-scroll: PASS/FAIL   ≥640px táblázat visszaáll: PASS/FAIL
6. Érintési célok      task-approve szél-koppintás: PASS/FAIL   bottom-nav rés-koppintás: PASS/FAIL

Egyéb észrevétel:

---

Eszköz #2:          gyártó / típus / Android-verzió / kijelző-kivágás típusa (notch/lyuk/nincs):
APK:                build-azonosító vagy dátum:

1. Safe-area fejléc    padding-top mérve: ___ px   tartalom a kivágás alatt kezdődik: igen/nem
2. Safe-area alsó nav  padding-bottom mérve: ___ px   nincs átfedés rendszer-sávval: igen/nem
3. Billentyűzet        navbar-search: PASS/FAIL   notes-create cím: PASS/FAIL   notes textarea: PASS/FAIL
                       (FAIL esetén: AndroidManifest adjustResize jelen van-e, ha tudható: igen/nem/nem ellenőrizhető)
4. Státuszsor szín     világos téma: PASS/FAIL   sötét téma: PASS/FAIL
5. Admin-táblázat      <640px kártyanézet: PASS/FAIL   nincs oldal-scroll: PASS/FAIL   ≥640px táblázat visszaáll: PASS/FAIL
6. Érintési célok      task-approve szél-koppintás: PASS/FAIL   bottom-nav rés-koppintás: PASS/FAIL

Egyéb észrevétel:
```

## Mi történik az eredménnyel

- Minden PASS → az M6 lezárható, a DoD-be bekerül a két jegyzőkönyv.
- 3. pont FAIL + az AndroidManifest-ben hiányzik az `adjustResize` → ezt NEM ez a kártya
  javítja (tiltott fájl), hanem az AndroidManifest/Kotlin-oldali munka feladata — a
  jegyzőkönyvet add tovább annak a subagentnek/fejlesztőnek.
- 1–2. pont FAIL (safe-area nem méretezhető helyesen) → ellenőrizd, hogy a
  `capacitor.config.ts`-ben esetleg `overlaysWebView: false` van-e állítva valahol más
  kártya által (ez kikapcsolná az edge-to-edge módot, és az `env()` insetek 0-t
  adnának) — ezt a fájlt ez a kártya nem módosíthatja, csak jelentheti.
