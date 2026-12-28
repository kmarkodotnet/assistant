# Követelményspecifikáció — Family OS (MVP)

> **Státusz: DRAFT — emberi jóváhagyásra vár · Dátum: 2026-12-28 · Forrás: visszafejtve a product-vision/domain-model/backlog/ADR-ek/E2E-specek alapján**

> **Figyelem (visszafejtett dokumentum):** ez a specifikáció nem előzte meg a
> fejlesztést, hanem a már meglévő tervdokumentumokból és a megvalósult kódból
> lett rekonstruálva (lásd [ADR-0021](../decisions/ADR-0021-kovetelmenyspec-visszafejtese.md)).
> A jóváhagyásig a gyártás továbbra is a `docs/mvp-backlog.md` és a
> `docs/backlog.md` szerint folyik; ez a fájl a hivatkozási alap a REQ-azonosítókhoz.

**Felhasznált források:**
`docs/product-vision.md` · `docs/domain-model.md` · `docs/mvp-backlog.md` ·
`docs/backlog.md` · `docs/security-privacy.md` · `docs/qa/ui-test-scenarios.md` ·
`docs/contracts/daily-digest-contract.md` · `docs/decisions/ADR-0001 … ADR-0020` ·
`src/FamilyOs.Api/Endpoints/*.cs` · `frontend/e2e/**` · `full_tests/specs/**`

**Terjedelem:** 85 funkcionális követelmény (REQ) · 30 nem-funkcionális
követelmény (NFR) · 18 explicit nem-cél (NG) · 10 nyitott kérdés (OQ).

---

## 1. Cél és hatókör

A **Family OS** egy single-tenant, self-hosted, privacy-first családi
információkezelő rendszer, amely egy helyen tárolja, feldolgozza és
kereshetővé teszi a háztartás dokumentumait, határidőit, feladatait és
jegyzeteit. A rendszer egy lokálisan futó LLM-re (Ollama) épülő AI-réteget
használ osztályozásra, kivonatolásra, határidő-javaslatra, szemantikus
keresésre és forrásra hivatkozó kérdés-válaszra — az AI soha nem az igazság
forrása, hanem a saját adatbázis fölötti értelmező réteg. Az MVP egyetlen
család (~2–6 fő) kiszolgálására készül, Docker Compose-ban futtatva otthoni
gépen, amelynek **nincs 24/7 rendelkezésre állása** — ezért minden hosszú
futású munka durable queue-n fut, és az esedékessé vált emlékeztetők
catch-up logikával tüzelnek az első indulás után. Minden AI-javaslat
(határidő, feladat, címke, téma, írási parancs) **emberi jóváhagyás** után
válik aktív adattá. A felület, a kérdés-válasz és a feldolgozott
dokumentumok elsődleges nyelve a **magyar**.

### 1.1 Nem-célok (MVP-ben explicit kizárva)

| # | Nem-cél | Forrás |
|---|---|---|
| NG-01 | Multi-tenant / SaaS, idegen regisztráció, előfizetés | product-vision §5.1 |
| NG-02 | Natív mobil app (Kotlin); csak reszponzív Angular web | product-vision §5.2 |
| NG-03 | Web/mobile push notification infrastruktúra (InApp + opcionális email elég) | product-vision §5.3 |
| NG-04 | Kétirányú külső naptár-szinkron | product-vision §5.4 |
| NG-05 | OneDrive/Drive automata fájl-szinkron | product-vision §5.5 |
| NG-06 | Facebook integráció | product-vision §5.6 |
| NG-07 | Automatikus AI-cselekvés emberi jóváhagyás nélkül | product-vision §5.7, ADR-0011 |
| NG-08 | Banki API, költségvetés-tervező, automatikus utalás | product-vision §5.8 |
| NG-09 | Orvosi diagnosztika / döntéstámogatás | product-vision §5.9 |
| NG-10 | Kifelé megosztható link (külső felhasználó) | product-vision §5.10 |
| NG-11 | Dokumentum-verziókezelés, diff, revízió-történet | product-vision §5.11 |
| NG-12 | Kézírás-felismerésre hangolt OCR | product-vision §5.12, ADR-0002 |
| NG-13 | Hangbevitel / TTS | product-vision §5.13 |
| NG-14 | Többnyelvű UI (csak magyar) | product-vision §5.14 |
| NG-15 | Távoli/VPN elérés az AI-szerverhez — csak LAN | ADR-0003 |
| NG-16 | Kubernetes / Helm mint szállítási cél (termék-kivétel a factory-kapu alól) | ADR-0010 |
| NG-17 | Cross-process realtime push a workers → UI irányban (polling/refresh helyette) | ADR-0008 |
| NG-18 | Külső (cloud) AI-szolgáltató hívása az MVP-ben | product-vision §1, security-privacy §8.1 |

---

## 2. Szereplők és jogosultságok

Forrás: `docs/domain-model.md` §1.1 (`UserRole {Admin, Adult, Child}`),
`docs/security-privacy.md` §4.1 (normatív mátrix), [ADR-0007](../decisions/ADR-0007-child-szerepkor-rbac.md).

| Szereplő | Technikai azonosító | Jogosultságok |
|---|---|---|
| **Admin** | `UserRole.Admin` | Teljes hozzáférés. Családtagok CRUD, felhasználó-meghívás és szerepkör-kezelés, rendszerbeállítások, AI-provider konfiguráció, AI-job adminisztráció (retry/cancel), audit log böngészés + export, törlés. Legalább egy Admin mindig létezik (alkalmazás-szinten kényszerített). |
| **Adult** | `UserRole.Adult` | Dokumentum / jegyzet / feladat / határidő / emlékeztető CRUD; címke- és téma-kapcsolás; keresés és Q&A; AI-javaslatok jóváhagyása; saját preferenciák szerkesztése. **Nem** lát más felhasználó `IsPrivate = true` rekordját; **nem** érheti el a `/family` és `/admin/*` felületeket. |
| **Child** | `UserRole.Child` | **Csak olvasás.** Láthatóság = azok a nem-privát rekordok, amelyek explicit hozzá vannak kötve (`RelatedFamilyMemberId` / `AssignedToFamilyMemberId` = ő). A rekord child-hoz kötése maga az explicit megosztási gesztus. Nincs írási művelet, nincs admin-felület, nincs családtag-kezelés. |
| **Rendszer (háttérfolyamat)** | Workers process | Nem interaktív szereplő: AI-pipeline futtatás, emlékeztető-kiküldés, napi digest, email-beszívás. Nem kerülheti meg az RBAC-szűrést a digest tartalmának összeállításakor (daily-digest-contract §3). |
| **Adat-alany családtag** | `FamilyMember` login nélkül | Nem felhasználó, csak adat-horgony (pl. kisgyerek): egészségügyi/iskolai rekordok és feladatok hozzá rendelhetők, de nem jelentkezik be. |

**Hitelesítési korlát:** csak az allowlisten szereplő e-mail címek léphetnek be
Google-fiókkal; idegen regisztráció nincs (NG-01).

---

## 3. Funkcionális követelmények

### 3.1 Hitelesítés, allowlist, munkamenet (AUTH)

**REQ-AUTH-01 — Google id_token alapú bejelentkezés.**
A kliens a Google Identity Services által kiállított `id_token`-t POST-tal
küldi a backendnek; nincs szerver-oldali login-redirect flow ([ADR-0005](../decisions/ADR-0005-auth-flow-id-token.md)).
- A `POST /api/v1/auth/login/google` érvényes `id_token`-re HttpOnly session-cookie-t állít be és a felhasználó profilját adja vissza.
- Érvénytelen/lejárt tokenre 401 ProblemDetails a válasz, cookie nem jön létre.
- A `GET /api/v1/auth/config` visszaadja a kliensnek a Google Client ID-t (nem titok), hogy a frontend konfiguráció env-ből jöjjön.

**REQ-AUTH-02 — E-mail allowlist.**
Csak a konfigurált `ALLOWED_EMAILS` listán szereplő cím léphet be; bárki más
belépése elutasítva, fiók nem jön létre.
- Allowlisten kívüli, egyébként érvényes Google-tokenre 403 ProblemDetails; `UserAccount` nem jön létre.
- Az allowlist kizárólag env-változóból jön, repóba nem kerül.
- Az elutasítás security-eseményként bekerül az audit logba (REQ-ADMIN-01).

**REQ-AUTH-03 — Bootstrap admin.**
Az első rendszerindításkor a `BOOTSTRAP_ADMIN_EMAIL` értékével egyező e-mail
első belépése `Admin` szerepkörű fiókot hoz létre; minden további új fiók
alapértelmezetten `Adult`.
- A bootstrap-egyezést **a szerver** dönti el, a kliens nem kérhet szerepkört.
- Meglévő fiók belépésekor a tárolt szerepkör érvényes, a bootstrap-érték nem írja felül.

**REQ-AUTH-04 — Munkamenet és kijelentkezés.**
A session 30 napos sliding, HttpOnly + SameSite cookie-ban (security-privacy §3.2).
- `GET /api/v1/auth/me` hitelesített kérésre a felhasználót, szerepkörét és preferenciáit adja vissza; hitelesítetlenül 401.
- `POST /api/v1/auth/logout` érvényteleníti a munkamenetet; ezután a `/me` 401.
- Hitelesítetlen felhasználó a frontend védett route-járól a login oldalra irányítódik.

**REQ-AUTH-05 — `test-login` végpont szigorú korlátozása.**
A `POST /api/v1/auth/test-login` kizárólag fejlesztői/teszt célra létezik
([ADR-0018](../decisions/ADR-0018-test-login.md)).
- `IHostEnvironment.IsProduction()` esetén **feltétel nélkül 404**, semmilyen konfiguráció nem írhatja felül.
- Nem-Production környezetben is fut az allowlist-ellenőrzés (REQ-AUTH-02).
- `Admin` szerepkör közvetlen kérésére 400 ProblemDetails; Admin csak bootstrap-egyezéssel jöhet létre.

**REQ-AUTH-06 — Login throttling.**
A bejelentkezési végpontok brute force ellen korlátozottak (security-privacy §3.4, §9.7).
- Ismételt sikertelen login-kísérlet után a végpont 429-et ad ProblemDetails formában.
- A korlátozás nem akadályozza a normál családi használatot (≤6 fő).

**REQ-AUTH-07 — Saját preferenciák szerkesztése.**
A bejelentkezett felhasználó szerkesztheti az értesítési preferenciáit
(e-mail csatorna be/ki, csendes órák).
- `PATCH /api/v1/auth/me/preferences` menti az `EmailEnabled`, `QuietHoursStart`, `QuietHoursEnd` értékeket.
- A mentett csendes órák érvényesülnek az emlékeztető-kiküldésnél és a napi digestnél (REQ-REM-02, REQ-DIGEST-04).
- Érvénytelen időformátumra 400 ProblemDetails.

### 3.2 Engedélyezés és adatvédelmi szabályok (RBAC)

**REQ-RBAC-01 — Szerepkör-alapú végpont- és route-védelem.**
Az admin-funkciók csak `Admin` számára érhetők el, backend és frontend
oldalon egyaránt.
- `Adult` és `Child` a `/family` és `/admin/*` frontend route-okra navigálva elutasításra kerül (roleGuard).
- Az admin-végpontok (`/api/v1/users`, `/api/v1/family-members` írás, `/api/v1/audit-log`, `/api/v1/ai-jobs`, `/api/v1/ai-providers`) nem-Admin hívóra 403 ProblemDetails-t adnak.

**REQ-RBAC-02 — `IsPrivate` rekord-szemantika.**
A `IsPrivate = true` rekordot csak a tulajdonosa (létrehozója) látja
(security-privacy §4.4).
- Másik felhasználó privát dokumentuma nem jelenik meg a listában.
- Másik felhasználó privát dokumentuma direkt URL-en/ID-vel hívva sem adható vissza (404 vagy 403, de tartalom nem szivárog).

**REQ-RBAC-03 — Child láthatósági szabály.**
`Child` csak a hozzá kötött, nem-privát rekordokat látja, írni semmit nem tud
([ADR-0007](../decisions/ADR-0007-child-szerepkor-rbac.md)).
- A listázó végpontok `Child` hívónál automatikusan `RelatedFamilyMemberId = sajátFamilyMemberId AND IsPrivate = false` szűrést alkalmaznak.
- `Child` szerepkörrel a UI nem jelenít meg létrehozó/szerkesztő/törlő vezérlőt.
- Bármely írási végpont `Child` hívóra 403 ProblemDetails.

**REQ-RBAC-04 — IDOR-védelem.**
Minden erőforrás-lekérés a hívó jogosultságát a rekord szintjén ellenőrzi,
nem csak az útvonalon (security-privacy §9.4).
- Idegen ID-re irányuló GET/PATCH/DELETE nem ad vissza más felhasználó adatát.

### 3.3 Családtagok és felhasználók (FAM)

**REQ-FAM-01 — Családtagok CRUD.**
Az Admin létrehozhat, szerkeszthet és törölhet `FamilyMember` rekordokat
(név, teljes név, reláció, születési dátum, megjegyzés).
- `GET/POST/DELETE /api/v1/family-members` működik, a lista a UI-on megjelenik.
- Törlés megerősítő dialógus után, soft delete szemantikával történik.
- Hiányzó `DisplayName` vagy jövőbeli `BirthDate` esetén 400 ProblemDetails.

**REQ-FAM-02 — Felhasználó-meghívás és szerepkör-kezelés.**
Az Admin meghívhat egy e-mail címet, és hozzárendelheti egy családtaghoz
szerepkörrel együtt.
- `POST /api/v1/users/invite` felveszi az e-mailt az engedélyezett körbe és előkészíti a `UserAccount`-ot.
- Az utolsó Admin szerepkörének lefokozása vagy törlése elutasítva (400/409 ProblemDetails).
- `DELETE /api/v1/users/{id}` inaktiválja a fiókot (`IsActive = false`), az adatai megmaradnak.

**REQ-FAM-03 — Családtag ↔ felhasználói fiók kapcsolat.**
Egy `UserAccount` pontosan egy `FamilyMember`-hez tartozik (1:1), de létezhet
login nélküli családtag.
- `HasUserAccount` mező konzisztens a tényleges kapcsolattal.
- Login nélküli családtaghoz is rendelhető feladat, határidő és egészségügyi rekord.

**REQ-FAM-04 — Családtag-szűrés a listákon.**
A dokumentum-, feladat-, határidő- és emlékeztető-listák szűrhetők
családtagra.
- A UI-on látható családtag-szűrő; a kiválasztott tag rekordjaira szűkül a lista.

### 3.4 Dokumentumkezelés (DOC)

**REQ-DOC-01 — Dokumentum feltöltés és duplikátum-detektálás.**
A felhasználó fájlt tölt fel (drag & drop vagy fájlválasztó), a rendszer
eltárolja a fájlrendszeren és SHA-256 alapján felismeri a duplikátumot.
- `POST /api/v1/documents` 201-et ad új fájlra, és elindítja az AI-pipeline-t (`ProcessingStatus = Pending`).
- Azonos tartalmú ismételt feltöltés nem hoz létre második rekordot (konfliktus-válasz vagy a meglévő rekord visszaadása).
- Tiltott MIME-típus vagy a limit (alap: 50 MB) feletti méret esetén 400 ProblemDetails, fájl nem kerül tárolásra.

**REQ-DOC-02 — Dokumentumok listázása és szűrése.**
A lista lapozható és szűrhető típusra, forrásra, státuszra, családtagra,
címkére és témára.
- `GET /api/v1/documents` a szűrőparamétereket érvényesíti és oldalanként adja vissza a találatokat.
- Üres eredményre a UI üres-állapot üzenetet jelenít meg (nem hibát).

**REQ-DOC-03 — Dokumentum részletek.**
A részletek oldal megjeleníti a metaadatokat, az AI-összefoglalót, az
osztályozást, a kinyert szöveget és a facet-adatokat tabokra bontva.
- `GET /api/v1/documents/{id}`, `/classification`, `/text` a megfelelő részadatokat adják.
- A tabok közti váltás nem tölti újra az oldalt és nem veszít adatot.

**REQ-DOC-04 — Eredeti fájl letöltése/megnyitása.**
- `GET /api/v1/documents/{id}/content` a helyes `Content-Type`-pal adja vissza az eredeti bájtokat.
- Path traversal nem lehetséges: a `StoragePath` csak a konfigurált gyökér alatt oldható fel (security-privacy §7.2).

**REQ-DOC-05 — Törlés és újrafeldolgozás.**
- `DELETE /api/v1/documents/{id}` megerősítés után soft delete-el, a dokumentum eltűnik a listából.
- `POST /api/v1/documents/{id}/reprocess` visszaállítja a státuszt és újrafuttatja a pipeline-t; a státusz végül ismét `Done` lesz.

**REQ-DOC-06 — Címke- és téma-kapcsolás dokumentumra.**
- `POST/DELETE /api/v1/documents/{id}/tags[/{tagId}]` és `/topics[/{topicId}]` kezeli a M:N kapcsolatot.
- Már kapcsolt címke ismételt hozzáadása nem hoz létre duplikátumot.

**REQ-DOC-07 — Dokumentum-chat (detail-oldali kérdezés).**
A felhasználó konkrét dokumentumra kérdezhet rá, és a válasz csak abból a
dokumentumból dolgozik (backlog A3).
- `POST /api/v1/documents/{id}/ask` a dokumentum szövegéből válaszol, forrásra (szakasz/chunk) hivatkozva.
- Ha a válasz nem vezethető le a dokumentumból, a rendszer ezt explicit közli, nem hallucinál.

**REQ-DOC-08 — Kinyert szöveg kézi korrekciója.**
Rossz OCR-eredmény esetén a felhasználó javíthatja a kinyert szöveget.
- A javított szöveg mentése után az embedding és az összefoglaló újragenerálható (REQ-DOC-05 reprocess).

### 3.5 AI-pipeline és adatvédelmi kapu (AI)

**REQ-AI-01 — LocalOnly privacy-kapu.**
Az MVP-ben kizárólag lokális AI-provider hívható; a külső szolgáltató
kódszinten le van tiltva (security-privacy §8.1, product-vision §1).
- `AiPrivacyOptions.PrivacyMode` alapértéke `LocalOnly`.
- `LocalOnly` módban a provider-factory nem példányosít nem-lokális providert; ilyen kérésre a rendszer hibát ad, nem fallback-el kifelé.
- Egyetlen dokumentum-tartalom, prompt vagy embedding sem megy ki külső szolgáltatóhoz (NG-18).

**REQ-AI-02 — AI-provider absztrakció és Ollama-adapter.**
Az alkalmazásréteg provider-független interfészen hívja az LLM-et; az
implementáció Ollama ([ADR-0006](../decisions/ADR-0006-ai-modell-llama32.md)).
- Alapértelmezett modell `llama3.2:3b`; erős gépen `qwen3-coder:30b`; a modell env-ből konfigurálható.
- Ollama elérhetetlensége esetén a job `Failed` státuszba kerül értelmes hibaüzenettel, az API nem omlik össze.

**REQ-AI-03 — Durable job queue és újraindítás-tűrés.**
Minden hosszú futású AI-munka perzisztens sorban fut (Hangfire a
PostgreSQL-en), és túléli a folyamat újraindítását (product-vision §7).
- A `AiProcessingJob` rekordok státusza (`Pending/Running/Completed/Failed`) a DB-ben nyomon követhető.
- A gép újraindulása után a `Pending` munkák folytatódnak, nem vesznek el.
- A job-futtatás idempotens: ugyanaz a job kétszeri futtatása nem hoz létre duplikált eredményt.

**REQ-AI-04 — Szövegkinyerés (PDF text layer + OCR).**
A rendszer először a PDF szövegrétegét próbálja, és csak szükség esetén
futtat Tesseract OCR-t ([ADR-0002](../decisions/ADR-0002-ocr-tesseract.md)).
- Szöveges PDF-ből OCR nélkül jön a tartalom; képalapú PDF/kép esetén OCR fut magyar nyelvi csomaggal.
- Az `ExtractionMethod` és (OCR esetén) az `OcrConfidence` rögzítésre kerül.
- Sikertelen kinyerésnél a dokumentum `Failed` státuszba kerül, a hiba a UI-on látható.

**REQ-AI-05 — Nyelvdetektálás.**
- A kinyert szöveg alapján a `Document.Language` ISO 639-1 kóddal kitöltésre kerül.
- A magyar a prioritizált nyelv; nem-magyar dokumentum is feldolgozható, de nincs rá optimalizálás (NG-14).

**REQ-AI-06 — AI-összefoglaló.**
- A pipeline 3–5 mondatos magyar összefoglalót generál és a `DocumentSummary`-ba menti.
- Az összefoglaló a dokumentum részletek oldalán megjelenik.

**REQ-AI-07 — Osztályozás (téma + címke + facet-típus).**
Az AI témát, címkéket és facet-típust javasol a dokumentumhoz.
- A téma-választás **zárt halmazból** történik (a meglévő `Topic`-fa), nem generál szabadon új témát.
- A javaslatok `Origin = AiSuggested` jelöléssel kerülnek be, és jóváhagyásig nem minősülnek elfogadott adatnak (REQ-TASK-03).

**REQ-AI-08 — Határidő- és feladat-kinyerés.**
Az AI dátumokat és teendőket azonosít a dokumentumban, és **javaslatként**
rögzíti őket.
- A kinyert határidő javaslatként jelenik meg, emberi jóváhagyás nélkül nem válik aktív `Deadline`-ná (NG-07).
- A javaslat tartalmazza a forrás-dokumentum hivatkozását.

**REQ-AI-09 — Facet-entitás kinyerés (Warranty / Medical / Financial).**
A dokumentum típusától függően specializált facet-rekord jön létre
(garancia-végdátum, lab-paraméterek, összeg/esedékesség).
- A facet csak javaslatként jön létre, és a dokumentumhoz kötött (1:0..1).
- Orvosi rekordnál a rendszer nem ad értelmezést vagy diagnózist (NG-09).

**REQ-AI-10 — Embedding-generálás és szemantikus index.**
A dokumentum chunkolva lesz, és minden chunk vektor-reprezentációt kap
pgvector-ban ([ADR-0001](../decisions/ADR-0001-vektor-tarolas-pgvector.md)).
- A `DocumentChunk` rekordok embeddinggel együtt mentésre kerülnek (nincs „néma” elvesztés).
- Hiányzó embeddingű tartalomra backfill-folyamat létezik.
- Nincs külön vektor-adatbázis; minden a meglévő PostgreSQL-en van.

**REQ-AI-11 — Pipeline-orchestráció és státusz-visszajelzés.**
A pipeline lépései sorrendben, hibatűrően futnak, a UI pedig követni tudja az
állapotot ([ADR-0008](../decisions/ADR-0008-workers-realtime-jelzes.md)).
- A `ProcessingStatus` végigjárja a `Pending → Extracting → Analyzing → Done` utat; hibánál `Failed`.
- A UI polling/refresh útján frissíti a státuszt (nincs cross-process push, NG-17).
- Egy részlépés hibája nem akadályozza meg a független lépések lefutását.

**REQ-AI-12 — AI-minőségi kapu (eval-harness).**
Az AI-pipeline promptjainak és modelljeinek változása mérhető
([ADR-0014](../decisions/ADR-0014-eval-harness-es-kapu.md)).
- Létezik futtatható eval-készlet referencia-esetekkel, és a mért pontosság dokumentált.
- Prompt-/modellváltás nem kerülhet be mérés nélkül.

**REQ-AI-13 — AI-visszajelzés gyűjtése.**
A felhasználói elfogadás/elutasítás visszamérhető módon rögzül
([ADR-0013](../decisions/ADR-0013-ai-feedback-tanulas.md)).
- A javaslat elfogadása/elutasítása `ai_feedback` rekordot hoz létre a facet és az `Origin` megjelölésével.
- Az admin felületen a visszajelzési arány lekérdezhető.

### 3.6 Keresés és kérdés-válasz (SRCH)

**REQ-SRCH-01 — Strukturált szűrő-keresés.**
- `POST /api/v1/search` `Mode = Filter` esetén entitás-típus, téma, címke, családtag és dátumtartomány szerint szűr.
- A találatok típusa (`documents`, `tasks`, `deadlines`, `notes`, `reminders`, `suggestions`) azonosítható a válaszban.

**REQ-SRCH-02 — Full-text keresés magyar szövegre.**
- A keresés a PostgreSQL `tsvector` indexén fut magyar konfigurációval, ékezet- és toldalék-tűrően.
- A találat kiemelt részletet (snippet) tartalmaz.

**REQ-SRCH-03 — Szemantikus (vektor) keresés.**
- `Mode = Semantic` esetén a kérdés embeddingje alapján pgvector-közelségi keresés fut.
- A szemantikus mód a UI mód-választójából kiválasztható és eredményt ad.

**REQ-SRCH-04 — Hibrid keresés RRF-fel.**
- `Mode = Auto` a full-text és a szemantikus találatokat Reciprocal Rank Fusion-nel egyesíti.
- A rangsor determinisztikus és reprodukálható azonos bemenetre.

**REQ-SRCH-05 — Q&A forrásra hivatkozó válasz-szintézissel.**
- `Mode = Qa` esetén a rendszer a megtalált rekordok alapján magyar nyelvű választ szintetizál, és **minden válasz forrás-hivatkozást tartalmaz** (rekord-ID + megnyitható link).
- Ha nincs alátámasztó forrás, a rendszer ezt közli, és nem talál ki adatot.
- A Q&A végpont szigorúbb rate-limit partícióra (`ai`) van kötve.

**REQ-SRCH-06 — Mentett keresések.**
- `GET/POST/DELETE /api/v1/search/saved[/{id}]` felhasználónként tárol és listáz mentett lekérdezéseket.
- A mentett keresés visszatöltve ugyanazt a szűrőhalmazt állítja vissza.

**REQ-SRCH-07 — Többfordulós kontextus és tisztázó visszakérdezés.**
- A kliens a korábbi fordulókat (`ConversationTurn[]`) visszaküldi; a szerver nem tárol beszélgetés-állapotot.
- Többértelmű kérdésnél a rendszer visszakérdez (clarify) ahelyett, hogy rossz feltételezéssel válaszolna.

**REQ-SRCH-08 — Streamelt válasz.**
- A Q&A válasz tokenenként streamelve jelenik meg a UI-on; megszakítás esetén a UI nem kerül inkonzisztens állapotba.

**REQ-SRCH-09 — Keresési előzmények.**
- A UI megőrzi és megjeleníti a korábbi kereséseket; az előzmény egy gombbal törölhető, és a törlő gomb csak akkor látszik, ha van előzmény.
- `Enter` keresést indít, `Shift+Enter` nem.

### 3.7 Természetes nyelvű parancsok (CMD)

**REQ-CMD-01 — Tool-calling javaslat-generálás.**
`Mode = Command` esetén az LLM eszközhívást **javasol**, nem hajt végre
([ADR-0011](../decisions/ADR-0011-tool-calling-vegrehajtasi-modell.md)).
- A válasz javaslat-kártya formájában jelenik meg a végrehajtandó művelet és paraméterei megjelölésével, egy aláírt, lejáró tokennel.
- Nem-parancs jellegű szöveg Parancs módban nem hoz létre javaslat-kártyát.
- A funkció a `FEATURE_NL_COMMANDS` kapcsolóval kikapcsolható; kikapcsolva a végpont 501-et ad.

**REQ-CMD-02 — Jóváhagyás és elutasítás.**
- `POST /api/v1/tool-calls/confirm` a tokennel azonosított műveletet pontosan egyszer hajtja végre; dupla kattintás nem eredményez kettős végrehajtást (idempotencia).
- `POST /api/v1/tool-calls/reject` nem hajt végre semmit, és a kártya eltűnik.
- Lejárt vagy hamisított tokenre értelmes hibaüzenet jelenik meg, a UI nem omlik össze.

**REQ-CMD-03 — Láncolt javaslatok kötegelt jóváhagyása.**
- `POST /api/v1/tool-calls/confirm-batch` több javaslatot hagy jóvá egyben, részleges hiba esetén tételes eredményt adva vissza.

### 3.8 Feladatok és határidők (TASK)

**REQ-TASK-01 — Feladat CRUD és állapotgép.**
- `Open → InProgress → Done` átmenetek a `start`/`complete` végpontokkal működnek; `cancel` bármely nyitott állapotból.
- Érvénytelen átmenet 409/400 ProblemDetails, az állapot nem változik.
- A feladat felelős családtaghoz rendelhető, és prioritás szerint szűrhető.

**REQ-TASK-02 — Határidő CRUD és állapotkezelés.**
- Határidő létrehozható, szerkeszthető, megoldottnak (`resolve`) vagy mellőzöttnek (`dismiss`) jelölhető.
- A lista kategóriára és státuszra szűrhető; a megoldott/mellőzött szekció összecsukható.
- A közelgő határidők a dashboardon a következő 30 napra megjelennek (REQ-DASH-01).

**REQ-TASK-03 — AI-javaslatok jóváhagyási flow.**
Minden AI eredetű javaslat (feladat, határidő, címke, téma, facet) emberi
jóváhagyásra vár.
- `GET /api/v1/suggestions` listázza a függő javaslatokat; üres állapotban tájékoztató üzenet jelenik meg.
- Egyedi javaslat elfogadása aktív rekordot hoz létre `Origin = UserApproved` jelöléssel; elutasítás nem hoz létre semmit.
- `POST /api/v1/suggestions/batch` több javaslat egyben történő elfogadására/elutasítására alkalmas.

### 3.9 Emlékeztetők és értesítések (REM)

**REQ-REM-01 — Emlékeztető CRUD és XOR-validáció.**
Egy emlékeztető pontosan egy horgonyhoz (feladat VAGY határidő) tartozik, és
egy csatornára szól ([ADR-0009](../decisions/ADR-0009-reminder-generalas-es-csatorna.md)).
- Több horgony vagy nulla horgony megadása 400 ProblemDetails.
- Határidő jóváhagyásakor automatikusan generálódnak a konfigurált emlékeztetők (pl. 7 és 1 nappal előtte).

**REQ-REM-02 — Esedékes emlékeztetők kiküldése és catch-up.**
A `DueReminderDispatcher` a nem 24/7 üzem miatt a lemaradt ablakot is kezeli
(product-vision §6, §7).
- Az esedékessé vált emlékeztető legkésőbb a következő rendszerindulás után tüzel; egyetlen aktív emlékeztető sem vész el.
- A csendes órák (`quiet_hours`) alatt a kiküldés halasztódik, nem marad el.
- Már kiküldött emlékeztető újraindítás után nem kerül duplán kiküldésre.

**REQ-REM-03 — Nyugtázás, halasztás, mellőzés, delegálás.**
- `acknowledge`, `snooze`, `skip`, `delegate` végpontok működnek, és a UI-on azonnal tükröződnek.
- `snooze` új esedékességet állít be; `delegate` másik családtagra irányítja az emlékeztetőt.
- Üres emlékeztető-lista esetén üres-állapot üzenet jelenik meg.

**REQ-REM-04 — Eszkalációs ütemező.**
- Nyugtázatlan, esedékes emlékeztető a konfigurált idő után eszkalálódik (ismételt értesítés / felelős-váltás).

**REQ-REM-05 — E-mail értesítési csatorna.**
- Ha a felhasználó preferenciája engedi (REQ-AUTH-07), az értesítés e-mailben is kimegy SMTP-n.
- SMTP-hiba nem blokkolja az InApp-értesítést és nem dobja el az emlékeztetőt.
- Az SMTP-hitelesítő adatok kizárólag env-ből jönnek.

**REQ-REM-06 — InApp értesítési feed.**
- `GET /api/v1/notifications` listázza az értesítéseket típus-ikonnal/címkével és többsoros törzzsel.
- `POST /api/v1/notifications/{id}/read` és `/read-all` olvasottá tesz; az olvasatlan-számláló frissül.
- Ismeretlen `type` érték nem töri el az oldalt (alapértelmezett ikon jelenik meg).
- Az `actionUrl`-re kattintva a UI a megfelelő oldalra navigál.
- A feed retention-folyamat régi bejegyzéseket takarít.

### 3.10 Jegyzetek (NOTE)

**REQ-NOTE-01 — Jegyzet CRUD.**
- Jegyzet létrehozható, megtekinthető, szerkeszthető és törölhető a UI-ról.
- A jegyzet megjelenítése renderelt (`/rendered`) formában is elérhető.
- `Child` szerepkörrel nem jelennek meg a szerkesztő vezérlők (REQ-RBAC-03).

**REQ-NOTE-02 — Jegyzet chunkolás és kereshetőség.**
- Új/módosított jegyzethez `Embed` AI-job jön létre, így a jegyzet szemantikusan kereshetővé válik.
- A jegyzetben rögzített családi döntés később Q&A-val megtalálható (product-vision UC-05).

**REQ-NOTE-03 — Címke- és téma-kapcsolás jegyzetre.**
- `POST/DELETE /api/v1/notes/{id}/tags[/{tagId}]` és `/topics[/{topicId}]` kezeli a kapcsolatokat.

### 3.11 Címkék és témák (TAG)

**REQ-TAG-01 — Címke CRUD és autocomplete.**
- `GET/POST/DELETE /api/v1/tags[/{id}]` működik; a UI beíráskor javaslatot kínál a meglévő címkékből.
- Duplikált címkenév nem hozható létre (normalizált összehasonlítás).

**REQ-TAG-02 — Téma-fa megtekintése és adminisztrációja.**
- `GET /api/v1/topics` hierarchikus témafát ad vissza; az Admin létrehozhat és törölhet témát.
- Használatban lévő téma törlése nem hagy árva kapcsolatot (tiltás vagy kaszkád-kezelés).

**REQ-TAG-03 — Zárt halmazú téma-osztályozás.**
- Az AI-osztályozás kizárólag a létező témafából választ (REQ-AI-07), nem hoz létre spontán új témát.

### 3.12 Gmail-integráció (GMAIL)

**REQ-GMAIL-01 — Gmail-fiók csatlakoztatása OAuth 2.0-val.**
Az e-mail integráció Gmail API-n át történik, nem IMAP-on
([ADR-0004](../decisions/ADR-0004-email-gmail-api.md)).
- `POST /api/v1/sources/gmail/connect` indítja az OAuth-folyamatot; `GET /api/v1/sources/gmail/callback` fogadja a kódot és eltárolja a refresh tokent.
- A tokenek titkosítva/biztonságosan tárolódnak, és soha nem kerülnek logba vagy repóba.
- A csatlakoztatott forrás megjelenik a beállítások oldalon, és `DELETE /api/v1/sources/{id}`-vel lekapcsolható.

**REQ-GMAIL-02 — Szelektív beszívás címke alapján.**
- Csak a konfigurált Gmail-címkével ellátott üzenetek kerülnek be; a teljes postafiók nem szinkronizálódik.
- A beszívott e-mail ugyanazon a feldolgozó pipeline-on megy át, mint egy feltöltött dokumentum (product-vision UC-08).

**REQ-GMAIL-03 — Manuális és ütemezett szinkron.**
- `POST /api/v1/sources/{id}/sync` azonnali szinkront indít; az `EmailIngestionPoller` rendszeresen is futtatja.
- Az ismételt szinkron nem hoz létre duplikált `EmailMessage`/`Document` rekordot.
- Az API-hiba (quota, lejárt token) a forrás státuszában látható, és nem állítja le a többi háttérmunkát.

**REQ-GMAIL-04 — Fontos e-mailek korai felismerése.**
A beérkező e-mail korai fontossági osztályozást kap a teljes feldolgozás előtt
([ADR-0012](../decisions/ADR-0012-classifyemail-korai-fontossag.md)).
- A `ClassifyEmail` job a `Classify` jobtól elhatárolt felelősségű, és konkurens futásra biztonságos.
- A fontosnak ítélt e-mail kiemelten jelenik meg (értesítés/digest), a hírlevél-jellegű nem.

### 3.13 Napi összefoglaló (DIGEST)

Forrás: `docs/contracts/daily-digest-contract.md`, [ADR-0020](../decisions/ADR-0020-daily-digest-backgroundservice.md).

**REQ-DIGEST-01 — Napi digest generálása BackgroundService-ben.**
- A digest egy `BackgroundService` loopban készül (nem Hangfire recurring job), konfigurált napi időpont körül.
- A gép offline időszaka után az aznapi digest a következő indulás után is elkészül, ha még nem ment ki.

**REQ-DIGEST-02 — Digest tartalma.**
A digest a ma/holnap esedékes emlékeztetőket, a következő 7 nap határidőit és
az elmúlt 24 óra új dokumentumait foglalja össze.
- A `notification_feed` payload a kontraktban rögzített szerkezetet követi (szekciónként tételek, `actionUrl`-lel).
- A digest-értesítés `DailyDigest` típussal, saját ikonnal/címkével és többsoros törzzsel jelenik meg a UI-on.

**REQ-DIGEST-03 — Felhasználónkénti RBAC-szűrés.**
- A digest tartalma felhasználónként az adott szerepkör láthatósági szabályai szerint szűrődik (Child csak a hozzá kötött, nem-privát tételeket látja).
- Privát rekord soha nem kerül bele más felhasználó digestjébe.

**REQ-DIGEST-04 — Csendes órák és csatornák.**
- InApp csatorna kötelező; e-mail csak akkor megy ki, ha a felhasználó preferenciája engedi.
- A `quiet_hours` kiértékelése a `DueReminderDispatcher` logikáját használja újra (nincs második implementáció).

**REQ-DIGEST-05 — Üres digest elhagyása és idempotencia.**
- Ha nincs aznapi teendő, a rendszer **nem** küld értesítést, **nem** küld e-mailt, és **nem** ír idempotencia-markert.
- Egy felhasználó egy napra legfeljebb egy digestet kap (`IdempotencyKey` alapú dedup).

### 3.14 Admin, beállítások, audit (ADMIN)

**REQ-ADMIN-01 — Audit log írása.**
- Minden biztonság-releváns esemény (login, sikertelen login, allowlist-elutasítás, szerepkör-változás, törlés, privát rekord hozzáférési kísérlet) audit-bejegyzést kap.
- Titkos adat (token, jelszó, dokumentum-tartalom) **nem** kerül az audit logba (security-privacy §5.3).

**REQ-ADMIN-02 — Audit log böngészés és export.**
- `GET /api/v1/audit-log` szűrhető lista; `GET /api/v1/audit-log/security-events` a biztonsági eseményeket adja; `GET /api/v1/audit-log/export` exportálható formátumot ad.
- A felület csak Admin számára érhető el (REQ-RBAC-01).

**REQ-ADMIN-03 — AI-jobok adminisztrációja.**
- `GET /api/v1/ai-jobs` szűrhető státuszra és job-típusra; `GET /api/v1/ai-jobs/queue-stats` queue-statisztikát ad.
- `POST /api/v1/ai-jobs/{id}/retry` és `/cancel` újraindítja, illetve leállítja a kiválasztott jobot.

**REQ-ADMIN-04 — AI-provider konfiguráció.**
- `GET /api/v1/ai-providers` megmutatja az elérhető providereket és a hatályos privacy-módot.
- A UI-on nem állítható be olyan konfiguráció, amely a `LocalOnly` kaput megkerülné (REQ-AI-01).

**REQ-ADMIN-05 — Rendszerbeállítások megtekintése.**
- `GET /api/v1/settings/system` visszaadja a hatályos, nem-titkos rendszerbeállításokat (modell, limitek, feature flag-ek).
- Titkot (API kulcs, token, jelszó) a végpont soha nem ad vissza.

**REQ-ADMIN-06 — Hangfire dashboard védelme.**
- A Hangfire dashboard csak hitelesített Admin számára érhető el; névtelen hozzáférés tiltott.

### 3.15 Dashboard (DASH)

**REQ-DASH-01 — Aggregált dashboard végpont.**
- `GET /api/v1/dashboard` egy kérésben adja vissza a közelgő határidőket (30 nap), a nyitott feladatokat, a függő javaslatokat és a friss dokumentumokat.
- A widget-ek üres állapota értelmes üzenetet mutat, nem hibát.
- A dashboard családtagonként szűrhető (product-vision UC-04).

**REQ-DASH-02 — Lecsúszott emlékeztetők összesítő.**
- A 14 napnál régebben lecsúszott, nyugtázatlan emlékeztetők külön „lecsúszott” összesítőben láthatóak (product-vision §6).

### 3.16 Üzemeltetés, mentés, egészség (OPS)

**REQ-OPS-01 — Docker Compose alap stack.**
A szállítási cél a Docker Compose ([ADR-0010](../decisions/ADR-0010-compose-first-helm-kivetel.md)).
- `make up` (vagy dokumentált egyetlen parancs) elindítja az API-t, a workert, a frontendet, a PostgreSQL-t (pgvector) és az Ollamát.
- Minden konfiguráció env-változóból jön; a repóban nincs titok.

**REQ-OPS-02 — Health probe-ok és verzió-végpont.**
- `GET /healthz/live` és `GET /healthz/ready` megkülönbözteti az életjelet és a forgalom-fogadási készséget (a `ready` a DB-t is ellenőrzi).
- `GET /api/v1/system/heartbeat` és `/api/v1/system/version` a UI és az üzemeltetés számára ad állapot-, illetve verzióinformációt.

**REQ-OPS-03 — Backup és restore.**
- Létezik futtatható mentő és visszaállító script (adatbázis + dokumentum-fájlok), dokumentált eljárással.
- A visszaállítás egy üres környezetben reprodukálja a teljes állapotot (dokumentumok megnyithatók, keresés működik).

**REQ-OPS-04 — TLS a belső hálózaton.**
- A frontend/API belső CA-val kiállított tanúsítvánnyal, HTTPS-en érhető el a LAN-on (ADR-0003 szerint csak LAN).

**REQ-OPS-05 — Telepítési és üzemeltetési dokumentáció.**
- A `docs/DELIVERY.md` tartalmazza az előfeltételeket, az indítást, a kötelező env-változókat, a frissítés és a mentés menetét.
- Az első indítás (bootstrap admin létrehozásáig) a dokumentáció alapján reprodukálható.

---

## 4. Nem-funkcionális követelmények

### 4.1 Adatvédelem (NFR-PRIV)

| # | Követelmény | Ellenőrzés |
|---|---|---|
| NFR-PRIV-01 | Az alapértelmezett és az MVP-ben egyetlen engedélyezett AI-mód a `LocalOnly`; külső AI-szolgáltató hívása kódszinten tiltott. | `AiPrivacyOptions.PrivacyMode` default `LocalOnly`; provider-factory nem példányosít nem-lokális providert. |
| NFR-PRIV-02 | Semmilyen titok (Google client secret, SMTP jelszó, Gmail refresh token, DB jelszó) nem kerül a repóba; kizárólag env-változó. | Repó-átvizsgálás; `.env` git-ignorálva. |
| NFR-PRIV-03 | A dokumentum-tartalom, a promptok és az embeddingek nem hagyják el a háztartást. | Hálózati kimenő hívás csak Google auth és Gmail API felé (REQ-AUTH-01, REQ-GMAIL-01). |
| NFR-PRIV-04 | Audit log és alkalmazás-log nem tartalmaz dokumentum-tartalmat, tokent vagy jelszót. | security-privacy §5.3 szerinti tiltólista. |
| NFR-PRIV-05 | A felhasználó bármikor törölhet dokumentumot; a törlés a származtatott adatokra (chunk, embedding, összefoglaló) is kiterjed. | REQ-DOC-05. |

### 4.2 Biztonság (NFR-SEC)

| # | Követelmény | Ellenőrzés |
|---|---|---|
| NFR-SEC-01 | Minden API-hiba RFC 9457 ProblemDetails formátumban tér vissza (`type`, `title`, `status`, `detail`, `traceId`). | Egységes exception-handling middleware; 4xx/5xx válaszok ellenőrzése. |
| NFR-SEC-02 | A kifelé adott hibaüzenet nem tartalmaz stack trace-t, SQL-t vagy belső útvonalat Production-ben. | Hibakezelő konfiguráció környezetfüggő részletessége. |
| NFR-SEC-03 | Rate limiting a login- és az AI-végpontokon (`ai` partíció a Q&A/parancs hívásokra), 429 + ProblemDetails válasszal. | security-privacy §3.4, §9.7; `RequireRateLimiting("ai")`. |
| NFR-SEC-04 | A `test-login` Production-ben feltétel nélkül 404; egyébként CSAK Development környezetben, explicit `Auth:TestLogin:Enabled` opt-innel és legalább 32 karakteres, `X-Test-Login-Secret` fejlécben küldött titokkal él; allowlist kötelező, Admin nem kérhető, meglévő nem-bootstrap Admin fiók 403. | ADR-0018 (Elfogadva, 2026-12-28 kiegészítés), REQ-AUTH-05. |
| NFR-SEC-05 | Session cookie HttpOnly + Secure + SameSite; CSRF-védelem az állapotváltó kéréseken. | security-privacy §3.2, §9.3. |
| NFR-SEC-06 | Fájlfeltöltésnél MIME/magic byte validáció, méretlimit és path traversal elleni védelem. | security-privacy §7.2–7.4; REQ-DOC-01, REQ-DOC-04. |
| NFR-SEC-07 | Minden adathozzáférés paraméterezett lekérdezéssel (EF Core) történik; nincs string-konkatenált SQL. | security-privacy §9.1. |
| NFR-SEC-08 | A tool-call token aláírt és lejáró; nem újrajátszható. | REQ-CMD-02. |

### 4.3 Teljesítmény és kapacitás (NFR-PERF)

| # | Követelmény | Cél |
|---|---|---|
| NFR-PERF-01 | Interaktív (nem AI) API-válaszok P95 késleltetése otthoni gépen. | < 500 ms |
| NFR-PERF-02 | Lista- és keresőnézetek lapozottan töltenek, nem húzzák be a teljes adathalmazt. | Oldalméret-limit minden listán. |
| NFR-PERF-03 | Egy átlagos (≤10 oldal) dokumentum teljes AI-pipeline-ja elfogadható időn belül lefut, és közben a UI használható marad. | Aszinkron job, nem blokkoló upload-válasz. |
| NFR-PERF-04 | Az Ollama-hívások konkurenciája korlátozott, hogy egyetlen otthoni GPU/CPU ne telítődjön. | Konfigurált párhuzamossági limit a workerben. |
| NFR-PERF-05 | A rendszer 2–6 felhasználóra és nagyságrendileg 10 000 dokumentumra méretezett. | Index-terv a `docs/database-schema.md` szerint. |

### 4.4 Megbízhatóság és üzemeltetés (NFR-OPS)

| # | Követelmény | Ellenőrzés |
|---|---|---|
| NFR-OPS-01 | A gép nem 24/7 üzemel; minden hosszú futású munka durable queue-n fut és túléli az újraindítást. | REQ-AI-03. |
| NFR-OPS-02 | Egyetlen aktív emlékeztető sem veszhet el: catch-up az első indulás után. | REQ-REM-02, REQ-DASH-02. |
| NFR-OPS-03 | A szállítási forma Docker Compose; Kubernetes/Helm nem kötelező (ADR-0010 termék-kivétel). | REQ-OPS-01, NG-16. |
| NFR-OPS-04 | Strukturált logolás trace-azonosítóval, amely a ProblemDetails `traceId`-jéhez köthető. | mvp-backlog A5. |
| NFR-OPS-05 | Az adatbázis-séma migrációkkal verziózott (EF Core); kézi séma-módosítás tiltott. | mvp-backlog A2. |
| NFR-OPS-06 | Mentés-visszaállítás dokumentált és kipróbált. | REQ-OPS-03. |

### 4.5 Nyelv és használhatóság (NFR-I18N / NFR-UX)

| # | Követelmény | Ellenőrzés |
|---|---|---|
| NFR-I18N-01 | A teljes UI, minden hibaüzenet és a Q&A válaszok magyar nyelvűek. | Nincs angol felhasználói szöveg a felületen. |
| NFR-I18N-02 | A full-text keresés magyar nyelvi konfigurációval fut; az OCR magyar nyelvi csomaggal. | REQ-SRCH-02, REQ-AI-04. |
| NFR-I18N-03 | Nem-magyar dokumentum feltölthető és feldolgozható (nyelvdetektálással), de nincs rá optimalizálás. | REQ-AI-05, NG-14. |
| NFR-UX-01 | A felület mobil-reszponzív (nincs natív app, NG-02). | Fő nézetek kis képernyőn is használhatók. |
| NFR-UX-02 | Minden tesztelendő interaktív elem stabil `data-testid` szelektorral rendelkezik. | `docs/qa/ui-test-scenarios.md` §5 szelektor-leltár. |
| NFR-UX-03 | Minden lista rendelkezik értelmes üres-állapottal és hibaállapottal. | E2E üres-állapot tesztek. |

---

## 5. Traceability

**Jelölések:** `FE` = `frontend/e2e/...`, `FT` = `full_tests/specs/...`.
Az endpoint-oszlop a `src/FamilyOs.Api/Endpoints/` alatti modult, illetve
workers-szolgáltatást nevezi meg.

| REQ-id | Megvalósító modul / végpont | E2E spec |
|---|---|---|
| REQ-AUTH-01 | `AuthModule.cs` — `GET /auth/config`, `POST /auth/login/google` | `FE smoke/auth-flow.spec.ts` (részleges: csak a login-gomb és a redirect) |
| REQ-AUTH-02 | `AuthModule.cs`, `Infrastructure/Auth/AllowlistService.cs` | NINCS E2E |
| REQ-AUTH-03 | `AuthModule.cs`, `Application/Auth/Commands/LoginGoogleCommandHandler.cs` | NINCS E2E |
| REQ-AUTH-04 | `AuthModule.cs` — `GET /auth/me`, `POST /auth/logout` | `FE smoke/auth-flow.spec.ts` |
| REQ-AUTH-05 | `AuthModule.cs` — `POST /auth/test-login` | NINCS E2E (a teszt-réteg használja, de a 404-kaput nem teszteli) |
| REQ-AUTH-06 | `Program.cs` rate limiter + `AuthModule.cs` | NINCS E2E |
| REQ-AUTH-07 | `AuthModule.cs` — `PATCH /auth/me/preferences` | `FE settings/preferences-flow.spec.ts` |
| REQ-RBAC-01 | `Program.cs` policy-k, összes admin-modul; `frontend` roleGuard | `FE rbac/role-guard.spec.ts` |
| REQ-RBAC-02 | `DocumentsModule.cs`, `NotesModule.cs` + query-handler szűrők | `FE documents/documents-privacy.spec.ts` |
| REQ-RBAC-03 | összes listázó query-handler, `DailyDigestRbac.cs` | `FE rbac/role-guard.spec.ts`, `FE notes/notes-security.spec.ts` |
| REQ-RBAC-04 | összes `{id}`-s végpont (row-level ellenőrzés) | `FE documents/documents-privacy.spec.ts` (részleges) |
| REQ-FAM-01 | `FamilyModule.cs` — `/api/v1/family-members` | `FE family/family-flow.spec.ts`, `FT 09-family.spec.ts` |
| REQ-FAM-02 | `UsersModule.cs` — `POST /users/invite`, `DELETE /users/{id}` | NINCS E2E |
| REQ-FAM-03 | `FamilyModule.cs`, `AuthModule.cs` (`FamilyMemberId` kötés) | NINCS E2E |
| REQ-FAM-04 | `DocumentsModule.cs`, `TasksModule.cs`, `DeadlinesModule.cs`, `RemindersModule.cs` szűrők | `FE deadlines/deadlines-flow.spec.ts`, `FE tasks/tasks-flow.spec.ts` (csak szűrő-jelenlét) |
| REQ-DOC-01 | `DocumentsModule.cs` — `POST /documents` | `FE documents/documents-flow.spec.ts`, `FT 01-document-upload-pipeline.spec.ts` |
| REQ-DOC-02 | `DocumentsModule.cs` — `GET /documents` | `FE documents/documents-flow.spec.ts`, `FT 10-ui-smoke.spec.ts` |
| REQ-DOC-03 | `DocumentsModule.cs` — `/{id}`, `/{id}/classification`, `/{id}/text` | `FE documents/documents-flow.spec.ts` (tab-váltás) |
| REQ-DOC-04 | `DocumentsModule.cs` — `GET /documents/{id}/content` | NINCS E2E |
| REQ-DOC-05 | `DocumentsModule.cs` — `DELETE /{id}`, `POST /{id}/reprocess` | `FE documents/documents-flow.spec.ts`, `FT 07-document-reprocess.spec.ts` |
| REQ-DOC-06 | `DocumentsModule.cs` — `/{id}/tags`, `/{id}/topics` | NINCS E2E |
| REQ-DOC-07 | `DocumentsModule.cs` — `POST /documents/{id}/ask` | NINCS E2E |
| REQ-DOC-08 | `DocumentsModule.cs` — `/{id}/text` (kézi korrekció) | NINCS E2E |
| REQ-AI-01 | `Infrastructure.Ai/Options/AiPrivacyOptions.cs`, `Providers/AiProviderFactory.cs` | NINCS E2E |
| REQ-AI-02 | `Infrastructure.Ai/Providers/*`, `AiProvidersAdminModule.cs` | NINCS E2E |
| REQ-AI-03 | `Workers/Services/AiJobScheduler.cs`, `AiJobExecutor.cs`; `AiJobsAdminModule.cs` | `FT 08-admin-ai-jobs.spec.ts` (queue-stats, státusz-szűrés) |
| REQ-AI-04 | `Workers/Services/ExtractTextJobRunner.cs` | `FT 01-document-upload-pipeline.spec.ts` (közvetett: `Done` státusz) |
| REQ-AI-05 | `Workers/Services/DetectLanguageJobRunner.cs` | NINCS E2E |
| REQ-AI-06 | `Workers/Services/SummarizeJobRunner.cs` | `FT 01-document-upload-pipeline.spec.ts` (közvetett) |
| REQ-AI-07 | `Workers/Services/ClassifyJobRunner.cs`; `SuggestionsModule.cs` | `FE suggestions/suggestions-flow.spec.ts`, `FT 06-suggestions.spec.ts` |
| REQ-AI-08 | `Workers/Services/ExtractDeadlinesJobRunner.cs`, `ExtractTasksJobRunner.cs` | `FT 06-suggestions.spec.ts` (közvetett) |
| REQ-AI-09 | `Workers/Services/ExtractFacetJobRunner.cs` | NINCS E2E |
| REQ-AI-10 | `Workers/Services/EmbedJobRunner.cs`, `EmbedBackfillService.cs` | `FT 05-notes.spec.ts` (Embed job ellenőrzés) |
| REQ-AI-11 | `Workers/Services/PipelineOrchestrator.cs` | `FT 01-document-upload-pipeline.spec.ts`, `FT 07-document-reprocess.spec.ts` |
| REQ-AI-12 | eval-harness (ADR-0014) | NINCS E2E |
| REQ-AI-13 | `ai_feedback` séma (ADR-0013), `SuggestionsModule.cs`, `ToolCallsModule.cs` | NINCS E2E |
| REQ-SRCH-01 | `SearchModule.cs` — `POST /search` (`Mode = Filter`) | `FE search/search-flow.spec.ts` (részleges) |
| REQ-SRCH-02 | `SearchModule.cs` (`Mode = Text`) | `FT 02-document-search.spec.ts` (UC02-3) |
| REQ-SRCH-03 | `SearchModule.cs` (`Mode = Semantic`) | `FT 02-document-search.spec.ts` (UC02-4) |
| REQ-SRCH-04 | `SearchModule.cs` (`Mode = Auto`, RRF) | NINCS E2E |
| REQ-SRCH-05 | `SearchModule.cs` (`Mode = Qa`) | `FE search/search-flow.spec.ts` (részleges: találat-megjelenítés; a forrás-hivatkozás nincs ellenőrizve) |
| REQ-SRCH-06 | `SearchModule.cs` — `/search/saved` | NINCS E2E |
| REQ-SRCH-07 | `SearchModule.cs` — `ConversationTurn[]`, clarify | NINCS E2E |
| REQ-SRCH-08 | `Infrastructure.Ai/Tasks/OllamaQuestionAnswererStreaming.cs` | NINCS E2E |
| REQ-SRCH-09 | `frontend` search feature (előzmény-kezelés) | `FE search/search-flow.spec.ts`, `FT 02-document-search.spec.ts` |
| REQ-CMD-01 | `SearchModule.cs` (`Mode = Command`), `ToolCallsModule.cs` | `FE tool-calling/tool-calling-flow.spec.ts` |
| REQ-CMD-02 | `ToolCallsModule.cs` — `/confirm`, `/reject` | `FE tool-calling/tool-calling-flow.spec.ts` (QA-E8-01/02/04/05) |
| REQ-CMD-03 | `ToolCallsModule.cs` — `/confirm-batch` | NINCS E2E |
| REQ-TASK-01 | `TasksModule.cs` — CRUD + `start/complete/cancel` | `FE tasks/tasks-flow.spec.ts`, `FT 03-tasks.spec.ts` |
| REQ-TASK-02 | `DeadlinesModule.cs` — CRUD + `resolve/dismiss` | `FE deadlines/deadlines-flow.spec.ts`, `FT 04-deadlines.spec.ts` |
| REQ-TASK-03 | `SuggestionsModule.cs`, `TasksModule.cs` `/approve`, `DeadlinesModule.cs` `/approve` | `FE suggestions/suggestions-flow.spec.ts`, `FT 06-suggestions.spec.ts` |
| REQ-REM-01 | `RemindersModule.cs` — `POST /reminders` (XOR-validáció) | NINCS E2E |
| REQ-REM-02 | `Workers/Services/DueReminderDispatcher.cs` | NINCS E2E |
| REQ-REM-03 | `RemindersModule.cs` — `/acknowledge`, `/snooze`, `/skip`, `/delegate` | `FE reminders/reminders-flow.spec.ts` (részleges: ack/snooze/skip; a `delegate` nincs tesztelve) |
| REQ-REM-04 | `Workers/Services/EscalationScheduler.cs` | NINCS E2E |
| REQ-REM-05 | `Infrastructure/Notifications/*` (email csatorna) | NINCS E2E |
| REQ-REM-06 | `NotificationsModule.cs`, `Workers/Services/NotificationFeedRetentionJob.cs` | `FE notifications/notifications-flow.spec.ts` |
| REQ-NOTE-01 | `NotesModule.cs` — CRUD + `/rendered` | `FT 05-notes.spec.ts`, `FE notes/notes-security.spec.ts` |
| REQ-NOTE-02 | `NotesModule.cs` + `Workers/Services/EmbedJobRunner.cs` | `FT 05-notes.spec.ts` (UC08-5) |
| REQ-NOTE-03 | `NotesModule.cs` — `/{id}/tags`, `/{id}/topics` | NINCS E2E |
| REQ-TAG-01 | `TagsModule.cs` | NINCS E2E |
| REQ-TAG-02 | `TopicsModule.cs` | NINCS E2E |
| REQ-TAG-03 | `Workers/Services/ClassifyJobRunner.cs` (closed-set téma) | NINCS E2E |
| REQ-GMAIL-01 | `SourcesModule.cs` — `/gmail/connect`, `/gmail/callback`, `DELETE /{id}` | NINCS E2E |
| REQ-GMAIL-02 | `SourcesModule.cs`, `Workers/Services/EmailIngestionPoller.cs` | NINCS E2E |
| REQ-GMAIL-03 | `SourcesModule.cs` — `POST /{id}/sync`; `EmailIngestionPoller.cs` | NINCS E2E |
| REQ-GMAIL-04 | `Workers/Services/ClassifyEmailJobRunner.cs` | NINCS E2E |
| REQ-DIGEST-01 | `Workers/Services/DailyDigestJob.cs`, `DailyDigestOptions.cs` | NINCS E2E |
| REQ-DIGEST-02 | `Workers/Services/DailyDigestContent.cs`; `NotificationsModule.cs` | `FE notifications/notifications-flow.spec.ts` (QA-N-02) |
| REQ-DIGEST-03 | `Workers/Services/DailyDigestRbac.cs` | NINCS E2E |
| REQ-DIGEST-04 | `Infrastructure/Notifications/QuietHours.cs`, `DailyDigestEligibility.cs` | NINCS E2E |
| REQ-DIGEST-05 | `Workers/Services/DailyDigestEligibility.cs` (idempotencia, üres digest) | NINCS E2E |
| REQ-ADMIN-01 | audit-írás az alkalmazás-rétegben | `FT 08-admin-ai-jobs.spec.ts` (részleges: UC11-2/3, csak olvasás) |
| REQ-ADMIN-02 | `AuditModule.cs` — `/`, `/security-events`, `/export` | `FT 08-admin-ai-jobs.spec.ts` (részleges: az `/export` nincs tesztelve) |
| REQ-ADMIN-03 | `AiJobsAdminModule.cs` | `FT 08-admin-ai-jobs.spec.ts` (részleges: a retry/cancel nincs tesztelve) |
| REQ-ADMIN-04 | `AiProvidersAdminModule.cs` | NINCS E2E |
| REQ-ADMIN-05 | `SettingsModule.cs` — `GET /settings/system` | `FT 10-ui-smoke.spec.ts` (`/settings` betölt) |
| REQ-ADMIN-06 | Hangfire dashboard auth (`Program.cs`) | NINCS E2E |
| REQ-DASH-01 | `DashboardModule.cs` | `FE dashboard/dashboard-flow.spec.ts`, `FT 10-ui-smoke.spec.ts` |
| REQ-DASH-02 | `DashboardModule.cs` (lecsúszott összesítő) | NINCS E2E |
| REQ-OPS-01 | `docker-compose.yml`, `Makefile` | NINCS E2E |
| REQ-OPS-02 | `Program.cs` — `/healthz/live`, `/healthz/ready`, `/api/v1/system/heartbeat`, `/api/v1/system/version` | NINCS E2E |
| REQ-OPS-03 | `scripts/backup.sh`, `scripts/restore.sh` | NINCS E2E |
| REQ-OPS-04 | `scripts/init-tls-ca.sh`, nginx konfiguráció | NINCS E2E |
| REQ-OPS-05 | `docs/DELIVERY.md` | NINCS E2E |

### 5.1 E2E-lefedetlen követelmények összefoglalása

**Teljesen lefedetlen: 45 REQ a 85-ből (53%).**

| Terület | Db | REQ-id-k |
|---|---|---|
| Hitelesítés | 4 | REQ-AUTH-02, REQ-AUTH-03, REQ-AUTH-05, REQ-AUTH-06 |
| Család / felhasználó | 2 | REQ-FAM-02, REQ-FAM-03 |
| Dokumentum | 4 | REQ-DOC-04, REQ-DOC-06, REQ-DOC-07, REQ-DOC-08 |
| AI-pipeline | 6 | REQ-AI-01, REQ-AI-02, REQ-AI-05, REQ-AI-09, REQ-AI-12, REQ-AI-13 |
| Keresés | 4 | REQ-SRCH-04, REQ-SRCH-06, REQ-SRCH-07, REQ-SRCH-08 |
| Parancsok | 1 | REQ-CMD-03 |
| Emlékeztetők | 4 | REQ-REM-01, REQ-REM-02, REQ-REM-04, REQ-REM-05 |
| Jegyzet / címke / téma | 4 | REQ-NOTE-03, REQ-TAG-01, REQ-TAG-02, REQ-TAG-03 |
| Gmail | 4 | REQ-GMAIL-01, REQ-GMAIL-02, REQ-GMAIL-03, REQ-GMAIL-04 |
| Napi digest | 4 | REQ-DIGEST-01, REQ-DIGEST-03, REQ-DIGEST-04, REQ-DIGEST-05 |
| Admin | 2 | REQ-ADMIN-04, REQ-ADMIN-06 |
| Dashboard | 1 | REQ-DASH-02 |
| Üzemeltetés | 5 | REQ-OPS-01, REQ-OPS-02, REQ-OPS-03, REQ-OPS-04, REQ-OPS-05 |

**Részlegesen lefedett (a REQ létezik E2E-ben, de nem minden acceptance criterion): 10 REQ.**

REQ-AUTH-01 (csak login-gomb + redirect) · REQ-RBAC-04 (csak dokumentumra) ·
REQ-FAM-04 (csak a szűrő jelenléte) · REQ-AI-04, REQ-AI-06, REQ-AI-08 (csak
közvetetten, a `Done` státuszon át) · REQ-SRCH-01 · REQ-SRCH-05 (a forrás-hivatkozás
nincs ellenőrizve) · REQ-REM-03 (a `delegate` nincs tesztelve) ·
REQ-ADMIN-01/02/03 (csak olvasás; export és retry/cancel nincs tesztelve).

**Kockázat szerint rangsorolt E2E-adósság (javasolt sorrend):**

1. **REQ-AUTH-02 / REQ-AUTH-05** — biztonsági kapu teszt nélkül (allowlist-kikerülés, test-login Production-ben). Legmagasabb kockázat.
2. **REQ-RBAC-02/03 kiterjesztése** — a privát/Child szűrés csak dokumentumra és jegyzetre tesztelt; feladatra, határidőre, emlékeztetőre és keresésre nem.
3. **REQ-REM-02** — a catch-up a termékvízió egyik sikermetrikája („egyetlen emlékeztető sem vész el”), mégis teszteletlen.
4. **REQ-DIGEST-03/05** — RBAC-szivárgás és dupla digest kockázata.
5. **REQ-GMAIL-01…04** — teljes integrációs terület E2E nélkül (a `source.config_json` típushiba korábban éles 500-at okozott).
6. **REQ-OPS-03** — a mentés/visszaállítás nincs automatizáltan verifikálva.

---

## 6. Nyitott kérdések a jóváhagyónak

| # | Kérdés | Miért kell döntés |
|---|---|---|
| OQ-01 | Elfogadható-e, hogy ez a spec **visszafejtett** (a kód és a tervdokumentumok után készült), és a jóváhagyással visszamenőleg is kötelező érvényűvé válik? | Ez határozza meg, hogy a jövőbeli eltérés „bug” vagy „scope-változás”. |
| OQ-02 | Az MVP hatóköre a `docs/mvp-backlog.md` Epic A–M, vagy a `docs/backlog.md`-ben utólag hozzáadott funkciók (tool-calling, napi digest, heti insight-ok, vision-bemenet, AI-feedback) is az MVP részei? | Ezek már implementáltak, de a product-vision nem-cél listája részben ellentmond (NG-07 vs. tool-calling javaslatok). |
| OQ-03 | Az [ADR-0018](../decisions/ADR-0018-test-login.md) 2026-12-28-án Elfogadva státuszba került a megerősített kapukkal (Development-only, opt-in, secret). Megfelel-e a jóváhagyónak, hogy a végpont Development környezetben egyáltalán létezik? | Biztonsági döntés; a maradék kockázat a Development-környezet titokkezelése. |
| OQ-04 | A `test-login` végpont hosszabb távon megmaradjon-e, vagy Playwright OAuth-mockra kell cserélni? | Az ADR-0018 ezt nyitva hagyta; a végpont létezése állandó támadási felület. |
| OQ-05 | Milyen prioritással kell behozni a 45 lefedetlen REQ E2E-tesztjeit? Elfogadható-e az 5.1 szerinti 1–6 sorrend, vagy csak a biztonsági (1–2) tételek kötelezőek az MVP-zárásig? | A minőségi kapu („Playwright E2E zöld a fő user-flow-kra”) jelenleg nem definiálja, mi a „fő user-flow”. |
| OQ-06 | A Q&A pontossági sikermetrika (10-ből 8 helyes, forrással) kötelező átvételi kapu-e, vagy csak irányadó? | Az eval-harness (ADR-0014) létezik, de nincs kapu-státusza. |
| OQ-07 | A Gmail-integráció (REQ-GMAIL-01…04) MVP-követelmény vagy post-MVP? A product-vision UC-08 „későbbi MVP-fázis”-ként írja le, miközben a kód már implementálta. | Ez dönti el, hogy a hiányzó E2E blokkolja-e a szállítást. |
| OQ-08 | A `qwen3-coder:30b` vagy a `llama3.2:3b` az **alapértelmezés** a leszállított Compose-stackben? | ADR-0006 v2 hardverfüggő alapértelmezést ír le; a telepítési útmutatónak egy konkrét értéket kell adnia. |
| OQ-09 | Az `IsPrivate` dokumentum mögötti származtatott adatok (chunk, embedding, összefoglaló) láthatósága: kizárt-e a Q&A/szemantikus keresésből más felhasználónál? | A keresési RBAC-adósság a `docs/backlog.md`-ben nyitott tételként szerepel. |
| OQ-10 | Megőrzési (retention) politika: meddig maradjanak az audit log, a notification feed és az AI-job rekordok? | Jelenleg csak a notification feed takarítása van implementálva. |

---

## 7. Jóváhagyás

| Szerep | Név | Dátum | Státusz |
|---|---|---|---|
| Termékgazda / megrendelő | — | — | **Jóváhagyásra vár** |

A jóváhagyásig ez a dokumentum **DRAFT**. A státusz átírása (`DRAFT` →
`Elfogadva`) kizárólag emberi döntés alapján történhet; agent nem módosíthatja
(CLAUDE.md: „Emberi kapuk: a spec és a kockázatos változások”).
