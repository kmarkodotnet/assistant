# Eszközös próba — M0 spike-ok fizikai Android-telefonon

> Négy ellenőrzés, egy ülésben (~30 perc). Előfeltétel: a Family OS stack fut az
> otthoni szerveren (Docker Compose), a telefon ugyanazon a Wi-Fi-n van, és a K2
> Google-regisztráció megtörtént (a 3. próbához). Töltsd ki a végén a jegyzőkönyvet,
> és küldd vissza — az ADR-0016 "Spike-eredmények" szakaszába kerül.

## 0. Előkészület a szerveren (5 perc)

1. **Fix LAN-IP.** Nézd meg a szerver címét (`ipconfig` / `ip a`), pl. `192.168.1.50`,
   és a routerben foglald le DHCP-ben, hogy ne változzon.
2. **Tanúsítvány a LAN-IP-vel.** A repó gyökerében:
   ```bash
   LAN_IP=192.168.1.50 ./scripts/init-tls-ca.sh family-os.local
   docker compose up -d --force-recreate web
   ```
   Ettől a szerver-cert SAN-ja tartalmazza a `family-os.local`, `localhost`,
   `127.0.0.1` és a `192.168.1.50` bejegyzést. A **CA** fájl: `docker/nginx/certs/ca.crt`.
3. **Allowlist.** A `.env`-ben az `ALLOWED_EMAILS` tartalmazza azt a Google-fiókot,
   amivel a telefonon bejelentkezel; `docker compose up -d api` után él.
4. **Ellenőrzés a szerveren:** `curl -k https://192.168.1.50/healthz/ready` → `200`.

## 1. APK letöltése és telepítése (5 perc)

1. GitHub → *Actions* → *Android (debug APK)* → a legutóbbi zöld futás →
   *Artifacts* → `app-debug` (zip). Csomagold ki, az `app-debug.apk`-t másold a
   telefonra (USB, Drive, vagy a szerverről letöltve).
2. Telefonon: *Beállítások → Biztonság → Ismeretlen alkalmazások telepítése* →
   engedélyezd a fájlkezelőnek/böngészőnek, majd nyisd meg az APK-t → Telepítés.
3. Ha a Play Protect figyelmeztet: *Telepítés mindenképp* (debug-aláírás, nem áruházi).

## 2. CA telepítése a telefonra (M0.1 része)

1. Másold a `ca.crt` fájlt a telefonra.
2. *Beállítások → Biztonság és adatvédelem → További beállítások → Titkosítás és
   hitelesítő adatok → Tanúsítvány telepítése → **CA-tanúsítvány*** → figyelmeztetés
   elfogadása → válaszd ki a `ca.crt`-t. (Gyártónként kicsit eltér; keress rá a
   Beállításokban a "tanúsítvány" szóra.)
3. Ellenőrzés: *Megbízható hitelesítő adatok → Felhasználó* fülön látszik a
   "Family OS Internal CA".
4. **Böngészős gyorsteszt:** Chrome-ban `https://192.168.1.50/healthz/ready` →
   `Healthy` szöveg, **lakat ikon, TLS-figyelmeztetés nélkül.** Ha figyelmeztet,
   a SAN-ban nincs benne az IP, vagy a CA nem települt (lásd 0.2 és 2.2).

## 3. A négy spike

### M0.1 — Névfeloldás + TLS az appból
- Nyisd meg a Family OS appot → első indításkor **"Szerver címe"** képernyő (M3 kártya,
  kész) → írd át az előtöltött `https://family-os.local` mezőt erre: `https://192.168.1.50`
  → **"Kapcsolat ellenőrzése"** (✓ zöld pipa várt) → **"Mentés"**.
  (Opcionális: a "Keresés a hálózaton" gomb mDNS-sel megpróbálja automatikusan kitölteni a
  mezőt — ha az otthoni router AP-izolált/mesh, ez várhatóan nem talál semmit, ez NEM hiba,
  add meg kézzel az IP-t.)
- ✓ PASS: a "Kapcsolat ellenőrzése" zöld pipát ad, Mentés után az app betölti a
  bejelentkező oldalt (Family OS logó, "Bejelentkezés a Family OS-be"), nincs
  TLS-hibaüzenet.
- ✗ FAIL: a "Kapcsolat ellenőrzése" hibát ad — a pontos üzenet (TLS-hiba / nem elérhető /
  nem Family OS szerver) jelzi az irányt (CA hiányzik / rossz IP / SAN-probléma). "Nem
  biztonságos kapcsolat" / üres fehér képernyő Mentés UTÁN → CA vagy SAN probléma.
  Max 2 kör hibakeresés, utána írd le a jegyzőkönyvbe, mit láttál (a képernyőn mutatott
  pontos hibaszöveget is).

### M0.2 — Capacitor hello-world (tartalom betölt)
- Az előző képernyő egyben ez is: a webes felület natív burokban fut.
- ✓ PASS: a bejelentkező oldal gombjai reagálnak, a telefon *Vissza* gombja nem
  dobja ki az appot azonnal (M3 kártya: a gyökéren háttérbe küld —
  `App.minimizeApp()` —, almenükben/oldalakon egy lépést visszalép).

### M0.3 — Natív Google-bejelentkezés teljes kör (K2 után)
- Koppints a *Bejelentkezés Google-fiókkal* gombra → a rendszer fiókválasztója
  jelenik meg (nem böngésző-lap) → válaszd a fiókot.
- ✓ PASS: az app az irányítópultra lép, a fejlécben a neved látszik; a szerver
  logjában (`docker compose logs api | grep -i login`) egy sikeres Login audit sor.
- ✗ FAIL-típusok (írd le, melyik — az app konkrét magyar üzenetet ad, lásd
  docs/android/README.md "1/c. M2" hibatáblázata):
  - **"A megadott e-mail cím nincs az engedélyezési listán."** (app-üzenet,
    backend 403) → a fiók nincs a consent screen teszt-userei között (K2 7.
    lépés) VAGY nincs az `ALLOWED_EMAILS`-ben.
  - **"A szerver nem fogadta el a bejelentkezést. Ellenőrizd a Google Console
    web kliens-ID-t."** (app-üzenet, backend 401) → nézd a szerver logot:
    `InvalidJwtException`/`audience` → **ÁLLJ MEG**, ez tervezési/Console-
    konfigurációs döntést igényel, NEM backend-javítást és NEM a plugin hibája
    (A4).
  - **"Nincs Google-fiók beállítva ezen az eszközön…"** → az eszközön nincs
    Google-fiók, vagy a felhasználó a fiókválasztóban elutasította a kérést.
  - **"Ez az eszköz nem támogatja a Google-bejelentkezést…"** → emulátoron:
    nem Google Play Services image fut; fizikai eszközön: elavult Play
    szolgáltatások.
  - Fiókválasztó meg sem jelenik (semmilyen üzenet nélkül) → a SHA-1 vagy a
    csomagnév nem egyezik a Console-ban regisztrálttal (K2).
  - A fiókválasztó bezárása (megszakítás) → ez SZÁNDÉKOSAN csendes, nincs
    hibaüzenet — próbáld újra a gombbal.
- **Session-teszt:** zárd be az appot teljesen, nyisd újra → ✓ ha bejelentkezve
  maradsz (a natív cookie-jar tartja a 30 napos sessiont).

### M0.4 — Streamelt kérdés-válasz (qa-stream)
- *Keresés* → írj be egy kérdést a saját dokumentumaidra (kell hozzá, hogy az
  Ollama fusson a GPU-s gépen) → *Küldés*.
- ✓ PASS (stream): a válasz **szavanként/darabonként** épül fel.
- ✓ PASS (fallback): a válasz egyben, 5–60 mp után jelenik meg — ez is elfogadott
  (REST-fallback, DoD-1), csak jegyezd fel, hogy nem streamelt.
- ✗ FAIL: egyáltalán nincs válasz / hibaüzenet → írd le a pontos szöveget és a
  szerver log releváns sorát.

## F. Értesítések (M5 próba, ~10 perc)

Előfeltétel: bejelentkezve vagy, az app előtérben fut.

1. **Új értesítés 60 mp-en belül.** A szerveren váltsd ki egy új
   feed-bejegyzés keletkezését (pl. futtasd le a napi összefoglalót, vagy
   várd meg a következő automatikus futást), MIALATT az app nyitva van és
   előtérben. Android 13+ eszközön az ELSŐ ilyen alkalommal egy
   engedély-kérő dialógus jelenik meg ("Family OS szeretne értesítéseket
   küldeni") — engedélyezd.
   - ✓ PASS: legfeljebb ~60 másodpercen belül megjelenik egy rendszer-
     értesítés "Family OS" csatorna-névvel, a feed-elem címével.
   - Ha elutasítod az engedélyt: a badge (navbar harang-ikon piros száma)
     ettől még frissül, csak rendszer-értesítés nem jön — ez a várt
     viselkedés, NEM hiba. Az app nem kérdez rá újra minden pollnál.
2. **Háttérbe/előtérbe váltás.** Küldd háttérbe az appot (Home gomb) → várj
   legalább 2 percet → hozz létre újra egy feed-bejegyzést → hozd vissza az
   appot előtérbe.
   - ✓ PASS: az előtérbe kerülés UTÁN azonnal (nem kell újabb 60 mp-et
     várni) megjön/frissül az értesítés.
3. **Zárt app + ütemezett emlékeztető.** Hozz létre (vagy nézd meg, van-e
   már) egy a következő pár percben/órában esedékes emlékeztetőt
   (Feladatok/Határidők oldal → emlékeztető hozzáadása). Nyisd meg egyszer
   az appot LAN-on (hogy a tükrözés lefusson), utána **zárd be teljesen**
   az appot (ne csak háttérbe — swipe-old ki a legutóbbi alkalmazások
   közül).
   - ✓ PASS: a beállított időpontban az emlékeztető megszólal/megjelenik
     rendszer-értesítésként, ANNAK ELLENÉRE, hogy az app be van zárva.
   - Android 12+ eszközön előtte ellenőrizd: *Beállítások (Family OS app) →
     Személyes beállítások* alján van egy "Pontos idejű
     emlékeztető-értesítések" blokk — ha az állapot "nincs engedélyezve",
     nyomd meg az "Engedély megadása" gombot, és a megnyíló rendszer-
     képernyőn engedélyezd a Family OS-nek a "Pontos riasztásokat". Enélkül
     az értesítés később is megjöhet, csak nem a pontos másodpercben (ez a
     dokumentált, elfogadott natív fallback, nem hiba).
   - Ha otthoni LAN nem volt elérhető az app utolsó megnyitásakor, az
     emlékeztető-tükrözés NEM futott le — ez a dokumentált, opportunista
     korlát (lásd docs/android/README.md M5.2 szakasza), NEM FAIL.
4. **Koppintás → helyes oldal.** Koppints az 1. vagy 3. pontban kapott
   rendszer-értesítésre.
   - ✓ PASS: az app megnyílik/előtérbe kerül, és a megfelelő oldalra navigál
     (napi összefoglaló → irányítópult; heti észrevétel → keresés; feladat/
     határidő-emlékeztető → **lásd figyelmeztetés alább**).
   - ⚠️ **Ismert korlát:** a feladat/határidő-emlékeztető értesítésének
     koppintása JELENLEG a kezdőlapra (irányítópult) navigál, NEM a konkrét
     feladatra/határidőre — a backend `ActionUrl`-je (`/tasks/{id}`,
     `/deadlines/{id}`) nem létező Angular-route-ra mutat (lásd
     docs/android/README.md M5.3 szakasza). Ez elvárt, dokumentált
     viselkedés ebben a körben, NEM a próba FAIL-je — csak jegyezd fel,
     hogy ténylegesen a kezdőlapra navigált-e (és nem pl. összeomlott).
## E. Fotó és megosztás (M4 — natív dokumentum-bevitel)

> Előfeltétel: az M0.3 natív bejelentkezés sikeres volt ezen az eszközön (a
> feltöltéshez bejelentkezett session kell).

### E.1 — Kamera-feltöltés

1. *Dokumentumok → Feltöltés* → koppints a **"📷 Fotózás"** gombra (csak
   natívon jelenik meg — ha weben nyitod meg ugyanezt az oldalt, a gomb
   hiányzik, ez a VÁRT viselkedés).
2. Fényképezz le egy papír-dokumentumot (pl. egy számlát).
3. ✓ PASS: a fotó megjelenik a feltöltési listában, néhány másodpercen belül
   **"Kész"** állapotba kerül; a *Dokumentumok* listában megjelenik az új
   tétel `foto-ÉÉÉÉHHNN-óóppmm.jpg` néven.
4. ✗ FAIL: ha a kamera-gomb nem jelenik meg → ellenőrizd, hogy natívon vagy-e
   (nem a böngészőben nyitottad-e meg a szerver URL-jét). Ha a fotózás után
   hibaüzenet jön → írd le a pontos szöveget.

### E.2 — Ugyanaz a fotó kétszer (Sha256-dedup)

1. Fényképezd le ÚJRA pontosan ugyanazt a dokumentumot (vagy válaszd ki
   fájlválasztóval ugyanazt a képfájlt, amit E.1-ben már feltöltöttél).
2. ✓ PASS: a második feltöltésnél a tétel **"Már létezik"** jelzést kap, és
   egy link a meglévő dokumentumra mutat (NEM jön létre új `Document`).
3. Ez a szerver-oldali `Sha256`-dedup (`DuplicateDocumentChecker`) — a
   kliens csak megjeleníti a 409-választ, nem ő dönt.

### E.3 — Megosztás más appból (share-target)

1. Nyiss meg egy PDF-et vagy képet egy MÁSIK appban (pl. Fájlok, Galéria,
   e-mail melléklet).
2. Koppints a *Megosztás* ikonra → a listában keresd a **"Family OS"**-t →
   válaszd ki. (Ha több fájlt is ki tudsz jelölni a forrás-appban, próbáld
   meg több fájllal is — `SEND_MULTIPLE`.)
3. ✓ PASS: a Family OS app előtérbe kerül, a Feltöltés oldalon megjelenik egy
   **"Megosztott fájlok várnak feltöltésre"** panel a fájlnév(ek)kel, és
   "Feltöltés"/"Elvetés" gombbal. A feltöltés NEM indul el automatikusan —
   koppints a **"Feltöltés"**-re a megerősítéshez.
4. ✗ FAIL: ha a Family OS nem jelenik meg a megosztási listában → ellenőrizd,
   hogy a fájl típusa PDF vagy kép-e (más MIME-típusra a share-target nem
   regisztrált). Ha megjelenik, de koppintás után üres/hibás képernyő jön →
   írd le a pontos hibát és a megosztott fájl típusát/méretét.
5. **Appon belüli megosztás is:** ismételd meg úgy, hogy a Family OS már
   NYITVA van a háttérben (ne zárd be) — ✓ PASS, ha ugyanúgy megjelenik a
   panel (ez az `onNewIntent` ágat teszteli, nem csak a hidegindítást).

### E.4 — Offline feltöltési sor

1. Kapcsold **repülő üzemmódra** a telefont (vagy lépj ki az otthoni Wi-Fi-ről).
2. Fényképezz le egy dokumentumot (E.1 lépései).
3. ✓ PASS: a tétel **"Sorba állítva (offline)"** jelzést kap (NEM hiba-piros),
   és egy **"1 feltöltés vár (offline)"** sáv jelenik meg az oldal tetején.
4. Kapcsold vissza a Wi-Fi-t/hálózatot.
5. ✓ PASS: néhány másodpercen belül a tétel automatikusan eltűnik a sorból,
   és megjelenik a *Dokumentumok* listában (sikeres utólagos feltöltés) —
   nincs szükség az oldal újranyitására vagy kézi gombnyomásra.
6. **Törlés a sorból:** ismételd meg az 1–3. lépést, majd a sorban lévő
   tételen koppints a **"Törlés"**-re — ✓ PASS, ha a tétel eltűnik ÉS
   hálózat-visszatéréskor NEM próbálja újra feltölteni.

## 4. Jegyzőkönyv (másold ki, töltsd ki, küldd vissza)

```
Eszköz:            gyártó / típus / Android-verzió:
APK:               Actions run # (vagy dátum):
Szerver:           LAN-IP:                    cert SAN tartalmazza az IP-t: igen / nem
CA telepítve:      igen / nem   (Megbízható → Felhasználó fülön látszik: igen / nem)
Chrome https-teszt: lakat OK / figyelmeztetés (szöveg: ...)

M0.1 TLS az appból:        PASS / FAIL   megjegyzés:
M0.2 Tartalom betölt:      PASS / FAIL   megjegyzés:
M0.3 Google-bejelentkezés: PASS / FAIL   hibatípus (ha FAIL): allowlist(403) / audience(401) / no_credentials / unsupported / nincs fiókválasztó / egyéb:
     újraindítás után bejelentkezve marad: igen / nem
M0.4 Q&A:                  PASS stream / PASS fallback / FAIL   megjegyzés:

F.1 Új értesítés 60mp-en belül: PASS / FAIL   engedély megadva: igen / nem
F.2 Háttér→előtér azonnali poll: PASS / FAIL
F.3 Zárt app + ütemezett emlékeztető: PASS / FAIL   exact-alarm engedélyezve: igen / nem
F.4 Koppintás → helyes oldal (dashboard/search): PASS / FAIL   crash: igen / nem
E.1 Kamera-feltöltés:       PASS / FAIL   megjegyzés:
E.2 Sha256-dedup:           PASS / FAIL   megjegyzés:
E.3 Share-target (SEND):    PASS / FAIL   megjegyzés:
    több-fájlos (SEND_MULTIPLE): PASS / FAIL / nem próbáltam
    appon belüli (onNewIntent):  PASS / FAIL
E.4 Offline feltöltési sor: PASS / FAIL   megjegyzés:
    törlés a sorból:             PASS / FAIL

Egyéb észrevétel (UX, lassúság, hibás megjelenés):
```

## Mi történik az eredménnyel

- Minden PASS → az M2 (bejelentkezés véglegesítése) és M3 (hálózat, offline) indul.
- M0.3 audience-FAIL → tervezési döntés (B opció: remote URL), külön ADR-módosítás.
- M0.4 fallback → az ADR-0016 rögzíti, hogy natívon a REST-fallback a hivatalos út.
