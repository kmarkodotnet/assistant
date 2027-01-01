# UI tesztelési forgatókönyvek — Family OS

> Státusz: DRAFT v0.1 · Dátum: 2026-07-02 · Nyelv: magyar
> Kapcsolódó: [mvp-backlog.md](../mvp-backlog.md), [frontend-structure.md](../frontend-structure.md),
> [architecture.md](../architecture.md)
> Implementáció: [frontend/e2e/](../../frontend/e2e/) (Playwright)

## 1. Cél és hatókör

Ez a dokumentum a Family OS frontendjének automatizált UI-tesztelési
forgatókönyveit gyűjti össze, epiconként (A–M, lásd `mvp-backlog.md`),
Given/When/Then formában. Célja kettős:

1. **QA-referencia** — minden user-flow-hoz explicit elfogadási forgatókönyv,
   függetlenül attól, hogy van-e hozzá jelenleg futtatható teszt.
2. **Playwright-forrás** — a "Golden path" jelölésű forgatókönyvek konkrét
   `.spec.ts` fájlokká lettek alakítva a `frontend/e2e/` alatt (lásd 7. szakasz).

Minden forgatókönyv tartalmazza az **automatizáltsági státuszát**:

| Jelölés | Jelentés |
|---|---|
| ✅ | Van hozzá futó Playwright teszt (`frontend/e2e/...`) |
| 📋 | Dokumentálva, de még nincs implementálva (nincs `data-testid` és/vagy backend-fixture kell hozzá) |
| 🚫 | **Nem tesztelhető** — a UI-feature még nincs megépítve (lásd 3. szakasz) |

## 2. Tesztstratégia és rétegek

A frontend jelenleg HttpOnly session-cookie-s Google OAuth-ot használ
(`A3` story), ami böngészőben futó Playwright-tesztből nem hívható valódi
Google-fiók nélkül. Ezért két réteget különböztetünk meg:

1. **UI-réteg (ez a dokumentum + `frontend/e2e/`)** — a böngésző és az Angular
   alkalmazás közötti viselkedést teszteli. A backend hívásokat
   `page.route()`-tal **mockoljuk** (rögzített JSON válaszok), így a tesztek
   gyorsak, determinisztikusak, és nem igényelnek futó Postgres/Ollama/API
   konténert. A `@smoke` cimkés részhalmaza fut CI-ban minden PR-en (lásd
   7. szakasz és `.github/workflows/ci.yml` `playwright-smoke` job-ja —
   03-doksik-vs-tesztek TD5 kártya).
2. **Full-stack E2E-réteg — megvalósult ÉS CI-ba kötve (`full_tests/`)** — a
   teljes `docker-compose` stack ellen fut (valós API, valós DB, valós
   migrációk). A böngészőben futó Playwright-teszt a
   `POST /api/v1/auth/test-login` végponttal szerez valódi session-cookie-t
   Google OAuth nélkül (`full_tests/global-setup.ts`). A végpont csak akkor él
   EGYÁLTALÁN, ha MIND a három feltétel teljesül (**ADR-0018**, 2026-12-28-i
   kiegészítés — a 01-es doksi T3 kártya hozta létre, a CRITICAL review-finding
   után szigorítva):
   - `IWebHostEnvironment.IsDevelopment()` igaz — **nem csak** "nem Production"
     (egy Staging is 404-et kap);
   - explicit **opt-in**: `Auth:TestLogin:Enabled`/`TEST_LOGIN_ENABLED=true`
     (alapértelmezett `false`, Developmentben is);
   - helyes `X-Test-Login-Secret` fejléc, ami konstans idejű összehasonlítással
     egyezik a ≥32 karakteres `Auth:TestLogin:Secret`/`TEST_LOGIN_SECRET`-tel.

   Emellett ugyanaz az allowlist-ellenőrzés fut, mint a valódi Google-loginnál,
   Admin role közvetlenül nem kérhető, és egy meglévő Admin fiókra csak a
   konfigurált `Auth:BootstrapAdmin` e-mail esetén sikerül a belépés (minden más
   esetben 403). Bármelyik feltétel hiánya → 404, megkülönböztethetetlenül a nem
   létező végponttól. Ez a réteg a `.github/workflows/ci.yml`
   `playwright-fullstack` job-jában fut minden PR-en (a CI generálja a
   `TEST_LOGIN_SECRET`-et és állítja `TEST_LOGIN_ENABLED=true`-ra,
   `ASPNETCORE_ENVIRONMENT=Development`-re) — **nem** backlog-tétel, a korábbi
   "nincs CI-ba kötve" állapot lezárult.

A jelen dokumentum és a hozzá tartozó `frontend/e2e/` spec-ek kizárólag az
**1. (UI, mockolt) réteget** fedik le; a 2. (full-stack) réteg forgatókönyveit
a `full_tests/specs/` tartalmazza (külön dokumentálva a CI `playwright-fullstack`
lépésben, nem ismételve ebben a fájlban).

## 3. Implementációs állapot — mit lehet ma tesztelni

A frontend forráskód alapján (2026-07-02):

| Terület | Route | FE státusz |
|---|---|---|
| Auth / login | `/login` | ✅ kész |
| Dashboard | `/` | ✅ kész |
| Dokumentumok (lista, upload, részletek, szöveg-szerkesztés) | `/documents*` | ✅ kész |
| Családtagok (admin) | `/family` | ✅ kész |
| Emlékeztetők | `/reminders` | ✅ kész |
| AI javaslatok jóváhagyása | `/suggestions` | ✅ kész |
| Jegyzetek | `/notes` | ✅ kész |
| Témák (admin) | `/topics` | ✅ kész |
| Beállítások — Személyes | `/settings/preferences` | ✅ kész |
| Beállítások — Integrációk (Gmail) | `/settings/integrations` | ✅ kész |
| Beállítások — AI providerek | `/settings/ai-providers` | ✅ kész |
| Beállítások — Mentések | `/settings/backup` | ✅ kész |
| Admin — Audit log | `/admin/audit` | ✅ kész |
| Admin — AI jobs | `/admin/jobs` | ✅ kész |
| Admin — Biztonsági események | `/admin/security-events` | ✅ kész |
| **Feladatok** | `/tasks` | ✅ kész — spec-elt (`e2e/tasks/tasks-flow.spec.ts`) |
| **Határidők** | `/deadlines` | ✅ kész — spec-elt (`e2e/deadlines/deadlines-flow.spec.ts`) |
| **Kereső / Q&A** | `/search` | ✅ kész — spec-elt (`e2e/search/search-flow.spec.ts`) |
| **Értesítések / napi összefoglaló** | `/notifications` | ✅ kész — spec-elt (`e2e/notifications/notifications-flow.spec.ts`) |
| Dokumentum-részletek AI-összefoglaló/tag-blokk | `/documents/:id` "Áttekintés"/"Címkék" tab | 🚫 placeholder szöveg, nincs valós adat (C3 D-/I-függő rész) |

`tasks.page.ts`, `deadlines.page.ts`, `search.page.ts` a korábbi
"`common.comingSoon`" stub-ok helyett mára teljes, spec-elt oldalak — a 6.
szakasz E és F epicje ennek megfelelően frissült. **✅ Lezárva (2026-12-28):**
a TD5 kártya CI-ba kötésekor derült "Playwright @smoke — 8/54 teszt bukik"
tesztadósság (`docs/backlog.md`, Playwright strict-mode `getByText(...)`
locator-ütközés) a `test(e2e): elavult UI-lokatorok javitasa, stabil
data-testid-k, BUG-14 javitas` commit-tal javítva — a pontosabb
`getByRole(...)`/stabil `data-testid` lokátorokkal mind a mockolt
(`frontend/e2e/`) `@smoke`, mind a full-stack (`full_tests/`) réteg zöld.
Dokumentum-részletek AI-összefoglaló/tag-blokk marad 🚫 placeholder.

### 3.1 UC-lefedési tábla (`product-vision.md` use case-ei)

A táblázat a tényleges spec-tartalom ellenőrzése alapján készült (nem a
kártya feltételezéseiből másolva) — két eltérés is kiderült a
03-doksik-vs-tesztek TD5 kártya feltételezéséhez képest: UC-05 és UC-06
ténylegesen **nem** automatizált, csak a hozzá tartozó oldal létezik.

| UC | Leírás | Lefedettség |
|---|---|---|
| UC-01 | Dokumentum feltöltés és automatikus feldolgozás | ✅ `e2e/documents/documents-flow.spec.ts` |
| UC-02 | Természetes nyelvű kérdés a családi adatokra | ✅ `e2e/search/search-flow.spec.ts` (UI-mechanika; a válasz AI-minősége nem UI-réteg tesztfelelősség) |
| UC-03 | Garancia/szerződés gyors megtalálása | 🚫 közvetett — a warranty facet-PATCH 501-stub (7.10. szakasz), explicit spec backlogon |
| UC-04 | Közelgő határidők dashboardja | ✅ `e2e/deadlines/deadlines-flow.spec.ts` + `e2e/dashboard/dashboard-flow.spec.ts` |
| UC-05 | Manuális jegyzet rögzítése és kereshetővé tétele | 🟡 részleges — a golden path (QA-H1-01..03) dokumentált, de nem spec-elt (lásd `docs/backlog.md` E2E-automatizálási adósság); a Child jogosultsági eset (QA-H1-04) automatizálva: `e2e/notes/notes-security.spec.ts` |
| UC-06 | Feladat családtaghoz rendelése | 📋 **nincs automatizálva** — `tasks-flow.spec.ts` létezik, de a mockja szándékosan üres family-member listával fut; hozzárendelés-specifikus forgatókönyv nincs |
| UC-07 | Egészségügyi rekord rögzítése | 🚫 feature 501-stub (`medical-record` PATCH), nem tesztelhető |
| UC-08 | Gmail-ből származó értesítés befogadása | 🚫 feature-függő, a 04-es doksi (Gmail CR-ek) állapotához kötve |

## 4. Szerepkörök és teszt-identitások

A `CurrentUserDto.role` három érték egyike: `Admin`, `Adult`, `Child`.
A mockolt tesztekhez három fixture-identitást használunk
(`frontend/e2e/fixtures/users.ts`):

| Fixture | Szerepkör | Hozzáférés |
|---|---|---|
| `adminUser` | `Admin` | Minden route, beleértve `/family`, `/admin/*` |
| `adultUser` | `Adult` | Minden route **kivéve** `/family`, `/admin/*` (roleGuard 403-szerű elutasítás) |
| `childUser` | `Child` | Ugyanaz mint Adult, de a jegyzet/dokumentum szerkesztő gombok rejtve (`isAdult()` guard a template-ekben) |

## 5. Szelektor-leltár (data-testid)

A meglévő `data-testid` attribútumok listája (forrás: `frontend/src/app`
grep, 2026-07-02) — ez a forrása a spec-ekben használt szelektoroknak:

**Layout / globális:** `navbar-bell`, `navbar-bell-badge`, `navbar-logout`,
`bottom-dashboard`, `bottom-search`, `bottom-suggestions`, `bottom-reminders`,
`bottom-documents`, `offline-overlay`, `offline-retry`, `offline-logout`,
`toast-message`, `toast-dismiss`, `confirm-dialog-overlay`, `confirm-cancel`,
`confirm-ok`, `suggestion-approve-all`, `suggestion-reject-all`.

**Auth:** `login-google-btn`.

**Dokumentumok:** `documents-upload-btn`, `documents-dropzone`,
`documents-file-input`, `doc-card-{id}` (dinamikus), `doc-card-title`,
`doc-card-delete`, `upload-done-btn`, `detail-title`,
`detail-tab-overview` / `detail-tab-text` / `detail-tab-tags`,
`detail-text-editor`, `detail-text-edit`, `detail-text-save`.

**Családtagok:** `family-add-btn`, `family-form-dialog`,
`family-form-displayName`, `family-form-fullName`, `family-form-relation`,
`family-form-birthDate`, `family-form-cancel`, `family-form-save`,
`family-card-name`, `family-card-edit`, `family-card-delete`.

**Emlékeztetők:** `reminder-acknowledge`, `reminder-snooze`, `reminder-skip`.

**Beállítások:** `settings-tab-preferences`, `settings-tab-system`,
`settings-tab-integrations`, `settings-tab-ai-providers`,
`settings-tab-backup`, `prefs-email-enabled`, `prefs-quiet-start`,
`prefs-quiet-end`, `prefs-save`.

**Hiányzó (📋 jelölésű forgatókönyvekhez javasolt pótlás):** Notes, Topics,
Suggestions, Dashboard, Admin (`audit-log`, `ai-jobs`, `security-events`) és
Settings-Integrations/AI-providers/Backup oldalak jelenleg **nem**
rendelkeznek `data-testid`-vel — ott a forgatókönyvek szöveg/role alapú
Playwright-lokátorra (`getByRole`, `getByText`) támaszkodnak, ami törékenyebb.
Javaslat: ha ezen oldalak stabilizálódnak, kapjanak `data-testid`-t a
`feature-elem-akció` konvenció szerint (lásd meglévő minták fent).

## 6. Forgatókönyvek epiconként

### Epic A — Alapok és infrastruktúra

**QA-A3-01 — Bejelentkezési oldal megjelenik `@smoke` ✅**
- **Given** a felhasználó nincs bejelentkezve
- **When** megnyitja a `/login` oldalt
- **Then** látja a "Bejelentkezés a Family OS-be" feliratot és a Google
  bejelentkezés gombot (`login-google-btn`)
- Automatizálva: `frontend/e2e/smoke/auth-flow.spec.ts`

**QA-A3-02 — Nem bejelentkezett felhasználó átirányítása `@smoke` ✅**
- **Given** nincs érvényes session
- **When** megnyitja a `/` (dashboard) route-ot
- **Then** a router `/login`-ra irányít, `returnUrl` query paraméterrel
- Automatizálva: `frontend/e2e/smoke/auth-flow.spec.ts`

**QA-A3-03 — Bejelentkezett felhasználó nem látja a login oldalt 📋**
- **Given** a `GET /api/v1/auth/me` mockolt válasza egy érvényes `Admin` felhasználó
- **When** megnyitja a `/login` oldalt közvetlenül
- **Then** a shell (navbar + sidebar) jelenik meg dashboard tartalommal
  (a jelenlegi routing ezt nem tiltja explicit — ellenőrizendő, hogy nem
  duplikált UI-t renderel-e; ha igen, backlog-issue nyitandó)

**QA-A3-04 — Kijelentkezés `@smoke` ✅**
- **Given** be van jelentkezve (`adminUser` fixture)
- **When** a navbar `navbar-logout` gombjára kattint
- **Then** a `POST /api/v1/auth/logout` meghívódik, és a router `/login`-ra navigál
- Automatizálva: `frontend/e2e/smoke/auth-flow.spec.ts`

**QA-A4-01 — Globális hiba toast megjelenik 📋**
- **Given** be van jelentkezve, és egy API hívás `application/problem+json`
  400-at ad vissza magyar `detail` mezővel
- **When** a hibás művelet lefut (pl. dokumentum-törlés hálózati hibával mockolva)
- **Then** a `toast-message` testid alatt megjelenik a magyar hibaszöveg, és
  `toast-dismiss`-re eltűnik

**QA-A5-01 — Offline állapot overlay 📋**
- **Given** be van jelentkezve
- **When** a böngésző offline állapotba kerül (`page.context().setOffline(true)`)
- **Then** megjelenik az `offline-overlay`, `offline-retry` gombbal

### Epic B — Családtag- és felhasználó-kezelés

**QA-B1-01 — Családtag létrehozása admin által (Golden path) `@smoke` ✅**
- **Given** `adminUser` be van jelentkezve, üres családtag-lista van mockolva
- **When** a `/family` oldalon a `family-add-btn`-re kattint, kitölti a
  `family-form-displayName` és `family-form-relation` mezőket, majd
  `family-form-save`-re kattint
- **Then** a `POST /api/v1/family-members` meghívódik a helyes payloaddal, a
  dialógus bezáródik, és az új tag megjelenik a listában
- Automatizálva: `frontend/e2e/family/family-flow.spec.ts`

**QA-B1-02 — Kötelező mező validáció 📋**
- **Given** a családtag-form nyitva van
- **When** a `displayName` mezőt üresen hagyja és blur-öl
- **Then** megjelenik "A megjelenítési név kötelező." hibaüzenet, és a
  `family-form-save` gomb `disabled`

**QA-B1-03 — Családtag szerkesztése ✅**
- **Given** legalább egy családtag van a listában
- **When** a `family-card-edit`-re kattint, módosítja a nevet, majd mentés
- **Then** a `PATCH /api/v1/family-members/{id}` meghívódik, a lista frissül
- Automatizálva: `frontend/e2e/family/family-flow.spec.ts`

**QA-B1-04 — Családtag törlése megerősítéssel ✅**
- **Given** legalább egy családtag van a listában
- **When** a `family-card-delete`-re kattint, majd a megerősítő dialógusban
  `confirm-ok`-ra kattint
- **Then** a `DELETE /api/v1/family-members/{id}` meghívódik, a tag eltűnik
  a listából, és sikeres toast jelenik meg
- Automatizálva: `frontend/e2e/family/family-flow.spec.ts`

**QA-B1-05 — RBAC: Adult nem érheti el a `/family`-t (Golden path) `@smoke` ✅**
- **Given** `adultUser` (nem admin) be van jelentkezve
- **When** megpróbálja megnyitni a `/family` URL-t közvetlenül
- **Then** a `roleGuard` visszairányít a `/`-ra, és megjelenik a "Nincs
  jogosultságod ehhez az oldalhoz." hibaüzenet
- Automatizálva: `frontend/e2e/rbac/role-guard.spec.ts`

**QA-B3-01 — Saját preferenciák mentése (Golden path) `@smoke` ✅**
- **Given** be van jelentkezve, a `/settings/preferences` oldalon van
- **When** bejelöli a `prefs-email-enabled` checkboxot, beállítja a
  `prefs-quiet-start`/`prefs-quiet-end` mezőket `22:00`/`07:00`-ra, majd
  `prefs-save`-re kattint
- **Then** a `PATCH /api/v1/auth/me/preferences` meghívódik a helyes
  payloaddal, és "Beállítások mentve." toast jelenik meg
- Automatizálva: `frontend/e2e/settings/preferences-flow.spec.ts`

### Epic C — Dokumentum-kezelés

**QA-C1-01 — Dokumentum feltöltése (Golden path) `@smoke` ✅**
- **Given** be van jelentkezve, a `/documents/upload` oldalon van
- **When** egy fájlt kiválaszt a `documents-file-input` inputon keresztül
- **Then** a feltöltési kártyán "Feltöltés..." majd "Kész" badge jelenik meg,
  és a `upload-done-btn` gombra kattintva visszairányít a `/documents`-re
- Automatizálva: `frontend/e2e/documents/documents-flow.spec.ts`

**QA-C1-02 — Duplikátum-figyelmeztetés 📋**
- **Given** a mockolt upload válasz 409-et ad `existingId`-vel
- **When** ugyanazt a fájlt tölti fel másodszor
- **Then** "Ez a fájl már létezik." üzenet jelenik meg, "Megnyitom a
  meglévőt →" linkkel

**QA-C1-03 — Nem támogatott fájltípus elutasítása 📋**
- **Given** a mockolt upload válasz 415-öt ad
- **When** egy `.exe` fájlt próbál feltölteni
- **Then** hiba badge és magyar hibaüzenet jelenik meg a kártyán

**QA-C2-01 — Dokumentumlista üres állapota ✅**
- **Given** a `GET /api/v1/documents` mockolt válasza üres tömb
- **When** megnyitja a `/documents` oldalt
- **Then** az "Nincsenek dokumentumok" empty-state jelenik meg
- Automatizálva: `frontend/e2e/documents/documents-flow.spec.ts`

**QA-C2-02 — Dokumentumlista tételekkel (Golden path) `@smoke` ✅**
- **Given** a mockolt lista 2 dokumentumot tartalmaz különböző
  `processingStatus` értékekkel
- **When** megnyitja a `/documents` oldalt
- **Then** mindkét dokumentum-kártya látszik a megfelelő státusz-badge-dzsel
- Automatizálva: `frontend/e2e/documents/documents-flow.spec.ts`

**QA-C2-03 — Dokumentum törlése megerősítéssel ✅**
- **Given** legalább egy dokumentum van a listában
- **When** a `doc-card-delete`-re kattint, majd `confirm-ok`-ra
- **Then** a `DELETE /api/v1/documents/{id}` meghívódik, a kártya eltűnik
- Automatizálva: `frontend/e2e/documents/documents-flow.spec.ts`

**QA-C3-01 — Dokumentum részletek — tab-váltás ✅**
- **Given** egy dokumentum részletei mockolva vannak
- **When** megnyitja a `/documents/{id}` oldalt, majd a `detail-tab-text`
  tabra kattint
- **Then** a `detail-title` látszik, és a Szöveg tab a jelenlegi
  implementáció szerint mindig az "A szöveg kinyerése folyamatban van."
  üzenetet mutatja (lásd `QA-C4-BUG` lentebb)
- Automatizálva: `frontend/e2e/documents/documents-flow.spec.ts`

**QA-C4-BUG — 🐞 Hiba: a kinyert szöveg soha nem tölthető be/szerkeszthető — ✅ JAVÍTVA (2026-07-02)**

> **Feloldás:** a `document-detail.page.ts` a Szöveg tab aktiválásakor
> (`selectTab('text')`) automatikusan betölti a szöveget (`loadText()`);
> 404 esetén marad a „folyamatban van" üzenet. A `QA-C4-01`
> (szöveg-megtekintés + szerkesztés golden path) forgatókönyv így már
> megírható 📋. Az eredeti hibaleírás referenciaként alább.
- **Megfigyelés:** `document-detail.page.ts` Szöveg tab template-je:
  `docText()` csak akkor jelenik meg (és csak akkor van "Szerkesztem" gomb),
  ha `docText()` már nem `null` — de az egyetlen hely, ami `docText`-et
  feltölti, a `startEditText()`, amit épp az a "Szerkesztem" gomb hív meg,
  ami csak akkor látszik, ha `docText()` már nem `null`. Ez egy önmagát
  kizáró feltétel: **nincs belépési pont**, a felhasználó soha nem juthat
  el a szöveg megtekintéséhez vagy szerkesztéséhez (`C3` "kinyert szöveg"
  és `C4` "szöveg-kézikorrekció" AC-k nem teljesülnek a UI-n, annak
  ellenére, hogy a backend endpointok és a `detail-text-editor`/
  `detail-text-save` markup megvan).
- **Javasolt javítás:** egy explicit "Szöveg betöltése" gomb vagy
  `ngOnInit`/tab-váltáskor automatikus `docText` betöltés a "folyamatban
  van" ág helyett, amikor a dokumentum `processingStatus = Done`.
- **Automatizálási státusz:** a `QA-C4-01` (szöveg-szerkesztés golden path)
  forgatókönyv **nem írható meg**, amíg ez a hiba nincs javítva — a
  jelenlegi, hibás állapotot a `QA-C3-01` teszt rögzíti regresszióvédelemként.

**QA-C3-02 — AI-összefoglaló és címke-blokk placeholder 🚫**
- Jelenleg a "Áttekintés" és "Címkék" tab statikus "hamarosan elérhető"
  szöveget mutat — **nem tesztelhető** valós adattal, amíg a D/I epic FE
  integrációja el nem készül.

### Epic D — AI pipeline

A pipeline háttérfolyamat (Hangfire worker), UI-felülete nincs közvetlenül —
a hatása a dokumentum `processingStatus` badge-en (lásd `QA-C2-02`) és a
`/suggestions` oldalon (lásd `QA-F3`) jelenik meg. Külön UI-forgatókönyv nem
releváns.

**QA-D11-01 — Feldolgozási állapot valós idejű frissítése (SignalR) 📋**
- **Given** egy dokumentum `processingStatus = Extracting` állapotban van
- **When** a mockolt SignalR hub egy `documentProcessingProgress` eseményt
  küld `Done` állapottal
- **Then** a dokumentum-kártya badge-e frissül anélkül, hogy az oldalt
  újratöltenénk
- *Megjegyzés:* SignalR mock Playwright-ban bonyolultabb (WebSocket
  interception) — first candidate a full-stack E2E rétegre.

### Epic E — Kereső és Q&A

**QA-S1 — Kereső oldal ✅** — `frontend/e2e/search/search-flow.spec.ts` (`@smoke`):

| Id | Forgatókönyv |
|---|---|
| QA-S1-01 | keresés oldal betölt, üres állapot szöveg látható |
| QA-S1-02 | search-submit gomb aktívvá válik szöveg beírásakor |
| QA-S1-03 | search-mode-select létezik és mód váltható |
| QA-S1-04 | search-clear-history gomb csak előzmény esetén látható |
| QA-S1-05 | keresés végrehajtása találattal |
| QA-S1-06 | Enter billentyűre keresés indul |
| QA-S1-07 | Shift+Enter nem indít keresést |

Az `mvp-backlog.md`-ben leírt FTS/szemantikus/hibrid/intent mélyebb
forgatókönyvek (eredeti E1–E6 tervezett bontása) továbbra sem
automatizáltak — azok a fenti golden-path/UI-viselkedés szintnél
mélyebbre mennek, külön kártya.

### Epic F — Feladatok és határidők

**QA-T1 — Feladatok oldal ✅** — `frontend/e2e/tasks/tasks-flow.spec.ts` (`@smoke`):

| Id | Forgatókönyv |
|---|---|
| QA-T1-01 | feladatok oldal betölt, kanban oszlopok láthatók |
| QA-T1-02 | task-create-btn megnyitja a létrehozó dialogot |
| QA-T1-03 | feladat létrehozása dialógon keresztül |
| QA-T1-04 | task-cancel bezárja a dialogot |
| QA-T1-05 | szűrők láthatók az oldalon |
| QA-T1-06 | üres állapot szöveg megjelenítése |
| QA-T1-07 | nyitott feladat megjelenik a Nyitott oszlopban |

> ✅ Javítva (2026-12-28): a QA-T1-01, -02, -04 korábbi Playwright strict-mode
> locator-ütközése (lásd `docs/backlog.md` archív bejegyzése) stabil
> `getByRole(...)`/`data-testid` lokátorra cserélve — mind zöld.

**QA-D1 — Határidők oldal ✅** — `frontend/e2e/deadlines/deadlines-flow.spec.ts` (`@smoke`):

| Id | Forgatókönyv |
|---|---|
| QA-D1-01 | határidők oldal betölt, szekciók láthatók |
| QA-D1-02 | deadline-create-btn megnyitja a létrehozó dialogot |
| QA-D1-03 | a dialog bezárható a Mégse gombbal |
| QA-D1-04 | a dialog bezárható az overlay-re kattintva |
| QA-D1-05 | üres állapot megjelenítése ha nincsenek határidők |
| QA-D1-06 | közelgő határidő kártyája látható |
| QA-D1-07 | szűrők láthatók az oldalon |
| QA-D1-08 | határidő létrehozása dialógon keresztül |

> ✅ Javítva (2026-12-28): a QA-D1-01, -02, -03 korábbi Playwright strict-mode
> locator-ütközése (lásd `docs/backlog.md` archív bejegyzése) stabil
> `getByRole(...)`/`data-testid` lokátorra cserélve — mind zöld.

**QA-N — Értesítések / napi összefoglaló ✅** — `frontend/e2e/notifications/notifications-flow.spec.ts` (`@smoke`):

| Id | Forgatókönyv |
|---|---|
| QA-N-01 | üres állapot |
| QA-N-02 | DailyDigest típusú értesítés listázása, ikon/címke és többsoros body |
| QA-N-03 | ismeretlen type nem töri el az oldalt, alap ikon jelenik meg |
| QA-N-04 | markRead: olvasottá válik a "Olvasott" gombra kattintva |
| QA-N-05 | actionUrl navigáció: a notification-re kattintva a dashboardra navigál |

**QA-F3-01 — AI-javaslatok jóváhagyása egyenként (Golden path) `@smoke` ✅**
- **Given** `GET /api/v1/suggestions` mockolt válasza 1 feladat- és 1
  határidő-javaslatot tartalmaz
- **When** megnyitja a `/suggestions` oldalt, majd az egyik javaslat sorban
  az "Elfogad" gombra kattint (`ui-suggestion-block` belső gombja)
- **Then** a `POST /api/v1/suggestions/batch` meghívódik `{approve: {...}}`
  törzzsel, és "1 elfogadva, 0 elutasítva." toast jelenik meg
- Automatizálva: `frontend/e2e/suggestions/suggestions-flow.spec.ts`

**QA-F3-02 — Összes javaslat elutasítása egy blokkban ✅**
- **Given** a javaslat-blokk több tag-javaslatot tartalmaz
- **When** a `suggestion-reject-all` gombra kattint
- **Then** a `POST /api/v1/suggestions/batch` `{reject: {...}}` törzzsel
  meghívódik az összes tag-javaslat id-jével
- Automatizálva: `frontend/e2e/suggestions/suggestions-flow.spec.ts`

**QA-F3-03 — Üres állapot ✅**
- **Given** a mockolt válasz `totalCount: 0`
- **When** megnyitja a `/suggestions` oldalt
- **Then** "Nincs jóváhagyásra váró javaslat." üzenet látszik
- Automatizálva: `frontend/e2e/suggestions/suggestions-flow.spec.ts`

### Epic G — Emlékeztetők

**QA-G3-01 — Emlékeztető nyugtázása "Kész" gombbal (Golden path) `@smoke` ✅**
- **Given** a `GET /api/v1/reminders` mockolt válasza egy `Fired` állapotú
  emlékeztetőt ad a `now` csoportban
- **When** a `reminder-acknowledge` gombra kattint
- **Then** a `POST /api/v1/reminders/{id}/acknowledge` meghívódik, "Emlékeztető
  nyugtázva" toast jelenik meg, és a lista újratöltődik
- Automatizálva: `frontend/e2e/reminders/reminders-flow.spec.ts`

**QA-G3-02 — Emlékeztető halasztása ✅**
- **Given** ugyanaz mint fent
- **When** a `reminder-snooze` gombra, majd a felugró listából "1 óra"-ra
  kattint
- **Then** a `POST /api/v1/reminders/{id}/snooze` `{snoozeMinutes: 60}`
  törzzsel meghívódik
- Automatizálva: `frontend/e2e/reminders/reminders-flow.spec.ts`

**QA-G3-03 — Emlékeztető mellőzése ✅**
- **When** a `reminder-skip` gombra kattint
- **Then** a `POST /api/v1/reminders/{id}/skip` meghívódik, info toast
  jelenik meg
- Automatizálva: `frontend/e2e/reminders/reminders-flow.spec.ts`

**QA-G3-04 — Üres állapot ✅**
- **Given** minden csoport (missed/now/week/later) üres
- **When** megnyitja a `/reminders` oldalt
- **Then** a "Nincsenek emlékeztetők" üzenet látszik
- Automatizálva: `frontend/e2e/reminders/reminders-flow.spec.ts`

**QA-G6-01 — Navbar csengő jelvény olvasatlan számmal 📋**
- **Given** a `GET /api/v1/notifications?onlyUnread=true` mockolt válasza
  3 olvasatlan elemet ad (nincs külön unread-count endpoint — a számláló
  a feed-ből számolódik, api-design.md 22.)
- **When** bármelyik oldal betöltődik
- **Then** a `navbar-bell-badge` "3"-at mutat

### Epic H — Jegyzetek (Notes)

**QA-H1-01 — Jegyzet létrehozása (Golden path) 📋**
*(nincs `data-testid` a Notes oldalon — role/text lokátorral írható meg)*
- **Given** `adultUser` be van jelentkezve, a `/notes` oldalon van
- **When** az "+ Új feljegyzés" gombra kattint, kitölti a Cím és Tartalom
  mezőket, majd "Mentés"-re kattint
- **Then** a `POST /api/v1/notes` meghívódik, "Feljegyzés létrehozva." toast
  jelenik meg, a dialógus bezárul, az új jegyzet megjelenik a listában

**QA-H1-02 — Jegyzet megtekintése és szerkesztésre váltás 📋**
- **Given** legalább egy jegyzet van a listában
- **When** a jegyzet címére kattint (megnyílik nézet módban), majd
  "Szerkesztés"-re kattint
- **Then** a form mezők a jegyzet aktuális adataival töltődnek fel

**QA-H1-03 — Jegyzet törlése natív confirm dialógussal 📋**
- **Given** legalább egy jegyzet van
- **When** "Törl." linkre kattint, és a böngésző natív `confirm()`
  dialógusát elfogadja (`page.on('dialog', d => d.accept())`)
- **Then** a `DELETE /api/v1/notes/{id}` meghívódik
- *Megjegyzés:* natív `confirm()` használata inkonzisztens a többi oldal
  `ui-confirm-dialog` komponensével — érdemes egységesíteni egy backlog-item
  erejéig.

**QA-H1-04 — Child szerepkör nem lát szerkesztő gombokat ✅**
- **Given** `childUser` be van jelentkezve
- **When** megnyitja a `/notes` oldalt
- **Then** az "+ Új feljegyzés" gomb és a Szerk./Törl. linkek nem
  jelennek meg (csak olvasás)
- *Automatizálva:* `e2e/notes/notes-security.spec.ts` (`@security`, TD4)

### Epic I — Tag-ek és Topic-ok

**QA-I2-01 — Témafa megjelenítése behúzással 📋**
- **Given** a `GET /api/v1/topics?flat=false` mockolt válasza egy 2 szintű
  fát ad vissza
- **When** admin megnyitja a `/topics` oldalt
- **Then** az altémák nagyobb bal-margóval (`padding-left`) jelennek meg a
  szülőhöz képest

**QA-I2-02 — Új gyökértéma létrehozása (Golden path) 📋**
- **Given** admin be van jelentkezve
- **When** "+ Új gyökér téma"-ra kattint, kitölti Név/Slug mezőket, Mentés
- **Then** a `POST /api/v1/topics` meghívódik, "Téma létrehozva." toast

**QA-I2-03 — Altéma törlése hiba esetén 📋**
- **Given** a mockolt törlés API 409-et ad vissza
- **When** egy témát töröl, aminek van altémája
- **Then** "Nem sikerült törölni. Lehet, hogy altémái vannak." hibaüzenet

**QA-I1-01 — Tag autocomplete 🚫**
- A tag-multiselect komponens `mvp-backlog.md`-ben szerepel, de a
  `frontend/src/app/shared/ui` és `features` mappákban jelenleg nem
  található külön tag-input komponens — **nincs önálló UI-felület
  tesztelésre**, csak a suggestions batch-flow-n keresztül érhető el
  közvetve (lásd `QA-F3`).

### Epic J — Audit és admin felület

**QA-J1-01 — Audit log szűrés dátum és esemény szerint 📋**
*(nincs `data-testid`, role/label lokátor szükséges)*
- **Given** `adminUser` be van jelentkezve, a `/admin/audit` oldalon van
- **When** kitölti a "Dátumtól"/"Dátumig" mezőket, kiválaszt egy "Esemény"
  típust (pl. `Login`), és a szűrés gombra kattint
- **Then** a `GET /api/v1/audit-log` a megfelelő query paraméterekkel
  hívódik, és csak a szűrt sorok jelennek meg

**QA-J2-01 — Audit log CSV export 📋**
- **When** az export gombra kattint
- **Then** a letöltés `?format=csv` paraméterrel indul (Playwright
  `page.waitForEvent('download')`)

**QA-J3-01 — AI jobs admin — státusz szerinti szűrés 📋**
- **Given** a `/admin/jobs` oldal, `Failed` szűrő kiválasztva
- **When** a szűrés lefut
- **Then** csak `Failed` badge-es sorok látszanak, "Automatikus frissítés:
  30 mp" felirat mellett

**QA-J-RBAC-01 — Adult nem érheti el az `/admin`-t (Golden path) `@smoke` ✅**
- **Given** `adultUser` be van jelentkezve
- **When** megnyitja az `/admin/audit` URL-t közvetlenül
- **Then** a `roleGuard` visszairányít `/`-ra "Nincs jogosultságod..."
  hibaüzenettel
- Automatizálva: `frontend/e2e/rbac/role-guard.spec.ts`

### Epic K — Beállítások és integrációk

**QA-K1-01 — Gmail csatlakoztatás állapot megjelenítése 📋**
- **Given** a `GET /api/v1/sources` mockolt válasza egy nem-csatlakoztatott
  Gmail forrást ad
- **When** admin megnyitja a `/settings/integrations` oldalt
- **Then** "Nincs csatlakoztatva" badge és "Csatlakoztasd Gmail fiókodat..."
  szöveg látszik

**QA-K1-02 — Gmail szinkronizálás és leválasztás 📋**
- **Given** a Gmail forrás csatlakoztatva van (mock)
- **When** "Szinkronizálás"-ra majd "Leválasztás"-ra kattint
- **Then** a megfelelő API hívások lefutnak, a badge állapota frissül

**QA-K2-01 — AI provider konfiguráció — PrivacyMode csak olvasható 📋**
- **Given** admin a `/settings/ai-providers` oldalon van
- **Then** látja az "Az adatvédelmi mód a rendszer konfigurációjában van
  rögzítve..." banner szöveget, és nincs szerkeszthető PrivacyMode mező

**QA-K3-01 — Backup infó oldal megjelenik 📋**
- **When** admin megnyitja a `/settings/backup` oldalt
- **Then** a `BackupInfoComponent` tartalma (utolsó mentés időpontja, méret)
  látszik

### Epic L — Dashboard

**QA-L1-01 — Dashboard widget-ek megjelenítése (Golden path) `@smoke` ✅**
- **Given** a `GET /api/v1/dashboard` mockolt válasza tartalmaz 2 közelgő
  határidőt, 1 lejárt emlékeztetőt, összesített javaslat-számokat és 1
  legutóbbi dokumentumot
- **When** megnyitja a `/` oldalt
- **Then** mind a 4 kártya (Közelgő határidők, Lecsúszott emlékeztetők, AI
  javaslatok, Legutóbbi dokumentumok) megjeleníti a mockolt adatokat
- Automatizálva: `frontend/e2e/dashboard/dashboard-flow.spec.ts`

**QA-L1-02 — Dashboard üres állapotok 📋**
- **Given** minden dashboard-mező üres/0
- **Then** minden kártyában a megfelelő "Nincs ..." szöveg látszik

**QA-L1-03 — Navigáció widget linkekről 📋**
- **When** a "Kezelés" linkre kattint az AI javaslatok kártyán
- **Then** a router a `/suggestions`-re navigál

### Epic M — Deployment és üzemeltetés

UI-szempontból nem releváns (infra/Docker/Helm szint) — lásd
`epic-M-deploy-ops.md`. Az egyetlen UI-érintett pont a `/healthz` végpontok,
amik nem böngészős felületek, így itt nincs forgatókönyv.

## 7. Regressziós smoke-készlet

A `@smoke` taggel jelölt forgatókönyvek alkotják a minden PR-en futó gyors
regressziós készletet (cél: < 60 mp). Futtatás:

```
make fe-e2e
# vagy közvetlenül:
cd frontend && npm run e2e:smoke
```

CI-ban ez fut (`.github/workflows/ci.yml` `playwright-smoke` job,
03-doksik-vs-tesztek TD5): `npx playwright test --grep @smoke`.

Az összes forgatókönyv (smoke + bővebb) éjszakai/CI-nightly futáshoz:

```
make fe-e2e-all
# vagy közvetlenül:
cd frontend && npm run e2e
```

Fejlesztői módban (UI-nézegetővel):

```
cd frontend && npm run e2e:ui
```

## 8. Ismert korlátok és follow-up

1. **Valós Google OAuth nem tesztelhető** böngészős Playwright-tal — minden
   bejelentkezés utáni forgatókönyv `page.route()`-tal mockolt
   `/api/v1/auth/me` választ használ, nem valódi login flow-t.
2. **Hiányzó `data-testid`-k**: Notes, Topics, Suggestions belső gombjai,
   Dashboard, Admin al-oldalak, Settings-Integrations/AI-providers/Backup —
   lásd 5. szakasz. Amíg ezek nincsenek, a role/text-alapú lokátorok
   törékenyek lehetnek fordítási (i18n) kulcsváltozásra.
3. **SignalR valós idejű frissítések** (`QA-D11-01`) nincsenek Playwright
   route-mockkal egyszerűen szimulálva — a full-stack E2E rétegbe tartozik.
4. **✅ Lezárva:** a korábban itt jelzett "E és F epic UI-ja nincs megépítve"
   állapot elavult — `/search`, `/tasks`, `/deadlines` elkészült és spec-elt
   (lásd 3. szakasz táblázata, 6. szakasz Epic E/F: `QA-S1`, `QA-T1`, `QA-D1`,
   mind `@smoke`). Az `mvp-backlog.md` mélyebb E1–E6/F1–F2 forgatókönyvei
   (FTS/szemantikus/hibrid keresés stb.) továbbra sem automatizáltak — lásd a
   6. szakasz Epic E megjegyzését.
5. **Natív `confirm()` a Notes/Topics oldalon** inkonzisztens a
   `ui-confirm-dialog` komponenssel — UX-egységesítési backlog-item
   javasolt, ami egyúttal a tesztelhetőséget is javítaná.
6. **`QA-C4-BUG`**: ✅ javítva (2026-07-02) — a Szöveg tab aktiváláskor
   betölti a szöveget; a `QA-C4-01` golden path forgatókönyv megírható.

## 9. Android (natív Capacitor-kliens) — tesztelési hatókör

> M7.4 (`docs/fable_review_sonnet_implement/08-android-port-terv-full.md`,
> M7 kártya). A fenti 1–8. szakasz a **webes** kliensre vonatkozik
> (`frontend/e2e/` + `full_tests/`) — ez a szakasz azt rögzíti, hogy a natív
> Android-shell (Capacitor) mely rétege melyik tesztelési móddal van lefedve,
> és mi marad szándékosan kézi. A natív platform-elágazások maguk (ha egy
> `init()` hibásan hívna Capacitor-plugint weben) a vitest-rétegben vannak
> védve — lásd 9.1.

### 9.1 Vitest (unit) — platform-elágazások és az X5 interceptor-sorrend

A `frontend/` vitest-készlete (`npm test`, ugyanaz a kapu, mint a webes
egységteszteké — nincs Android-specifikus CI-lépés ehhez, a meglévő
`android.yml` "Unit tests (vitest)" lépése már lefedi) igazolja:

| Mit | Hol | Megjegyzés |
|---|---|---|
| X5 interceptor-sorrend: natív base-URL mellett `withCredentials` aktív marad | `core/api/base-url.interceptor.spec.ts` | a teljes `traceId → withCredentials → httpError → baseUrl` láncot az app.config.ts-beli sorrendben teszteli, beleértve a `httpErrorInterceptor` tényleges lefutását (401 → AppError + `/login` navigáció) is natív base-URL mellett (M7.1) |
| `qa-stream` hub-URL a `PlatformService.getApiBaseUrl()` mögött | `core/realtime/qa-stream.service.spec.ts` | weben relatív `/hubs/qa-stream`, natívon a LAN base-URL-lel abszolutizálva |
| Minden platform-elágazás (login, upload, back, base-URL, status-bar, notifications, share) weben no-op | `core/platform/web-noop.summary.spec.ts` | összefoglaló regresszió: `PlatformService.isNative() === false` mellett egyetlen `init()` sem hív Capacitor-plugint — az egyedi service-specek (`back-button.service.spec.ts` stb.) mellett egy helyen tartja ezt védve |

### 9.2 Emulátoros smoke (CI, `android-smoke.yml`) — mit fed le

`.github/workflows/android-smoke.yml` (workflow_dispatch + heti ütemezés +
push `test/android-**`-ra) — **nem kötelező minőségi kapu**, külön workflow.
Hatóköre a fenti eszközös próbák (9.3) **A+B** lépésére korlátozódik:

- **A** — a "Szerver címe" képernyőn TLS-kapcsolat sikeresen felépül az
  emulátor host-loopback címére (`10.0.2.2`), a teszt-CA-val
  (`frontend/android/maestro/01-setup-server.yaml`).
- **B** — a WebView-tartalom ténylegesen betölt, a bejelentkező oldal és a
  natív login-gomb látható (`02-test-login.yaml`).

**NEM fedi le** (szándékosan, dokumentált korlátként — lásd a YAML-ok saját
fejlécét):
- **C** (tényleges Google-bejelentkezés) — nincs emulátorhoz köthető valós
  Google-fiók, és a `test-login` (ADR-0018, Development-only + opt-in +
  secret) sessionje a natív `CapacitorHttp` cookie-jarjába nem injektálható
  adb/curl-lal.
- Az offline-overlay próba (`03-offline-overlay.yaml` /
  `03b-online-recovery.yaml`) — bejelentkezett állapotot igényelne (az
  overlay csak az authentikált `ShellComponent` alatt renderelődik), ezért a
  CI-job NEM hívja őket; a fájlok a 9.3 eszközös jegyzőkönyvhöz és egy
  jövőbeli, session-seedelt CI-iterációhoz készültek.
- D (streamelt Q&A), E (fotó/megosztás/offline-sor), F (értesítések/
  emlékeztetők) — lásd 9.3.

Helyi megismétlés: `make android-smoke` (előfeltételekkel a Makefile
célban dokumentálva).

### 9.3 Eszközös jegyzőkönyv (kézi, fizikai eszköz) — mit fed le

`docs/android/eszkozos-proba.md` — a natív login (Credential Manager) és a
hálózat-/hardver-függő ágak miatt **fizikai eszközön** marad, emulátorral
nem helyettesíthető:

| Próba | Mit igazol | Miért nem emulátoros/CI |
|---|---|---|
| M0.1 (A) | névfeloldás + TLS az appból | lefedi a 9.2 is (CI) |
| M0.2 (B) | Capacitor hello-world, Vissza gomb | lefedi a 9.2 is (CI) |
| M0.3 (C) | teljes natív Google-bejelentkezés, session túléli újraindítást | valós Google-fiók + Credential Manager kell |
| M0.4 (D) | streamelt Q&A (`qa-stream` SignalR LongPolling/SSE vagy REST-fallback) | valódi Ollama-modell + valós dokumentum-korpusz kell |
| E.1–E.4 | kamera-feltöltés, Sha256-dedup, share-target (SEND/SEND_MULTIPLE), offline feltöltési sor | valódi kamera/fájlkezelő intent, repülő üzemmód |
| F.1–F.4 | új értesítés 60 mp-en belül, háttér/előtér poll, zárt app + ütemezett emlékeztető, koppintás-navigáció | natív értesítés-engedély-dialógus, `AlarmManager`, app teljes bezárása |

### 9.4 Mi marad teljesen kézi (nincs és nem is tervezett automatizálás)

- **M7.3 kézi tesztmátrix** (`docs/qa/android-tesztmatrix.md`) — gyártó ×
  Android-verzió × CA-út kombinációk; a valós eszközpark a felhasználó
  inputja, ezért sablon marad, amíg ki nem töltik.
- **Exact-alarm engedély, Play Protect "Telepítés mindenképp", Settings-UI
  CA-telepítés UX-e** — ezek maguk a natív rendszer-UI-k, Maestro/Playwright
  nem helyettesíti őket értelmesen (lásd `eszkozos-proba.md` 2. szakasza).
- **Gyártó-specifikus energiagazdálkodási agresszivitás** (pl. Xiaomi MIUI
  "autostart"-tiltás hatása a háttér-pollra/alarmokra) — csak valós
  eszközön figyelhető meg, lásd a tesztmátrix "Megjegyzés" oszlopát.
