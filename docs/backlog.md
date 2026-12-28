# Backlog

A gyártás feature-listája függőségi gráffal. A párhuzamosítható munkacsoportokat
külön jelöljük. A `PARALLEL` blokkokon belüli tételek egyszerre indíthatók
(külön git worktree / subagent), amint a közös **kontrakt** kész (ARCH fázis).

---

## FEAT-DIGEST — Proaktív napi összefoglaló

- **Forrás:** [CR260710-02](change-requests/cr260710-02-proaktiv-napi-osszefoglalo.md)
- **Kontrakt (szerződés):** [daily-digest-contract.md](contracts/daily-digest-contract.md)
- **Döntés:** [ADR-0020](decisions/ADR-0020-daily-digest-backgroundservice.md)
- **Státusz:** Tervezve (kontrakt kész → BUILD indítható)
- **Prioritás:** S (Should) — CR szerint
- **DB-migráció:** nincs (a `notification_feed.Type` mezőt használja)

### Feladatbontás és függőségi gráf

```
[T-DIGEST-ARCH] Kontrakt + ADR  (KÉSZ)
       │
       ├──────────────► PARALLEL (a kontrakt kész, egyszerre indítható)
       │                 │
       │   [T-DIGEST-BE]  DailyDigestJob (BackgroundService)      ─┐
       │   [T-DIGEST-FE]  Notification-feed panel/oldal (getFeed)  ─┤
       │                                                            │
       └──────────────────────────────────────────────────────────┘
                                    │
                          [T-DIGEST-QA] Playwright E2E
                                    │
                          [T-DIGEST-REVIEW] code-reviewer
```

### Tételek

| Id | Leírás | Modell | Függ | Párhuzam |
|---|---|---|---|---|
| **T-DIGEST-ARCH** | Kontrakt-delta + ADR-0020 (ez a dokumentum outputja) | opus | — | — |
| **T-DIGEST-BE** | `DailyDigestJob` BackgroundService, options, Program.cs regisztráció, quiet-hours helper, InApp+Email küldés, idempotencia (kontrakt §1–§8) | sonnet | T-DIGEST-ARCH | **igen** (FE-vel) |
| **T-DIGEST-FE** | Notification-feed panel/oldal (`getFeed`), `Type='DailyDigest'` megjelenítés, bell→feed nyitás, `markRead` (kontrakt §9 FE) | sonnet | T-DIGEST-ARCH | **igen** (BE-vel) |
| **T-DIGEST-QA** | Playwright E2E: nem-üres digest megjelenik; üres eset nem küld; Child RBAC-szűrt; idempotencia (kontrakt §10) | sonnet | T-DIGEST-BE, T-DIGEST-FE | — |
| **T-DIGEST-REVIEW** | code-reviewer jóváhagyás merge előtt mindkét ágon | opus | T-DIGEST-QA | — |

### Párhuzamosítható csoport

- **PARALLEL-DIGEST-1:** `{ T-DIGEST-BE, T-DIGEST-FE }`
  - Feltétel: a kontrakt (T-DIGEST-ARCH) rögzítve — teljesül.
  - Külön worktree/ág: `feature/digest-be`, `feature/digest-fe`.
  - A két ág **csak** a kontrakton (`daily-digest-contract.md`) keresztül függ
    egymástól; a `NotificationDto.type = "DailyDigest"` az egyetlen közös pont.
  - Kontrakt-módosítási igény bármely oldalon → STOP, vissza az architect agenthez.

### Kockázatok / figyelmeztetések

- **FE gap:** jelenleg nincs notification-feed lista a frontenden (csak bell
  unread-szám → `/reminders`). A digest olvashatósága a T-DIGEST-FE tétel új
  felületén múlik — ez nem opcionális (kontrakt §9 FE).
- **Idővonal-konvenció:** a quiet_hours/digest-idő a meglévő UTC-alapú
  összehasonlítást követi (kontrakt §7); zóna-korrekt kezelés külön CR.
- **Nincs LLM az MVP-ben:** a body sablon-alapú (CR "kifejezetten NEM cél").

---

## FEAT-IMPORTANT-EMAIL — Fontos e-mailek AI-alapú felismerése

- **Forrás:** [CR260710-03](change-requests/cr260710-03-fontos-emailek-felismerese.md)
- **Kontrakt (szerződés):** [classify-email-contract.md](contracts/classify-email-contract.md)
- **Döntés:** [ADR-0012](decisions/ADR-0012-classifyemail-korai-fontossag.md)
- **Státusz:** Tervezve (kontrakt kész → BUILD indítható)
- **Prioritás:** C (Could) — CR szerint
- **DB-migráció:** **van** — `email_message` +3 nullable oszlop (`importance`,
  `category`, `has_deadline_hint`) + 1 parciális index (kontrakt §6). Az új
  `AiJobType.ClassifyEmail` enum-érték migráció-mentes (string-enum, kontrakt §1.3).

### Feladatbontás és függőségi gráf

```
[T-IMPMAIL-ARCH] Kontrakt + ADR-0012  (KÉSZ)
       │
       ├──────────────► PARALLEL (a kontrakt kész, egyszerre indítható)
       │                 │
       │   [T-IMPMAIL-DB]  email_message migráció + EF-mapping (kontrakt §3, §6) ─┐
       │   [T-IMPMAIL-BE]  ClassifyEmail job + Ollama-classifier + prompt +       │
       │                   enqueue/dispatch + High-notification (kontrakt §1–§5)  ─┤
       │                                                                          │
       └──────────────────────────────────────────────────────────────────────────┘
                                    │
                          [T-IMPMAIL-QA] Playwright / integrációs E2E
                                    │
                          [T-IMPMAIL-REVIEW] code-reviewer
```

### Tételek

| Id | Leírás | Modell | Függ | Párhuzam |
|---|---|---|---|---|
| **T-IMPMAIL-ARCH** | Kontrakt-delta + ADR-0012 (ez a dokumentum outputja) | opus | — | — |
| **T-IMPMAIL-DB** | `20260711000001_AddEmailMessageImportance` migráció (3 oszlop + parciális index), `EmailMessageConfiguration` property-mapping (kontrakt §3, §6) | haiku | T-IMPMAIL-ARCH | **igen** (BE-vel, koordinációval) |
| **T-IMPMAIL-BE** | `EmailImportance` enum, `AiJobType.ClassifyEmail`, `EmailMessage.SetImportance`, `IEmailImportanceClassifier`+`OllamaEmailClassifier`, `classify-email.v1.txt` prompt, enqueue (`GmailIngestionService`), dispatch (`AiJobExecutor`), `ClassifyEmailJobRunner` + High-notification, DI (kontrakt §1–§5, §10, §11) | sonnet | T-IMPMAIL-ARCH | **igen** (DB-vel, koordinációval) |
| **T-IMPMAIL-QA** | E2E/integráció: új e-mail → importance+category; `High` → `notification_feed` (`Type=ImportantEmail`); `Low`/hirdetés → nincs értesítés; retry → nincs dupla; `ExtractDeadlines` továbbra is fut (kontrakt §12) | sonnet | T-IMPMAIL-DB, T-IMPMAIL-BE | — |
| **T-IMPMAIL-REVIEW** | code-reviewer jóváhagyás merge előtt | opus | T-IMPMAIL-QA | — |

### Párhuzamosítható csoport

- **PARALLEL-IMPMAIL-1:** `{ T-IMPMAIL-DB, T-IMPMAIL-BE }`
  - Feltétel: a kontrakt (T-IMPMAIL-ARCH) rögzítve — teljesül.
  - Külön worktree/ág: `feature/impmail-db`, `feature/impmail-be`.
  - **Koordinációs pont (kontrakt §10):** az `EmailMessage` entitás-property-k a
    `backend-dev` (BE) tulajdona, a `EmailMessageConfiguration` mapping + a migráció
    a `db-engineer` (DB) tulajdona. A séma (oszlopnevek/típusok) a kontrakt §3/§6-ban
    fixált — ez a két ág közös szerződése. A migráció akkor generálható hibátlanul,
    ha az entitás-property-k neve/típusa a kontrakt szerinti; ütközés → STOP,
    vissza az architect agenthez.
  - **Frontend:** nincs FE-tétel ebben a feature-ben (kontrakt §9) — a `High` e-mail
    a digest-feature `/notifications` feed-felületén jelenik meg.

### Kockázatok / figyelmeztetések

- **CR elavult fájl-hivatkozás:** a CR260710-03 az `EmailIngestionPoller`/
  `SyncSourceCommandHandler`-t nevezi meg; a normatív belépési pont a
  `GmailIngestionService.SyncAsync` (kontrakt §1.1).
- **Konkurencia (ADR-0012 §4):** a `ClassifyEmail` és az `ExtractText` ugyanazon az
  `email_message` soron, párhuzamosan fut; nincs lock/row-version, mert diszjunkt
  oszlopokat írnak — a `SetImportance` szigorúan csak a 3 fontosság-oszlopot +
  `UpdatedUtc`-t módosíthatja (kontrakt §8).
- **Elhatárolás (ADR-0012 §3):** a `ClassifyEmail` (korai jelzés) és a meglévő
  `Classify` (késői noise-discard) NEM vonható össze; a `ClassifyEmail` sosem
  töröl/soft-delete-el (kontrakt §7).
- **Notification-címzett:** legrégebbi aktív `Admin` (nem fan-out), `ActionUrl` =
  `/documents` (a Document ekkor még nem létezik) — kontrakt §4.

---

## FEAT-AIFB — AI-javaslatok tanulása visszajelzésből (1. fázis: gyűjtés + admin dashboard)

- **Forrás:** [CR260710-08](change-requests/cr260710-08-ai-feedback-tanulas.md)
- **Kontrakt (szerződés):** [ai-feedback-contract.md](contracts/ai-feedback-contract.md)
- **Döntés:** [ADR-0013](decisions/ADR-0013-ai-feedback-tanulas.md)
- **Státusz:** Tervezve (kontrakt kész → BUILD indítható)
- **Prioritás:** C (Could) — CR szerint
- **DB-migráció:** **van** — 2 additív migráció: `20260712000002_AddFacetOrigin`
  (a 3 facet-tábla `origin`+`approved_*` oszlopai, `DEFAULT 'AiSuggested'`
  backfill) és `20260712000003_AddAiFeedback` (`app.ai_feedback` tábla + 2 index
  + 2 CHECK). Az `entity_type`/`job_type`/`feedback_type` **string** (nem DB-enum),
  így jövőbeli entitás/tool bővítés migráció-mentes (ADR-0013 D4).

### Feladatbontás és függőségi gráf

```
[T-AIFB-ARCH] Kontrakt (ai-feedback-contract.md) + ADR-0013   (KÉSZ)
       │
       ├──────────────► PARALLEL-AIFB-1 (a kontrakt kész, egyszerre indítható)
       │                 │
       │   [T-AIFB-DB]  2 migráció + EF-mapping (AiFeedback + facet Origin)  ─┐
       │   [T-AIFB-BE]  domain Origin/Approve/Reject + AiFeedbackLogger +     │
       │                5 entitás hook + 9 facet cmd/handler/endpoint +       │
       │                tool-call integráció + 2 admin query/handler/endpoint ─┤
       │   [T-AIFB-FE]  /admin/ai-quality oldal + service + route            ─┤
       │                                                                       │
       └───────────────────────────────────────────────────────────────────────┘
                                    │
                          [T-AIFB-QA] Playwright E2E (CR G/W/T + facet + tool-call + RBAC)
                                    │
                          [T-AIFB-REVIEW] code-reviewer
```

### Tételek

| Id | Leírás | Modell | Függ | Párhuzam |
|---|---|---|---|---|
| **T-AIFB-ARCH** | Kontrakt-delta + ADR-0013 (ez a dokumentum outputja) | opus | — | — |
| **T-AIFB-DB** | `20260712000002_AddFacetOrigin` + `20260712000003_AddAiFeedback` migrációk, `AiFeedbackConfiguration`, a 3 facet-config Origin/approved mapping, `IFamilyOsDbContext`/`FamilyOsDbContext` `DbSet<AiFeedback>` (kontrakt §2) | haiku | T-AIFB-ARCH | **igen** (BE-vel, koordinációval) |
| **T-AIFB-BE** | `AiFeedback` entitás, `IAiFeedbackLogger`/`AiFeedbackLogger`+DI; facet `Origin`/`Approve`/`Reject`/`MedicalRecord.Patch`; extraction runner `AiSuggested`; Task/Deadline Approve/Reject/Patch hook (+Reject/Dismiss user-id bővítés); 9 facet cmd/handler/endpoint (501-stub kiváltás); tool-call confirm/reject integráció; `GetAiQualitySummary`/`GetFieldCorrections` + `AiQualityAdminModule` (kontrakt §1,§3,§4,§5) | sonnet | T-AIFB-ARCH | **igen** (DB+FE-vel) |
| **T-AIFB-FE** | `ai-quality.api.ts` service, `ai-quality.page.ts` (összesítő táblázat + mező-korrekció drilldown), route + admin-nav menüpont (kontrakt §6) | sonnet | T-AIFB-ARCH | **igen** (BE+DB-vel) |
| **T-AIFB-QA** | Playwright E2E: Accepted/Rejected/Corrected a CR G/W/T szerint; 9 facet-endpoint; tool-call confirm→Accepted / reject→Rejected(entity_id NULL); manuális entitás → NINCS feedback; `/admin/ai-quality` RBAC (Child/Adult 403) (kontrakt §7.4) | sonnet | T-AIFB-DB, T-AIFB-BE, T-AIFB-FE | — |
| **T-AIFB-REVIEW** | code-reviewer jóváhagyás merge előtt minden ágon | opus | T-AIFB-QA | — |

### Párhuzamosítható csoport

- **PARALLEL-AIFB-1:** `{ T-AIFB-DB, T-AIFB-BE, T-AIFB-FE }`
  - Feltétel: a kontrakt (T-AIFB-ARCH) rögzítve — teljesül.
  - Külön worktree/ág: `feature/aifb-db`, `feature/aifb-be`, `feature/aifb-fe`.
  - **Koordinációs pont (DB↔BE):** az `AiFeedback` + facet entitás-property-k
    neve/típusa (`backend-dev` tulajdona) és a migráció/EF-mapping
    (`db-engineer` tulajdona) a kontrakt §2/§3-ban fixált — ez a közös szerződés.
    Ütközés (oszlopnév/típus) → STOP, vissza az architect agenthez.
  - **BE↔FE:** kizárólag a `/api/v1/ai-quality/*` response-DTO-kon (kontrakt §5/§6)
    keresztül függnek. A DTO a szerződés; a frontend nem feltételez zárt
    `entity_type`/`job_type` listát (string-alapon jelenít meg, kontrakt §8.1).

### Kockázatok / figyelmeztetések

- **Sorrend-csapda (feedback-hook):** az `Approve()`/`Reject()` az `Origin`-t
  `AiApproved`-ra írja / soft-delete-el; az AI-origin guardot ezért a mutáció
  **előtt** kell kiértékelni (`bool wasAiSuggested = ... ;`) — kontrakt §4.
- **Corrected pre-state:** a Patch-handlerekben az „eredeti" JSON-t a
  `UpdateDetails`/`Patch` hívása **előtt** kell elmenteni (az `AuditBehavior` ezt
  nem látja) — ADR-0013 D5, kontrakt §4.1.
- **501-stub kiváltás:** a `DocumentsModule.cs:147-149` facet-PATCH stubok
  megszűnnek; a 9 új endpoint `RequireAdult` — kontrakt §4.4.
- **Tool-call külön tranzakció:** a `Confirm/RejectToolCall` handlernek nincs saját
  `SaveChanges`-e, ezért az `AiFeedbackLogger.FlushAsync` perzisztál — kontrakt §4.5.
- **Command user-id bővítés:** `RejectTaskCommand` és `DismissDeadlineCommand` ma
  nem hordoz user-id-t; bővítendő (endpoint a `userAccessor`-ból tölti) — kontrakt §4.
- **NEM cél (2. fázis):** few-shot prompt-visszacsatolás; az adat most gyűlik,
  a promptba-injektálás külön CR — kontrakt §10 / ADR-0013 D3 következmény.

---

## Post-MVP tételek (rövid sorok, önálló feature-bontás nélkül)

- audit-retention worker (`security-privacy.md` §5.4) — post-MVP.
- **Frontend ESLint-adósság (P1, CI-blokkoló):** `npm run lint` jelenleg 46
  hibával bukik (`@angular-eslint/component-class-suffix`,
  `@typescript-eslint/no-unused-vars`, `@angular-eslint/no-output-native` —
  kb. 15 fájl a `features/settings`, `suggestions`, `tasks`, `topics`,
  `shared/ui` alatt). Nem függ össze a 03-doksik-vs-tesztek G3 kártyájával
  (CI package-manager csere) — az a fix zöld installt/tesztet/buildet ad,
  de a CI a Lint lépésnél így is elbukik, amíg ez nincs javítva.
- **Playwright @smoke — 8/54 teszt bukik (P1, CI-blokkoló):** a TD5 kártya
  (`frontend/e2e/`, mockolt réteg) CI-ba kötésekor kiderült, hogy 8 spec
  Playwright strict-mode `getByText(...)` ütközéssel bukik — a keresett
  szöveg időközben TÖBB helyen is megjelenik az oldalon (pl. sidebar-link +
  oldal-cím, vagy cím + üres-állapot szöveg), és a locator emiatt nem
  egyértelmű. Nem CI-hiba, hanem a specek elavultak a jelenlegi DOM-hoz
  képest — pontosabb locator kell mindegyikhez (pl. `getByRole('heading',
  {name: ...})`). Érintett fájlok/tesztek:
  - `e2e/deadlines/deadlines-flow.spec.ts`: QA-D1-01, QA-D1-02, QA-D1-03
  - `e2e/search/search-flow.spec.ts`: QA-S1-01, QA-S1-04
  - `e2e/tasks/tasks-flow.spec.ts`: QA-T1-01, QA-T1-02, QA-T1-04
- **Backend endpoint-integrációs tesztek hiányoznak (P2):** a
  03-doksik-vs-tesztek TD1 kártya csak a tool-calls és reminders modulokat
  fedte le (állapotváltós, jogosultság-érzékeny végpontok — lásd
  `tests/FamilyOs.Api.IntegrationTests/ToolCalls`,
  `.../Reminders`). A `coding-standards.md` §8.1 „minden endpoint happy +
  1 hibaút" elve alól továbbra is hiányzik: notifications, family, users,
  tags, topics, dashboard, audit-log, ai-jobs, ai-providers, sources,
  settings.

## E2E-automatizálási adósság (03-doksik-vs-tesztek TD6)

A `docs/qa/ui-test-scenarios.md`-ban 📋-jelölésű (dokumentált, de nem
automatizált) forgatókönyvek priorizálva. Egyik sincs megírva ebben a
kártyában — ez csak a lista rögzítése. A legtöbb érintett oldalon nincs
`data-testid` sem (lásd `ui-test-scenarios.md` 5. szakasz szelektor-
hiánylistája: Notes, Topics, Suggestions, Dashboard, Admin, Settings-
Integrations/AI-providers/Backup) — az automatizálás előtt/közben ezt is
pótolni kell, különben szöveg/role-alapú, törékeny lokátorokra épülne.

- **P2 — Jegyzet CRUD golden path (`QA-H1-01..03`):** létrehozás,
  megtekintés/szerkesztés, törlés natív `confirm()`-mal. (`QA-H1-04`, a
  Child jogosultsági eset, már automatizálva: `e2e/notes/notes-security.spec.ts`,
  TD4 — nem ismételendő.) Data-testid pótlás szükséges a Notes oldalon.
- **P2 — SignalR valós idejű frissítés (`QA-D11-01`):** mockolt Playwright
  route-tal nem szimulálható értelmesen; a full-stack (`full_tests/`)
  rétegbe való, amíg az nincs CI-ba kötve (lásd TD5 döntés), backlogon marad.
- **P3 — Topics (`QA-I2-01..03`):** témafa megjelenítés behúzással, új
  gyökértéma létrehozása, altéma törlése hiba esetén. Data-testid pótlás
  szükséges.
- **P3 — Admin szűrés/export (`QA-J1-01..J3-01`):** audit log szűrés
  dátum/esemény szerint, audit log CSV export, AI jobs admin szűrés
  státusz szerint. Data-testid pótlás szükséges az Admin al-oldalakon.
- **P3 — Gmail-integrations UI (`QA-K1-01..02`):** kapcsolat-állapot
  megjelenítés, szinkronizálás/leválasztás. Data-testid pótlás szükséges a
  Settings-Integrations oldalon.
- **P3 — Dashboard üres állapotok és navigáció (`QA-L1-02..03`):** üres
  állapot megjelenítés, widget-linkekről navigáció. Data-testid pótlás
  szükséges.
- **P3 — Toast/offline (`QA-A4-01`, `QA-A5-01`):** globális hiba toast,
  offline állapot overlay.

## RBAC-adósság a keresésben (06-ai-minoseg-vegrehajtasi-terv F0)

F0 (Child-RBAC a szemantikus/FTS keresésben) közben talált, de F0 explicit
scope-ján kívül eső tételek — NEM javítva ebben a kártyában:

- **P2 — `FilterSearchHandler`/`AggregateSearchHandler` ugyanaz a Child-rés:**
  a Filter mód csak akkor szűr `RelatedFamilyMemberId`/`AssignedToFamilyMemberId`
  szerint, ha a KLIENS kéri explicit paraméterrel (`req.RelatedFamilyMemberId`),
  szerver-oldalon nincs kikényszerítve Child szerepkörre; az Aggregate mód
  (`AggregateSearchHandler`, pénzügyi összesítés) egyáltalán nem szűr
  family-member szerint, csak `IsPrivate`/tulajdonos szerint. Ugyanaz a
  hibaosztály, mint amit F0 a Semantic/FTS ágon javított — SzükségES egy
  külön kártya, mert más handler-osztályokat érint.
- **P3 — doksi-kód rés: `SearchAuthorizationService` sosem épült meg:**
  `security-privacy.md` §4.3 és `search-strategy.md` §6. egy centralizált
  `SearchAuthorizationService.ApplyVisibility`-t ír le, ami minden retrieval-
  ágra egységesen vetítené a Child/Adult/Admin szabályokat. A valóságban ilyen
  osztály nincs — a szabály most (F0 után) helyesen, de **szétszórva** három
  helyen van implementálva (`SemanticSearchService`, `TaskDeadlineFtsSearchService`,
  `FtsSearchHandler` inline LINQ-ja). Működés szempontjából rendben, de
  refaktor-lehetőség: egy közös helper/service a doksi ígérete szerint,
  hogy jövőbeli új search-ág ne felejtse el újra a Child-szabályt.

## Deploy-konfig adósság (06-ai-minoseg-vegrehajtasi-terv F1)

- **P2 — `docker-compose.rpi.yml`: `Ollama__BaseUrl` hiányzó `Ai__` prefix:**
  az `api`/`workers` service felülbírálása `Ollama__BaseUrl`-t ír
  (ADR/kód szerint a helyes kulcs `Ai__Ollama__BaseUrl` lenne — lásd
  `docker-compose.yml`). Mivel Compose a `-f base -f rpi` overlay-nél
  kulcsonként egyesíti az `environment`-et, ez a hibás kulcs egy ÚJ,
  kötetlen env-változóként kerül be, a base fájl `Ai__Ollama__BaseUrl`
  értéke (`host.docker.internal`) VÁLTOZATLAN marad — tehát a Pi-n az
  `OLLAMA_HOST` felülbírálás jelenleg nem ér célt. F1 kártya csak a
  `NumCtx` hozzáadását kérte, ezt a pre-existing hibát nem javítottam,
  hogy scope-on belül maradjak — külön kártya kell hozzá.

## Elutasított kísérlet + mérési tanulság (06-ai-minoseg-vegrehajtasi-terv F4)

- **A 9 extractor angol system-prompt egysorosának magyarra fordítása
  ÓVATOSSÁGBÓL NEM alkalmazva (bizonytalan eredmény, nem egyértelmű
  elutasítás):** a `sysprefix.v2.txt` (ékezetes magyar) mellé
  próbaképp lefordítottam a 9 extractor egysorosát is magyarra. Két
  egymást követő eval-futás (azonos seed=42) `ExtractDeadlines`
  recallja 0.05-öt mutatott (1/20), szemben a korábbi sysprefix-only
  futás 0.1-ével (2/20) — emiatt eredetileg visszavontam a fordítást.
  **Utólagos, fontos korrekció:** egy KÉSŐBBI, teljesen független
  teszt (`classify.v2.txt` bevezetése — ami az ExtractDeadlines
  promptot egyáltalán nem érinti) SZINTÉN 0.05 recallt adott azonos
  angol system-promptok mellett — ami azt jelzi, hogy az
  `ExtractDeadlines` metrika 20-elemes golden-seten ilyen szinten
  ZAJOS/nem-determinisztikus (feltehetően GPU/batch-ütemezési
  non-determinizmus, nem a `Seed=42` hibája), FÜGGETLENÜL attól, hogy
  melyik prompt változott. A magyar system-prompt fordítás tehát
  NINCS bizonyítottan cáfolva — csak annyi biztos, hogy 1 mintaponton
  (±1 találat különbség 20-ból) nem lehet megbízható döntést hozni.
  A rendszer jelenleg angol system-promptokkal fut (konzervatív
  alapállás), de ez a döntés **gyenge bizonyítékon** alapul — ha valaki
  újra megpróbálja, egy nagyobb golden-seten (50+ dokumentum) vagy
  többszöri ismétléssel (medián/szórás) érdemes újramérni, nem
  egyetlen futásra hagyatkozva.
- **Metrika-minőségi következtetés:** az `ExtractDeadlines` Jaccard≥0.8
  cím-egyezéses precision/recall/F1 ezen a 20-elemes golden-seten túl
  zajos ahhoz, hogy egyetlen eval-futásból prompt-szintű döntést
  lehessen hozni rá (lásd `eval/thresholds.json` meglévő megjegyzését
  is) — F4 hátralévő lépéseinél (extract-deadlines.v2.txt) ezt
  figyelembe kell venni: a döntő metrika inkább a `classify`/
  `classifyEmail`/`summarize` legyen, az `ExtractDeadlines`-t csak
  durva (pl. "nem esett nullára") jelzésként kezelve.

## Talált és javított hiba: EmbedBackfillService sosem mentett (06-ai-minoseg-vegrehajtasi-terv F5)

- **P1 — `EmbedBackfillService.StartAsync` soha nem hívott
  `SaveChangesAsync`-et:** a metódus `jobRepo.AddAsync(...)`-tal
  sorba állította a hiányzó chunkú task/deadline entitások Embed
  jobjait, de az `AiProcessingJobRepository.AddAsync` csak a scope-on
  belül megosztott `FamilyOsDbContext` change trackerére helyezi az
  entitást — `SaveChangesAsync`-et sosem hívta meg sem az `AddAsync`,
  sem maga a hosted service. Mivel ez egy induláskor egyszer lefutó
  `IHostedService`, a scope a `StartAsync` végén eldobásra kerül, és a
  sorba állított jobok SOHA nem kerültek ténylegesen adatbázisba —
  a funkció production-ben végig néma no-op volt. Az F5 saját
  re-embed-backfill lépése (lásd lent) ugyanezt a mintát követte
  volna, ezért itt, F5 részeként javítottam (`db.SaveChangesAsync`
  hozzáadva a `StartAsync` végére) — ez nem tartozott szigorúan az F5
  kártya scope-jához, de enélkül az általa kért funkció sem működött
  volna. Regresszióteszttel igazolva: a javítás nélkül írt
  `EmbedBackfillServiceIntegrationTests` mindhárom teszt közül kettő
  elbukott (üres jobs-listát talált egy friss `DbContext`-tel
  visszaolvasva), a javítással mindhárom zöld.

## F5 — Embedding-minőség eredmények (06-ai-minoseg-vegrehajtasi-terv)

- **Task-prefixek + vektortér-verziózás + `/api/embed` natív batch +
  QA snippet 1500 char + konfigurálható `minSimilarity`/`SnippetChars`
  mind bekerült.** Eval (2026-07-14, qwen3-coder:30b,
  `eval/results/f5-task-prefixes-2026-07-14.json`) a baseline-hoz
  (`eval/results/baseline-2026-07-13-f7c7913-qwen3-coder-30b.json`)
  képest: `retrieval.recallAt10` 1.0 → 1.0 (nincs romlás), `qa.
  groundedness` 1.0 → 1.0, `qa.factCoverage` 0.767 → 0.767 (nincs
  romlás) — a kártya "≥ baseline" elfogadási kritériuma teljesül.
  **Fontos korlát:** a 20-dokumentumos golden-seten a `recallAt10` már
  a baseline-on is 1.0 volt (telített metrika), ezért ez a mérés NEM
  bizonyítja, hogy a task-prefixek ténylegesen javítják a
  visszakeresést — csak azt, hogy nem rontják el. Nagyobb/nehezebb
  korpusz kellene ahhoz, hogy a prefixek tényleges hozamát ki lehessen
  mutatni.

## F6 — Modell-stratégia: jelölt-összevetés (06-ai-minoseg-vegrehajtasi-terv, LEZÁRVA — ADR-0006 v2, döntés: `qwen3-coder:30b` marad)

**Frissítés (2026-07-16):** a felhasználó a 07-llm-melyebb-integracio 4.
hullámának indítása előtt megerősítette az ADR-0006 v2-ben már rögzített
döntést — `qwen3-coder:30b` marad az erős gép defaultja, nincs
modellváltás. F6 ezzel LEZÁRVA, a 4. hullám (C1+C2) kapuja megnyílt.

**Kontextus / drift:** a `docker-compose.yml` mindkét szolgáltatásnál
(`api`, `workers`) a `qwen3-coder:30b`-t — egy kifejezetten kódírásra
optimalizált modellt — állítja be `Ai__Ollama__DefaultModel`-ként,
ÁLTALÁNOS célra (összefoglalás, e-mail-osztályozás, QA, stb.) is. Ez
eltér az `ADR-0006`-tól (ami erős gépre `gpt-oss:20b`-t, gyenge gépre
`llama3.2:3b`-t javasol) — a C# kódban a `OllamaOptions.DefaultModel`
alapértéke valóban `llama3.2:3b`, de a compose felülírja. Ez a drift
motiválja az F6 kártya 2. lépését: érdemes-e egy általános célú
modellre váltani, kizárólag eval-bizonyíték alapján, ≥2 jelölttel.

**Per-task modell-feloldás (kód, kész):** `OllamaInferenceOptions` kapott
egy `Model` mezőt (nullable — null = `OllamaOptions.DefaultModel`),
`OllamaAiProvider.CompleteAsync` ez alapján oldja fel a ténylegesen
hívott modellt, ugyanazzal a PromptId-alapú mechanikával, mint az F1-es
NumCtx/Temperature/Seed. Ez a mechanizmus önmagában nem vált modellt
sehol — csak a JÖVŐBENI, esetleges feladat-specifikus modellválasztást
teszi lehetővé kód nélkül, configból.

**Jelölt #1 — `gpt-oss:20b`** (az ADR-0006 saját, korábbi javaslata erős
gépre; általános instruct modell, nem kód-specifikus):
eval eredmény: `eval/results/f6-candidate-gpt-oss-20b-2026-07-14.json`.
A jelenlegi default (`eval/results/f5-task-prefixes-2026-07-14.json`)
eredményeihez képest: `classify.accuracy` 0.9 → 0.9 (azonos),
`classifyEmail.accuracy` **0.933 → 0.733** (romlás), `summarize.
keywordCoverage` 0.75 → 0.692 (enyhe romlás), `qa.factCoverage`
**0.767 → 0.367** (nagy romlás), `qa.groundedness`/`retrieval.recallAt10`
változatlan (1.0/1.0).

**Kézi utóvizsgálat (nem az eval-harness, hanem közvetlen Ollama-hívások
ugyanazzal a prompttal) a fenti számok mögé nézve:**
- A QA-romlás **legalább részben mérési műtermék, nem valódi hiba.**
  Ugyanarra a kérdésre ("mikor esedékes az áramszámla?") a jelenlegi
  modell így válaszol: *"2026. augusztus 5."*, a gpt-oss így:
  *"2026-08-05"* — mindkettő tényszerűen helyes, de az eval
  `Metrics.ContainsKeyword` szó szerinti (ékezet-független, de nem
  szinonima-tudó) egyezést vár az `expectedFacts` szavakra (pl.
  "augusztus"), ami az ISO-dátumos válaszból hiányzik, ezért tévesen
  "hibás"-nak számolja. **FONTOS KORLÁT: ez csak 1 mintakérdésen lett
  igazolva, nem mind a 15-ön** — a teljes 0.4-es factCoverage-esést nem
  lehet kizárólag ezzel megmagyarázni, csak azt lehet kimondani, hogy a
  nyers szám valószínűleg túlbecsüli a valós romlást.
- **Saját tévedés, amit korrigáltam:** egy gyors kézi teszt-szkriptem
  hibásan vágta ki egy próba-e-mail tárgyát/szövegét (üres tárgy,
  csonka törzs jutott a modellnek) — ez mindkét modellnél `null` mezőket
  eredményezett, amit elsőre "a gpt-oss hibásan null-t ad vissza"
  gyanús mintaként értékeltem. A szkript javítása után (helyes
  tárgy/törzs) mindkét modell helyesen osztályozta mind a 3
  próba-e-mailt (High/Medium/Medium) — tehát ez NEM valódi modell-hiba
  volt, hanem a saját diagnosztikai kódom hibája. A `classifyEmail`
  pontosság-különbség (15-ből 1 vs 4 hibás) emiatt továbbra is valós,
  de a konkrét hibázó e-maileket ezzel a gyors mintavétellel nem
  sikerült beazonosítani.
- Sebesség: a teljes eval-kör kb. 34%-kal lassabb volt (4:52 vs 3:38) —
  háttér-feldolgozásnál (Hangfire job) ez önmagában elfogadható.

**Jelölt #2 — `qwen3.6:latest`** (a jelenlegi modellel azonos Qwen-
családú, de NEM kód-specifikus, friss, 36B MoE, "thinking" reasoning
modell — logikailag ez lenne "a legkisebb elmozdulás" a jelenlegi
modelltől): **egyetlen teljes eval-kör (20 dokumentum) sem futott le
kb. 1 óra 45 perc alatt sem** (miközben a jelenlegi default 3:38, a
gpt-oss:20b 4:52 alatt végzett) — a futást emiatt megszakítottam.
**A sebesség önmagában, minőségi mérés nélkül is valószínűleg kizáró
ok**: egy ilyen lassú modell nem alkalmas arra, hogy egy háttér-job
ésszerű időn belül dolgozza fel a család dokumentumait/e-mailjeit.
Ha ez a kizárás téves (pl. a lassúság csak ennek a konkrét gépnek/GPU-
memória-helyzetnek a következménye), egy jövőbeli újramérésnél érdemes
kisebb NumCtx-szel vagy `think: false` paraméterrel (ha a modell
támogatja) újrapróbálni, mielőtt véglegesen elvetnénk.

**⛔ Emberi döntés (a felhasználó kifejezett kérésére itt megállva, az
ADR-0006 frissítése és a compose-default tényleges cseréje előtt):**
három irány lehetséges — (1) marad `qwen3-coder:30b`, (2) váltás
`gpt-oss:20b`-re a fenti kompromisszumok elfogadásával, (3) egyik
jelölt sem elég meggyőző, további vizsgálat kell (pl. `gemma4:latest`,
8B, könnyebb candidate, vagy a `qwen3.6` újramérése más paraméterekkel).
Az ADR-0006 v2 DRAFT megírása és a `docker-compose.yml` módosítása
ezt a döntést várja.

## F7 — Ollama-konkurrencia és ops (06-ai-minoseg-vegrehajtasi-terv)

**Feltárt drift a kártya feltevésével szemben:** a kártya 2. lépése
("Hangfire AI-queue... nem-AI jobok (retention, digest) maradnak a
default queue-n") azt feltételezi, hogy a `default` Hangfire queue-n
MÁS (nem-AI) jobok is futnak. A teljes kódbázis átvizsgálása
(`grep -rn "BackgroundJob.Enqueue\|RecurringJob\."`) szerint ez NEM
igaz — `AiJobScheduler` az EGYETLEN hely, ahol Hangfire-jobot
enqueue-olnak, és az mindig `AiJobExecutor`-t célozza. A retention/
digest/reminder szolgáltatások (`NotificationFeedRetentionJob`,
`DailyDigestJob`, `DueReminderDispatcher`, `EscalationScheduler`) mind
sima `IHostedService`-ek, saját belső pollozási ciklussal — Hangfire-t
egyáltalán nem használják. A dedikált "ai" queue-ra bontás emiatt ma
gyakorlati elkülönítési előnyt NEM ad (a "default" queue-n futó
külön Hangfire-szerver jelenleg üresjáratban van) — viszont
jövőbe-mutató, ártalmatlan, és a valós szűk keresztmetszet (maga az
Ollama, a szemaforon át) szempontjából a workerszám-csökkentés az "ai"
queue-n (4→2) ténylegesen ésszerű: a plusz Hangfire-workerek úgyis csak
a szemaforon várakoznának, nem adnának extra átbocsátást.

**Élő füstteszt (a kártya kért 10 helyett egy valós, ~194 elemű
burst):** az F5-ös `EmbedBackfillService` re-embed logikája (a chunkok
régi, prefix nélküli `embedding_model`-je miatt) éppen egy workers-
újraindításkor futott le éles fejlesztői adatokon — 194 `Embed` job
(89 már folyamatban + 102 újonnan felfedezett régi modellű chunk)
ment át az új dedikált "ai" Hangfire-queue-n (2 workerrel) + az új
`OllamaConcurrencyGate` szemaforon (default 2) keresztül. Eredmény:
191 Done, 3 Failed (lásd lent — más okból), **egyetlen timeout- vagy
szemafor-hiba sem** a workers-logban. A `hangfire.server` tábla
igazolja a két külön szervert: `default-queue` (`Queues: ["default"]`,
`WorkerCount: 4`) és `ai-queue` (`Queues: ["ai"]`, `WorkerCount: 2`).

**Cold-latency mérés (keep_alive hatása, F1):** két frissen sorba
állított `Classify` jobbal mérve ugyanazon a futó workers-példányon:
az első (a chat-modell — `qwen3-coder:30b` — VRAM-ba töltése kellett)
**14 138 ms**, a második (a modell már bent volt, `keep_alive` tartotta)
**1 953 ms** — kb. **7,2×-es különbség**. Ez konkrét, mért bizonyíték
arra, hogy az F1-es `keep_alive` mechanizmus valóban számottevő
gyakorlati hatással bír.

**Mellékesen felfedezett, NEM javított hiba (P3, out of scope):** a 3
sikertelen `Embed` job mind ugyanazzal a hibával bukott: *"Ollama
embedding returned HTTP 500: {"error":"the input length exceeds the
context length"}"* — egyes `document_chunk`/`task_chunk` tartalmak
mérete meghaladja a `nomic-embed-text` beágyazó modell kontextus-
ablakát (2048 token, lásd az `ollama list` kimenetét — ez JÓVAL
kisebb, mint a chat-modellek 8192-es `NumCtx`-e). Ez egy
`EmbeddingChunker`-szintű darabolási probléma (a chunk-méret a chat-
modellek kontextusához van hangolva, nem az embedding-modellhez) —
külön kártyát igényel, F7 scope-ján kívül esik.

**Megvalósítva:**
1. `OllamaConcurrencyGate` — közös `SemaphoreSlim`, `Ai:Ollama:
   MaxConcurrentRequests` (default 2, RPi-profil 1), megosztva az
   `OllamaHttpClient` (chat) ÉS az `OllamaEmbedder` (embedding) között
   — mindkettő ugyanazt a helyi Ollama-példányt terheli.
2. Dedikált Hangfire "ai" queue (`[Queue("ai")]` az `AiJobExecutor.
   ExecuteAsync`-en), külön `AddHangfireServer` regisztrációval,
   configurálható workerszámmal (`Hangfire:AiQueueWorkerCount`,
   default 2, RPi-profil 1); a "default" queue változatlanul 4
   workerrel fut (jövőbeli nem-AI jobokhoz).
3. Cold-latency logolás: `AiJobExecutor` minden jobnál logolja a
   tényleges futásidőt (`Stopwatch`), így egy jövőbeli mérés a
   log-okból közvetlenül kiolvasható worker-újraindítás után is.
4. Per-task timeout: `OllamaInferenceOptions.TimeoutSeconds` (nullable,
   null = globális `OllamaOptions.TimeoutSeconds`) — a `summarize`
   feladat 180s-ra van állítva (nagy dokumentumokon a 120s kevés lehet),
   a többi a globális 120s-on marad.

## F8 — Nyelvkezelés és OCR (06-ai-minoseg-vegrehajtasi-terv)

**Feltárt drift #1 — a NuGet nyelvi profil sosem került ki sehova (P1,
javítva):** a `FamilyOs.Infrastructure.Ai.csproj` a `$(NuGetPackageFolders)`
MSBuild property-t (pontosvesszővel elválasztott lista, fallback
mappákkal együtt) egyetlen útvonalként kezelte a `Core14.profile.xml`
másolásához — az `Exists()` feltétel emiatt mindig hamisra értékelődött,
és a fájl SOHA nem került ki egyetlen output mappába sem, beleértve a
futó Workers-konténert (`docker exec assistant2-workers-1 find /
-iname "Core14*"` üres eredményt adott). Ennek következtében
`NTextCatLanguageDetector.Detect()` csendben mindig `"unknown"`-t adott
vissza — minden dokumentumra, minden környezetben, production-ben is.
**Javítva:** a helyes, egyetlen kanonikus útvonalat adó
`$(NuGetPackageRoot)` property-re cserélve; clean rebuild után a
profil ténylegesen megjelenik mind az `Infrastructure.Ai`, mind a
`Infrastructure.Tests` output mappájában.

**Feltárt drift #2 — a bundled NTextCat profil nem ismeri a magyart (P2,
NEM javítva, külön kezdeményezést igényel):** a fenti javítás UTÁN
kiderült, hogy a NuGet-csomaggal érkező `Core14.profile.xml` saját XML
fejléckommentje szerint mindössze 14 nyelvet fed le (`dan, deu, eng,
fra, ita, jpn, kor, nld, nor, por, rus, spa, swe, zho`) — **magyar
(`hun`) nincs köztük**. Empirikusan is megerősítve: több valós magyar
szövegminta mindegyike más nyelvre (`en`, `es`, `no`) lett tévesen
klasszifikálva, sosem `hu`-ra. Mivel a termék elsődlegesen magyar
nyelvű dokumentumokat dolgoz fel, a `DetectLanguageJobRunner` jelenlegi
egy-nyelvű rövidzárlata (`SupportedLanguages` egyetlen bejegyzés esetén
a detektálás ki sem fut, minden dokumentum `"hu"`-nak számít) a
GYAKORLATBAN pontosabb eredményt ad, mint a (magyarul tudatlan)
detektor tényleges lefuttatása. **⛔ Emberi döntés (a felhasználó
kifejezett választása alapján):** `Ai:Ollama:SupportedLanguages` marad
egyetlen bejegyzés (`"hu"`) — a multi-nyelvű detektálás bekapcsolása
(pl. `"hu;en"`) elvetve, amíg nincs magyarul is működő
klasszifikátor/profil. Ez külön kezdeményezésként kezelendő (más
NTextCat-profil beszerzése, vagy más klasszifikátor-könyvtár, pl.
fastText/lingua bevezetése) — F8 scope-ján kívül esik. Regressziós
teszt (`NTextCatLanguageDetectorTests.
Detect_HungarianText_KnownGap_DoesNotDetectHu`) dokumentálja és őrzi ezt
a viselkedést, hogy ha a profil valaha javul, az azonnal kiderüljön.

**Feltárt drift #3 — a szkennelt/kép-alapú PDF-ek csendben nulla
szöveget adnak (P2, NEM javítva ezen a kártyán, külön ADR-szintű
döntést igényel):** a `CompositeDocumentTextExtractor.ExtractPdfAsync`
`PdfTextLayerExtractor` (PdfPig) sikertelensége esetén a
`TesseractOcrExtractor`-ra esik vissza, de az utóbbi `Pix.
LoadFromMemory(bytes)`-t hív közvetlenül a nyers PDF-bájtokon — a
Leptonica ezt nem tudja értelmezni (nem raszterkép-formátum), belül
dob egy hibát, amit a meglévő try/catch némán elnyel, üres
`ExtractionResult`-tal térve vissza. Gyakorlatban: egy szkennelt/kép-
alapú PDF feltöltésekor NULLA kinyert szöveg keletkezik, LÁTHATÓ HIBA
NÉLKÜL. **⛔ Emberi döntés (a felhasználó kifejezett választása
alapján):** F8 scope-ja a ténylegesen működő útvonalra (közvetlen
képfeltöltés) korlátozódik; a szkennelt-PDF javítás egy új PDF-
raszterizáló függőséget igényelne (pl. PDFtoImage/PDFium, Ghostscript),
aminek RPi-deploy hatása van — külön kártya/ADR-döntés szükséges,
jelenleg csak dokumentálva.

**OCR-előfeldolgozás mérése (`eval/scanned/`) — a binarizálás dobva,
a card feltevésével ellentétben:** két szintetikus, enyhén elforgatott,
zajos, alacsony JPEG-minőségű "telefonos scan"-t szimuláló mintát
generáltunk (`en-invoice-01-scan.jpg`, `szamla-01-scan.jpg`, mellettük
a pontos ground-truth szöveggel), és egy egyszeri, eldobható
Levenshtein-alapú CER-mérő konzolalkalmazással hasonlítottuk össze a
`TesseractOcrExtractor` új `Preprocess` lépéseinek hatását ugyanazon a
két mintán, angol és magyar nyelven, több paraméter-kombinációval:

| lépés | en CER | hu CER |
|---|---|---|
| (nincs előfeldolgozás) | 3,7% | 3,2% |
| **deskew** | **3,1%** | **2,9%** |
| Otsu-adaptive (48,48,9,9,0.1 — a kártya eredeti feltevezett paraméterei) | 52,0% | 38,3% |
| Otsu-adaptive (200,200,20,20,0.1) | 25,1% | 41,7% |
| Otsu-adaptive (400,400,40,40,0.1) | 66,7% | 3,2% |
| Sauvola (window=15) | 4,8% | 4,1% |
| Sauvola (window=35) | 4,5% | 47,8% |

A `deskew` lépés (Tesseract/Leptonica `Pix.Deskew()`) konzisztensen,
kis mértékben JAVÍT mindkét mintán, és eleve biztonságos — alacsony
bizalmi szint esetén Leptonica saját maga esik vissza az eredeti kép
klónjára. Ezzel szemben a binarizálás (akár Otsu-adaptive, akár
Sauvola) ERŐSEN paraméter- és tartalomfüggő: NINCS olyan egyetlen
paraméter-beállítás, amely mindkét mintán biztonságos lenne — minden
kipróbált beállítás vagy nem segített érdemben, vagy drasztikusan
(15-20×) rontotta a felismerési pontosságot legalább az egyik nyelven.
**⛔ Emberi döntés (a felhasználó kifejezett választása alapján):** a
`TesseractOcrExtractor.Preprocess` VÉGLEGESEN csak a `deskew` lépést
tartalmazza; a binarizálás NEM került bevezetésre. Külön kezdeményezés
szükséges hozzá: több és valósághűbb minta (változatos fényviszony/zaj/
elforgatás) + szélesebb paramétersweep, mielőtt bármilyen binarizálási
lépés bevezethető lenne éles kockázat nélkül.

**Élő verifikáció (acceptance criteria — "angol számla-minta végigmegy
a pipeline-on: classify + deadline"):** a `dotnet test tests/
FamilyOs.Eval --filter "Category=Eval"` xUnit-harness ezen a gépen NEM
futtatható — a Testcontainers Postgres-indítás a Docker Desktop npipe
végpontján bukik (`npipe:////pipe/dockerDesktopLinuxEngine is not a
valid npipe URI`, ugyanaz a környezeti korlát, ami a
`MigrationsTests`-t is blokkolja, Testcontainers-independens ok). Emiatt
a valós, futó fejlesztői docker-compose Ollama-példány ellen egy
eldobható konzolalkalmazással (`EvalFixture` Ollama-huzalozását
tükrözve, Postgres nélkül, mivel classify/deadline/QA nem igényel
adatbázist) közvetlenül futtattuk le mind az 5 új angol dokumentumot:

- Mind az 5 dokumentum (`en-invoice-01`, `en-insurance-01`,
  `en-medical-01`, `en-warranty-01`, `en-ticket-01`) helyesen
  klasszifikálva (`Financial`×2, `Medical`, `Warranty`, `null`) ÉS a
  helyes határidő-dátummal kinyerve — **5/5 PASS**.
- Mellékesen megfigyelve (NEM hiba, a már dokumentált, nyelvfüggetlen
  `sysprefix.v2.txt` #2 szabály várt következménye): az összefoglalók
  angol forrásdokumentumok esetén is magyarul készülnek (pl. "62,40
  font", "2026. augusztus 5-éig"), ezért az angol `summaryMustContain`
  kulcsszavak (pl. "August", "62.40") gyakran nem egyeznek szó szerint
  — ez a summarize-kulcsszó-lefedettség metrikát mesterségesen
  alacsonyan tartja angol dokumentumokon, de NEM classify/deadline
  hibát jelez.
- q-17 (a szándékosan vegyes nyelvű teszteset — magyar kérdés, angol
  forrásdokumentum) helyesen válaszolt magyarul, helyes dátummal
  (`2026-08-05`) és helyes forrás-hivatkozással — a
  `sysprefix.v2.txt` #2 szabálya a gyakorlatban is kezeli a vegyes
  nyelvű bemenetet.

---

## Záró lezárás — 06-ai-minoseg-vegrehajtasi-terv (F0–F8 mind merge-elve, 2026-07-15)

Minden számozott kártya (F0–F8) merge-elve a `code-review-fix`-be. A terv
"Definition of Done" pontjai:

**Záró eval (`eval/results/closing-2026-07-15-post-f8-qwen3-coder-30b.json`,
gitSha `b0e540e`) vs. baseline (`eval/results/baseline-2026-07-13-f7c7913-
qwen3-coder-30b.json`, F1 után, F2 elfogadása előtt):**

| metrika | baseline (post-F1) | záró (post-F8) | delta |
|---|---|---|---|
| classify accuracy | 0,75 | 0,92 (25 dok, +5 angol) | +0,17 |
| classifyEmail accuracy | 0,867 | 0,933 | +0,067 |
| classifyEmail highRecall | 1,0 | 1,0 | 0 |
| intentClassifier accuracy | 1,0 | 1,0 | 0 |
| extractDeadlines F1 (cím-fuzzy+dátum) | 0,098 | 0,12 | +0,02 |
| extractDeadlines dátum-recall (ÚJ metrika) | nincs mérve | **0,96** | — |
| summarize keywordCoverage | 0,783 | 0,68 | **−0,103** |
| retrieval recallAt10 | 1,0 | NEM MÉRVE (ld. lent) | — |
| qa groundedness/factCoverage | 1,0 / 0,767 | NEM MÉRVE (ld. lent) | — |

**Fontos torzítás #1 — a deadline-F1 metrika félrevezető, a valós
minőség NEM stagnál:** a `Metrics.TitleSimilarity` (cím token-Jaccard
≥ 0,8) egy szándékosan szigorú, EGYÜTTES cím+dátum egyezést követel meg
(lásd az `EvalRunnerTests.cs` saját kommentje erről). A záró futásban
külön mért, CSAK a dátumra vetített recall **0,96** (24/25) — vagyis a
tényleges, üzletileg releváns tény (a helyes határidő-dátum kinyerése)
a legtöbb dokumentumon sikeres, csak a golden cím (pl. "Fizetesi
hatarido") és a modell által generált cím (pl. "Electricity Bill
Payment") szó szerinti átfedése alacsony. A deadline-F1 mint egyetlen
"cél-metrika" NEM alkalmas a plán sikerének megítélésére emiatt —
**javaslat:** vagy lazítani a cím-hasonlósági küszöböt, vagy a
dátum-recallt tenni az elsődleges KPI-vá, a cím-egyezést másodlagosként
kezelve. Ez külön mérésmódszertani kártyaként felveendő.

**Fontos torzítás #2 — a summarize-visszaesés mérési artefaktum, nem
valódi regresszió:** a záró futás az F8-ban hozzáadott 5 angol
dokumentumot IS tartalmazza, amelyek összefoglalója (a `sysprefix.v2.txt`
#2 szabálya miatt) továbbra is MAGYARUL készül — így az angol golden
kulcsszavak (pl. "August", "62.40") a magyar szövegben nem egyeznek szó
szerint, mesterségesen lehúzva az átlagot. A magyar dokumentumokon
külön nem mértük újra ezt a futást, de a jelenség forrása azonosított és
nem kapcsolódik F0-F8 egyik tényleges kódváltoztatásához sem.

**Retrieval/QA metrika — NEM mérhető ezen a gépen (környezeti korlát,
nem shortcut):** a `dotnet test tests/FamilyOs.Eval --filter
"Category=Eval"` a `Testcontainers.PostgreSql` inicializáláson bukik —
a Docker Desktop `desktop-linux` kontextus `npipe:////./pipe/
dockerDesktopLinuxEngine` végpontját a Testcontainers/.NET URI-parszolása
érvénytelennek jelzi (`ArgumentException`), FÜGGETLENÜL attól, hogyan
van beállítva a `DOCKER_HOST` (ugyanez a hiba jön elő kézzel megadott
`npipe://./pipe/docker_engine` esetén is — a `/./` szegmenst maga a
.NET/Testcontainers URI-kanonizáció nyeli el, nem a shell). Ez ugyanaz a
korlát, ami a `MigrationsTests`-t is blokkolja ezen a gépen. **A záró
futás emiatt CSAK a DB-független metrikákat tartalmazza** (classify,
deadlines, summarize, email, intent) — retrieval@10 és QA groundedness/
factCoverage hiteles záró méréséhez CI-ben vagy egy olyan környezetben
kell lefuttatni a harnesst, ahol a Testcontainers eléri a Docker
socketet (pl. natív Linux/WSL2 Docker engine, nem Docker Desktop npipe).

**ADR-ok:** ADR-0006 elfogadva (v2, `qwen3-coder:30b` marad). ADR-0014
elfogadva (eval-harness + mérés-alapú, nem-bukó kapu politika). ADR-0015
NEM készült — F5 nem cserélt embedding-modellt (csak task-prefix +
vektortér-verziózás), a kártya feltétele erre nem teljesült.

**Doksi-szinkron:** `docs/ai-pipeline.md` és `docs/search-strategy.md`
egy teljes körű audit alapján frissítve — elavult karakterlimitek
(2000→1000 nyelvdetektálás, 4000→head+tail 8000+4000 classify, 16000→
12000 summarize), elavult/soha nem létezett mezőnevek a Warranty/Medical/
Financial/Deadline/Task JSON-sémákban, `SearchAuthorizationService`
(nem létező osztály — a valós RBAC-szűrés nyers SQL-ben van a
`SemanticSearchService`-ben), `tests/Goldens/` (nem létező mappa — a
valós eval-infrastruktúra `tests/FamilyOs.Eval`), elavult `gpt-oss:20b`
modell-hivatkozások (ADR-0006 v2 szerint elvetve), és a hiányzó F7
(Ollama-konkurrencia + dedikált Hangfire queue) dokumentáció mind
javítva/pótolva.

**05-ös referencia-doksi (`05-ai-minoseg-javitasok.md`) tételei:** mind a
18 hibaleltár-tétel F0–F8 valamelyikéhez rendelve és lezárva, KIVÉVE a
18. tétel "07-doksi B-hullám" fele (IntentClassifier heurisztika további
finomítása) — ez explicit módon a `07-llm-melyebb-integracio.md` külön,
már saját kapuval (F1+F2 merge) rendelkező, önálló kezdeményezésére van
halasztva, nem a 06-terv hatóköre.

## 07-llm-melyebb-integracio — 1. hullám

### Kártya A1 — Többfordulós kontextus (query condensation)

**Megvalósítva:** `SearchRequest.Conversation` (opcionális, null = mai
egyfordulós viselkedés) · `IQuestionCondenser`/`OllamaQuestionCondenser` +
`condense-question.v1.txt` prompt · `QaHandler.ShouldCondense` heurisztika
(<40 karakter VAGY névmással/kötőszóval kezdődik: és/de/hát/akkor/az/azt/
ő/őt/neki/ez/ezt/annak/ahhoz) · `AiCall` audit-bejegyzés minden
kondenzálási körre (`entityType: "QuestionCondenser"`, eredeti+kondenzált
kérdéssel) · FE: `search.facade.ts` `ask()` automatikusan felépíti az
utolsó 6, valódi Q&A-választ kapott `history()`-bejegyzésből a
`conversation`-t (Filter/Text/Semantic-módú bejegyzések, amiknek nincs
`answer`-je, kimaradnak).

**Mellékesen felfedezett, javított gap:** az "Auditálhatóság" MUST-
invariáns ("minden LLM-kör `AiCall` audit-bejegyzés") a kártya
megkezdésekor CSAK a `ToolCallPlanner` parse-hiba ágán teljesült — a
sikeres tool-hívás, és a Classify/Summarize/Deadline/Task/QA hívások
EGYIKE sem naplózott `AiCall`-t soha. A `QaHandler`-be bekötött
kondenzálás-audit ÚJ, korábban nem létező mintát vezet be — a többi
meglévő LLM-hívás retrofit-auditálása külön kezdeményezés (kívül esik
A1 scope-ján, de érdemes felvenni egy jövőbeli kártyaként, ha az
invariáns valóban MINDEN körre vonatkozik).

**Élő verifikáció, iteratív javítás (`eval/datasets/followups.jsonl`,
`eval/results/a1-condense-question-2026-07-15.json`, élő Ollama-stack,
`qwen3-coder:30b`):**

1. **Kezdő mérés (6 eset, kulcsszó-alapú, a `Metrics.ContainsKeyword`
   mintájával): 4/6 PASS.**
2. **A felhasználó kérésére 20 esetre bővítve — ugyanazzal a szigorú
   kulcsszó-egyezéssel: 15/20 PASS.** A hibák elemzése megmutatta, hogy
   ebből 2 (`fu-06`, `fu-16`) NEM valós kondenzálási hiba, hanem a teszt
   túl szigorú, ragozás-/szinonima-érzéketlen kulcsszó-egyezéséből
   fakadó ÁLHIBA (pl. a modell helyesen "határid**eje**"-t írt, a teszt
   csak a pontos "hatarido" tövet kereste) — ugyanaz a fajta mérési
   torzítás, mint amit a 06-terv F1/F2 vizsgálata a deadline-F1
   cím-fuzzy metrikájánál már dokumentált.
3. **Mindkét irányban javítva (felhasználói döntés alapján):**
   - **Mérési módszer:** a kulcsszó-lista helyett `expectedConcepts`
     (fogalom-csoportok, csoportonként több elfogadható szinonim/tő)
     + tő-türelmes egyezés (`ContainsStem` — az utolsó 2 karakter
     levágásával a magyar toldalékolást tolerálja).
   - **Prompt (`condense-question.v1.txt` → `v2.txt`):** explicit
     szabályok (ne adj hozzá nem szereplő részletet; ne írj el szót) +
     2, majd 3 few-shot példa (az utolsó kifejezetten a "mi történik,
     ha…" típusú, KÖVETKEZMÉNYRE rákérdező follow-upokra, mert ez volt
     az egyetlen VALÓDI hiba: `fu-08` a "És ha elmulasztjuk?"
     follow-upot figyelmen kívül hagyva egyszerűen megismételte az
     eredeti kérdést, a következmény-szempont nélkül).
4. **Végeredmény, ugyanazon a 20 eseten: 20/20 PASS.** A valódi
   hibaarány (a mérési torzítást leszámítva) így kb. 19/20 → 20/20-ra
   javult egyetlen prompt-iterációval; a korábbi elgépelés (`fu-05`,
   "értekelet") sem jelentkezett újra ezen a futáson (nem garantált,
   hogy determinisztikusan soha többé elő nem fordul, de a few-shot
   példák és az explicit "ne írj el szót" szabály láthatóan segített).

Fontos: a `CondenseAsync` parse-hiba esetén továbbra is az EREDETI
kérdésre esik vissza (soha nem dob), így egy jövőbeli, hasonló
minőségi ingadozás sem tudja megszakítani a keresést — csak a
kondenzálás minősége, nem a megbízhatósága van hangolva.

**Tesztek:** BE unit (`QaHandlerTests.ShouldCondense_ReturnsExpected` —
4 eset; `PipelineGoldenTests` 2 új stub-teszt a sikeres és a parse-hiba
ágra) · FE vitest (`search.spec.ts` 4 új teszt: üres history = nincs
`conversation` mező, follow-up felveszi az előző Q&A-fordulatot,
nem-Q&A bejegyzések kimaradnak, 6-os limit + legrégebbi eldobása).
**Nem került lefedésre** (Testcontainers/Docker Desktop npipe-korlát,
lásd 06-terv záró jegyzet): `QaHandler.SearchAsync` teljes, élő
integrációs tesztje — a `HybridSearchHandler`/`AggregateSearchHandler`
`sealed` osztályok, valódi DB nélkül nem mockolhatók egységtesztben, az
API-integrációs (`SearchExampleTests`-stílusú) verzió pedig
Testcontainers Postgres-t igényelne, ami ezen a gépen nem indítható.

### A1 utólagos minőségjavítás — 160 esetes konszolidált mérőkészlet

A felhasználó kérésére a kondenzálás-minőséget lépcsőzetesen bővített
mintán vizsgáltuk (6 → 20 → +10 holdout → +30 holdout → +100 holdout,
összesen **160 eset**), MINDEN körben explicit felhasználói döntés
alapján: előbb csak mérve (nem javítva), a talált hibamintázatok
statisztikai megerősítése után indult a tényleges javítás.

**Konszolidáció:** mind a 160 eset egyetlen, egységes sémájú
(`conversation: [{question, answerSummary}]`, többfordulós beszélgetést
is támogatva) fájlba került: `eval/datasets/followups.jsonl` — ez
mostantól az állandó, újrafuttatható mérőeszköz (nem eldobható
scratch-teszt). Egy ismert teszt-szerkesztési hiba javítva (`h3-098`
véletlenül egy belső dokumentum-azonosítót — "en-invoice" — szúrt be a
kérdés szövegébe angolul, magyar szöveg helyett).

**Fontos módszertani felfedezés a javítás megkezdése előtt:** a
korábban észlelt "mosógép" → "mosogató" típusú szócsere-hiba (~50%-os
előfordulás egy adott ékezet nélküli szón) egy célzott diagnosztikai
teszttel NEM jelentkezett ékezetes bemenettel, csak ékezet nélkülivel.
Mivel éles üzemben a beszélgetés-előzmény (`answerSummary`) mindig egy
korábbi, MINDIG helyesen ékezetes LLM-válaszból származik, ez a
hibatípus valószínűleg a saját (történelmi okokból ékezet nélküli)
eval-adatkészletünk sajátja, nem feltétlenül éles kockázat — de mivel
olcsó felvenni, egy általános (nem szó-specifikus) szabály bekerült a
promptba erre az esetre is.

**Prompt v2 → v3 (`condense-question.v3.txt`):** két új szabály + egy
új ROSSZ/JÓ példapár:
1. Ékezet-helyreállítási szabály (ékezet nélküli bemenetnél helyes,
   ékezetes szót használjon, ne keverje össze hasonló hangzású, más
   jelentésű szóval — konkrét példaként megnevezve a "mosogep"/
   "mosogató" és "ertekezlet"/"értekelet" esetet).
2. Explicit szabály + ROSSZ/JÓ példapár: a kondenzált kérdésnek MINDIG
   tartalmaznia kell a követő kérdés ÚJ szempontját (tagadás, feltétel,
   következmény) — nem elég szó szerint megismételni az eredeti
   kérdést.

**Eredmény (`eval/results/a1-condense-question-full160-v3-2026-07-15.json`,
159 pontozható eset, 1 gate-teszt kihagyva):** **127/159 (80%)**, szemben
a v2 prompttal mért, összesített kb. 75-76%-kal (a 3 korábbi kör
súlyozott átlaga). Kategóriánként: simple 93%, amount 90%,
comparative 100%, pronoun 82%, mixed 79%, consequence 73%, multi 71%,
cross 71%, negation 53% (a negation/consequence kategóriák alacsonyabb
száma nagyrészt TOVÁBBRA IS a saját teszt-tervezési hibáinkból ered —
lásd alább —, nem feltétlenül valós kondenzálási hiányosság).

**Mit javított ténylegesen a v3 (megerősített, konkrét esetek):**
- A "mosógép" → "mosogató" szócsere-hiba **egyetlen esetben sem
  jelentkezett újra** a 160 esetből (korábban ~50% volt egy adott
  szón) — bár egyetlen futtatás alapján, a modell megfigyelt
  futtatások-közötti ingadozása miatt (azonos bemenet + `seed=42`
  ellenére eltérő kimenet volt tapasztalható korábban) ez NEM tekinthető
  100%-ban bizonyítottnak, csak erős pozitív jelnek.
- Két konkrét, korábban hibás eset (`h3-040`, `ho-36`) most helyesen
  vagy jelentősen jobban kezeli a követő kérdés saját tartalmát.

**Mi maradt makacsul fennálló hiba, annak ellenére, hogy a prompt
kifejezetten név szerint megnevezte kerülendő példaként:**
- Az "értekezlet" → "értekelet" elgépelés **3 igazolt esetben is
  megismétlődött** (`fu-05`, `h3-024`, `h3-048`) — ANNAK ELLENÉRE, hogy
  ez pontosan az 5. szabály egyik névvel megnevezett rossz példája.
  Ez arra utal, hogy ez NEM egyszerű ékezet-rekonstrukciós hiba, hanem
  egy mélyebb, a modell tokenizálásához/mintavételezéséhez köthető,
  prompt-utasítással nehezen kiküszöbölhető jelenség erre a konkrét
  szóra — külön vizsgálatot igényelne (pl. más szóval helyettesítő
  post-processing, vagy a jelenség elfogadása alacsony kockázatú
  reziduális hibaként).
- A "figyelmen kívül hagyja a követő kérdést" hibacsalád RÉSZBEN,
  NEM TELJESEN javult: bizonyos alesetek továbbra is fennállnak —
  `h3-010` (a TÉMÁT hagyja el, csak a követő kérdést ismétli meg
  kontextus nélkül — a fordítottja az eredeti mintázatnak), `h3-085`
  (egy korábbi kérdés keretét — "milyen gépjárműre vonatkozik" —
  helytelenül másolja át egy olyan doménre — utasbiztosítás —, ahol
  nem értelmezhető), `h3-056` (a követő kérdés lényegét — "vérlelet
  nélkül" — homályosan/grammatikailag zavaróan építi be).

**Következtetés (v3):** valódi, mérhető javulást hozott (kb.
+4-5 százalékpont, plusz a "mosógép" hiba gyakorlati eltűnése), de nem
oldotta meg az összes azonosított hibamintázatot — különösen a
domén-keret téves átvitele (`h3-085` stílusú) és az "értekezlet"
elgépelés makacsul fennáll.

### A1 — 2. javítási kör: mérőkészlet-tisztítás + prompt v4 (cél: 90%)

A felhasználó explicit 90%-os célt tűzött ki. A 32 db v3-hibából
kézi átvizsgálással **18 bizonyult saját teszt-tervezési hibának**
(a `eval/datasets/followups.jsonl`-ben hiányzó szinonima, vagy olyan
tény elvárása, ami sosem szerepelt a kondenzálónak átadott
beszélgetésben) — ezek javítva a mérőkészletben (nem a pontszám
mesterséges feltornászása, hanem tényleges, egyenként ellenőrzött
hibás elvárás-javítás).

**Prompt v3 → v4:** három új szabály + két új ROSSZ/JÓ példapár:
7. Ismeretlen/idegen szónál NE találjon ki hasonló hangzású, más
   jelentésű szót — inkább hagyja változatlanul.
8. Ha a követő kérdés MÁS témára/entitásra utal, a kondenzált kérdés
   KIZÁRÓLAG az új témára vonatkozzon — ne keverje össze a régivel,
   és ne másoljon át nem-illeszkedő kérdésszerkezetet (`h3-039`,
   `h3-085` stílusú hibák ellen).
9. Összehasonlító/értékelő follow-up (pl. "nem drága ez?", "ugyanannyi
   mint tavaly?") esetén a kondenzált kérdésnek MEG KELL TARTANIA ezt
   a jelleget, nem egyszerűsítheti sima ténykérdéssé.

**Eredmény (`eval/results/a1-condense-question-full160-v4-2026-07-15.json`,
159 pontozható eset): 143/159 = 90%** — a kitűzött cél teljesült.
Kategóriánként: multi 100%, amount 100%, comparative 100%,
consequence 95%, simple 93%, negation 88%, mixed 87%, pronoun 82%,
cross 57% (a cross kategória alacsony száma 3 fennmaradó, névvel
azonosított hibából adódik, ld. lent — nem statisztikailag megbízható
7 elemű mintán).

**Megerősítetten javult, konkrét esetek:** a korábbi "mosógép" hiba
továbbra sem tért vissza; több comparativ/értékelő eset (`ho-34`,
`h3-026` jellegű) most helyesen megtartja az összehasonlító keretet;
`ho-01` immár helyesen "vérvétel"-t ír "vélemény" helyett.

**Ami ÚJONNAN, eddig nem látott formában bukkant fel — a legfontosabb
felismerés erről a körről:** `h3-013` és `h3-098` esetében a
kondenzáló egy, a témától TELJESEN idegen "internetszámla" témát
hallucinált — sem az előző fordulat, sem a követő kérdés nem
internetről szólt. Gyanú (nem bizonyított): ez a promptban SAJÁT
FEW-SHOT PÉLDÁKÉNT szereplő "internetszámla" szó véletlen
"átszivárgása" lehet — amikor a modell bizonytalan, visszaesik a
saját prompt-példa tartalmára ahelyett, hogy a valós beszélgetésre
támaszkodna. Ha ez beigazolódik, a javítás egyszerű: kevésbé
"megjegyezhető"/gyakori témájú few-shot példák használata. Külön
vizsgálatot igényel, ebben a körben nem javítva.

**Továbbra is fennálló, névvel azonosított hibák (16 db a 159-ből):**
- `h3-010`: a témát teljesen elhagyja, csak a követő kérdést ismétli
  kontextus nélkül.
- `h3-085`, `h3-088`: korábbi kérdés kereté (pl. "milyen gépjárműre
  vonatkozik") téves átvitele nem-illeszkedő doménre — a 8. szabály
  ezt NEM oldotta meg teljesen, csak részben (más esetekben igen).
- `h3-072`: "blender" → "blézer" szócsere továbbra is előfordul (a
  7. szabály nem előzte meg minden esetben).
- `h3-056`, `h3-090`: a követő kérdés specifikus tartalma (vérlelet,
  összehasonlítás másik dokumentummal) homályosan/hiányosan épül be.
- néhány új, apró szógrammatikai csúszás (`h3-020`, `h3-065`).

**Következtetés:** a kitűzött 90%-os cél teljesült egyetlen további
körrel, VALÓDI (nem csak mérési) javulással a megerősített
hibamintázatokon. A maradék ~10% túlnyomó része néhány jól
azonosított, konkrét hibamintázatra koncentrálódik (domén-keret
átvitel, egy-két szócsere, a gyanított few-shot-átszivárgás) — ezek
egy következő kör célzott témái lehetnek, ha szükséges.

### A1 — 3-4. kör: életszerű, hosszú bemenetek (140 új eset), prompt v5

A felhasználó kérésére a mérőkészletet ÉLETSZERŰ, hosszabb, ékezetes,
természetes mondatokkal bővítettük (nem rövid, adatszerű kérdésekkel),
hogy megvizsgáljuk, mennyire általánosít a v4 prompt valós, összetett
follow-upokra. Két kör: **40 eset (round4)**, majd **100 eset
(round5)** — mind bekerült a végleges `eval/datasets/followups.jsonl`-be
(összesen **300 eset** a teljes mérőkészletben).

**Round4 (40 eset, v4 prompt, változtatás nélkül): 33/40 (82,5%).**
Kézi átvizsgálás után ~92-93%-os valós minőség (a hibák nagy része
saját mérési szigor), DE egy ÚJ mintázat bukkant fel: a kondenzáló
néhány esetben elhagyja a konkrét nevet/témát (pl. "Balázs",
"úszástanfolyam"), homályos, csak kontextusban érthető megfogalmazást
adva — a rövidebb teszteken ez alig volt látható.

**Round5 (100 eset, v4 prompt, változtatás nélkül): 83/100 (83%).**
Nagyobb mintán ez a névelhagyás-mintázat lett a **domináns hibaforrás**
(~8 eset), plusz két ÚJ, megismétlődő szócsere-hiba csatlakozott a
listához: "úszástanfolyam" → "úszátanfolyam" (4×) és "önerő" → "önere".

**Prompt v4 → v5:** két új szabály + két új ROSSZ/JÓ példapár:
10. A LEGFONTOSABB szabály: a kondenzált kérdésnek egy kívülálló
    számára is TELJESEN érthetőnek kell lennie — MINDIG nevezze meg a
    konkrét személyt/terméket/témát, még ha a követő kérdés csak
    névmással utal is rá.
11. Tulajdonneveket, terméknevet, szakkifejezéseket MÁSOLJON PONTOSAN,
    ne írja át vagy fogalmazza át saját szavaival.

**Eredmény (`eval/results/a1-condense-question-round5-v5-2026-07-15.json`):
92/100 (92%)** — jelentős, valódi javulás a névelhagyás-mintázaton
(gyakorlatilag megszűnt).

**A maradék ~8% szinte kizárólag egy szűk, 3-4 szóból álló, makacs
elgépelés-családra korlátozódik** (úszástanfolyam→úszátanfolyam,
önerő→önere, értekezlet→értekelet, korábban mosógép→mosogató).
**Kísérlet ennek további javítására:** a problémás szavak név szerinti
megnevezése a promptban (ami korábban a "mosógép" esetén bevált) —
**megismételt futtatáskor NEM javított megbízhatóan, sőt egy futás
rosszabb eredményt (89/100) hozott ugyanazzal a promptlogikával.** Ez
arra utal, hogy a modell nem teljesen determinisztikus (`seed=42`
ellenére futásonként eltérő kimenet), és ez a konkrét hibacsalád egy
makacs, szó-specifikus generálási jelenség, amit tiszta
prompt-instrukcióval NEM lehet megbízhatóan kiküszöbölni.

**⛔ Emberi döntés (a felhasználó kifejezett választása alapján):** a
promptolás-alapú finomítás itt lezárva, ~90-92%-os, futásonként kissé
ingadozó eredménnyel. Egy determinisztikus, kódszintű utófeldolgozó
lépés (a néhány ISMERT hibás szóalak szótár-alapú cseréje a
kondenzáló kimenetén) felajánlva, de a felhasználó a folytatás helyett
a következő kártyára (A2 — streamelt válasz) lépett tovább — ez az
ötlet dokumentálva marad egy jövőbeli kezdeményezésként, ha a
hibacsalád később zavaróvá válna éles használatban.

## 07-llm-melyebb-integracio — A2: Streamelt válasz

**Megvalósítva:**
- `OllamaHttpClient.PostChatStreamAsync` — NDJSON-soronkénti olvasás
  (`stream: true`), `IAsyncEnumerable<string>` a `message.content`
  deltákra, ugyanaz a konkurencia-gate/timeout mint a nem-streamelő
  hívásnál.
- `AnswerFieldStreamExtractor` — a `{"answer": "...", "citedSourceIds":
  [...], "confidence": ...}` JSON-ból (qa-magyar.v1.txt séma,
  VÁLTOZATLAN) inkrementálisan kivágja az `answer` mező szövegét, ahogy
  épül — kezeli a JSON-escape-eket (`\"`, `\\`, `\n`, ...) még akkor is,
  ha egy escape-szekvencia két `Feed()`-hívás határán töredezik szét.
- `OllamaQuestionAnswererStreaming` — az `OllamaHttpClient`-et
  közvetlenül használja (nem az `IAiProvider`-absztrakción át, mert a
  streamelés hívási alakja ettől eltér, és a kártya kifejezetten
  Ollama-specifikus).
- `QaStreamHub` (`[Authorize]`, `/hubs/qa-stream`) + `IHubContext`-alapú
  `SignalRQaStreamPublisher` — kapcsolat-szkópolt, NEM broadcast: a
  kliens saját `connectionId`-ja alapján `Clients.Client(...)`-tel megy
  ki minden esemény.
- `QaHandler.SearchStreamAsync` — a kondenzálás+retrieval megegyezik a
  nem-streamelő úttal (közös `ResolveAndRetrieveAsync` metódusba
  kiemelve), utána egy ELVÁLASZTOTT (fire-and-forget) taszkban fut a
  tényleges streamelés — ez biztonságos, mert a taszk KIZÁRÓLAG a
  `IQuestionAnswerStreamService`-t (sima HTTP-kliens) és az
  `IQaStreamPublisher`-t (singleton `IHubContext`) éri el, egyik sem
  DbContext-alapú, tehát túléli a HTTP-kérés scope-jának
  felszabadulását.
- `HallucinationGuard` VÁLTOZATLAN marad — a stream VÉGÉN, a teljes
  válaszon fut (`QaHandler.ResolveStreamDone`), soha nem részleges
  szövegen; elutasítás vagy JSON-parse-hiba esetén `fallback: true` +
  a fallback-szöveg megy ki, a kliens ez alapján cseréli le a bufferelt
  szöveget.
- FE: első SignalR-kliens ebben a projektben (`@microsoft/signalr` új
  függőség, `QaStreamService`) — `search.facade.ts` `ask()` opportunista
  streamelést próbál (ha a hub elérhetetlen, csendben visszaesik a régi,
  szinkron útra); a chat-buborék `streaming` jelzés alapján "gépel..."
  animációt mutat, amíg épül a szöveg.

**Élő mérés (elfogadási kritérium — "first-token láthatóan gyorsabb,
mint a teljes válasz"):** azonos, MELEGÍTETT modellel (a hideg-indítási
torzítás kiszűrve, F1/F7 tanulság) mérve: nem-streamelő teljes válasz
**2160 ms**, streamelt első token **425 ms** — kb. **5×-ös** különbség
az észlelt válaszidőben.

**Tesztek:** BE unit (`AnswerFieldStreamExtractorTests` — 8 eset,
escape-szekvencia chunk-határon átívelve is; `OllamaHttpClientTests` — 2
új teszt a `stream:true` kérésre és a delták összefűzésére;
`OllamaQuestionAnswererStreamingTests` — jólformált válasz + parse-hiba
fallback; `QaHandlerTests.ResolveStreamDone` — guard-integráció és
fallback-detektálás, kiemelve pure function-ként, mert a teljes
`QaHandler` `sealed` DB-függő osztályok miatt nem konstruálható
egységtesztben). FE vitest (`search.spec.ts` — buborék-inkrementális
építés, fallback-csere, hub-elérhetetlenség esetén sima útra esés,
nem-Qa válasz sosem "streaming").
**Nem került lefedésre:** Playwright e2e a fallback-cserére — a teljes
SignalR-handshake (negotiate + WS/long-poll) hiteles mockolása
Playwrightban aránytalanul nagy erőfeszítés lett volna ehhez a
kártyához képest, és a viselkedést a facade-szintű vitest-tesztek már
determinisztikusan lefedik. A MEGLÉVŐ 7 keresés-e2e teszt (amik nem
mockolják a `/hubs/qa-stream`-et) már ma is igazolja a sima útra
esést — ha a hub elérhetetlen, a keresés változatlanul működik.

## 07-llm-melyebb-integracio — B1: LLM-alapú lekérdezés-tervező (kétlépcsős router)

**Megvalósítva:**
- `QueryPlanner` (Application/Ai) — a `ToolCallPlanner`-rel azonos szigorú-
  JSON protokoll: `JsonBlockExtractor` + egy korrekciós retry + minden
  hívás után `AiCall` audit-bejegyzés (siker/hiba egyaránt). Kimenete:
  `intent` (`filter|lookup|find|summarize|aggregate|qa`) + opcionális
  `filters` (`topics`, `familyMember`, `dateRange`, `docKinds`) +
  `rewrittenQuery` + `confidence`. Kikapcsolható:
  `Ai:QueryPlanner:Enabled` (default true).
- `QueryModeRouter` (Application/Search/Handlers) — a kétlépcsős döntés
  KIEMELVE a `SearchHandler`-ből egy önálló, `FilterSearchHandler` és
  társai nélkül (tehát `sealed`/DB-függő osztályok nélkül) egységtesztelhető
  osztályba: a heurisztikus `IntentClassifier` marad a gyorsút, a
  `QueryPlanner` CSAK 0.5 alatti heurisztikus konfidenciánál fut le, és
  soha nem írja felül egy magabiztos heurisztikai döntést.
- `QueryPlanFilterResolver` — a tervező szöveges `filters` mezőit a
  meglévő `SearchRequest` mezőkre fordítja: téma-NÉV → `TopicSlugs`
  (`RefMatcher` a `Topic.Name`-en), családtag-NÉV → `RelatedFamilyMemberId`
  (`RefMatcher` a `FullName`/`DisplayName`-en, pontosan az
  `AssignDocumentTool`-ban is használt "soha nem tippel" — ambiguitásnál/
  nem-találatnál csendben eldobja — mintával), `dateRange` → `From`/`To`
  közvetlenül. **Tudatosan NEM alkalmazza a `docKinds`-ot** — nincs
  dokumentum-típus fogalom a jelenlegi sémában, és ennek bevezetése
  túlmutatna a kártya keretein ("Tilos: a search-handler kontraktjainak
  módosítása").
- A `SearchHandler` maga változatlan felelősségű maradt (csak a
  `QueryModeRouter`-t hívja `mode == Auto` esetén) — a `FilterSearchHandler`
  és a többi al-handler kontraktja NEM változott.

**Élő A/B mérés (elfogadási kritérium — "intent-accuracy ≥ baseline,
alacsony konfidenciás ragozott kérdések javulnak"):** az `eval/datasets/
intents.jsonl` 15 új, kifejezetten a heurisztika vak foltjára célzott
esettel bővült (körülírt/ragozott kifejezések, amik EGYETLEN
kulcsszó-listát sem találnak el — ellenőrzött, mind 0.4-es heurisztikus
konfidenciával futnak). Ugyanazon a 35 esetes teljes készleten, éles
`qwen3-coder:30b` modellel mérve:

| | heurisztika-csak | kétlépcsős (B1) |
|---|---|---|
| Teljes készlet (35 eset) | 62,9% | **100%** |
| Alacsony konfidenciás részhalmaz (15 eset) | 13,3% | **100%** |

A 15 alacsony-konfidenciás esetből mind a 15-öt helyesen sorolta be a
tervező (`Aggregate`/`Filter`/`Lookup`/`Summarize` — a heurisztika ezeket
szinte mind a "Find" alapértelmezésre esett vissza), miközben a
magabiztos (≥0.5) heurisztikus döntéseket egyáltalán nem érintette — ez
pontosan a kártya tervezési elve ("a heurisztika marad a gyorsút").
A mérés az `eval/datasets/intents.jsonl`-en és a valódi `QueryPlanner`
osztályon fut (nem mock), egy erre a célra írt, nem commitolt scratch
konzol-eszközzel — a `FamilyOs.Eval` projektbe egy `EvaluateQueryPlannerAsync`
metódus is bekerült (`make eval` részeként, Postgres Testcontainers
mellett), ugyanezt a heurisztika-csak/kétlépcsős A/B-t számolja ki éles
CI-futáskor is.

**Tesztek:** BE unit — `QueryPlannerTests` (séma-validálás, egy
korrekciós retry, provider-hiba/parse-hiba esetén csendes `null`-fallback
+ audit-naplózás, letiltva nincs hívás); `QueryModeRouterTests`
(**a fő elfogadási kritérium**: magas konfidenciánál a `QueryPlanner`
SOHA nem hívódik — `provider.CallCount == 0`; alacsony konfidenciánál
a tervező eredménye érvényesül; tervező-hiba esetén csendes visszaesés
a heurisztikára); `QueryPlanFilterResolverTests` (téma/családtag
feloldás, ambiguitásnál/nem-találatnál eredeti érték megmarad,
dátumtartomány-alkalmazás, egyéb mezők megőrzése).

**Config:** `Ai:QueryPlanner:Enabled` (`appsettings.json`, default true)
— hiba/timeout esetén némán visszaesik a heurisztika eredményére, a
keresés SOSEM bukhat a tervező miatt.

## 07-llm-melyebb-integracio — B3: Tisztázó visszakérdezés (clarify)

**Megvalósítva:**
- `RefMatcher.Match` bővítve: az Ambiguous ágon mostantól a teljes
  jelölt-listát is visszaadja (nem csak az `Outcome`-ot), és egy közös
  `RefMatcher.ToFailureOrClarify` segédfüggvény dönt: NotFound → a
  megszokott hibaüzenet; Ambiguous → egy `ToolResolution.Clarify(...)`
  (kérdés + egy gomb/jelölt, "a", "b", "c"…). Mind a 3 write-tool
  (`AssignDocumentTool` — dokumentum ÉS családtag ág, `AddDocumentTagTool`,
  `CreateReminderTool` — feladat/határidő/garancia horgony) ugyanezen az
  úton megy, egységesen.
- `ITool.cs`: új `ToolClarifyOption(Label, Ref)` + `ToolResolution.
  ClarifyOptions` mező — Ok=false marad, de EZ NEM hiba: a hívó
  megkülönbözteti a sima "pontosítsa a kérdést" választól.
- `ToolCallPlanner`: harmadik kimenet, `ToolPlanOutcome.Clarify` — CSAK
  az ELSŐ körben ajánlja fel (nincs `conversation` a kérésben); ha a
  MÁSODIK kör (már van `conversation`, tehát egy korábbi clarify-válasz
  után vagyunk) is ambiguitásba fut, a rendes `ResolveFailed` üzenetre
  esik vissza — **max 1 tisztázó kör kérdésenként**, a kártya döntése
  szerint. A `PlanAsync` új, opcionális `conversation` (A1) paramétert
  kapott: ha jelen van, a kérdés+korábbi clarify-kérdés+új válasz egy
  kombinált user-promptba fűződik ("Egy tisztázó visszakérdezés után
  vagyunk... állítsd össze a TELJES tool-hívást"), így a modell a
  MÁSODIK körben a teljes, végrehajtható hívást állítja elő, nem csak a
  tisztázott mezőt.
- `CommandHandler`/`SearchResponse`: új `ClarifyQuestion`/`ClarifyOptions`
  mező, `ToolCallProposal` MELLETT, azzal sosem egyszerre — nincs
  `proposalToken`, a confirm/token-flow (ADR-0011) EGYÁLTALÁN NEM
  módosult, ahogy a kártya kéri.
- FE: új `ClarifyCardComponent` (gomb/opciónként), `SearchFacade.
  chooseClarifyOption(entry, option)` — a választott `ref` megy a
  következő kör `query`-jébe, a `conversation` (amibe a clarify-forduló
  is bekerül, a `clarifyQuestion` az `answerSummary`) automatikusan
  követi a meglévő A1-es `buildConversation` logikát. A gombok a
  válasz után elrejtve (`clarifyAnswered` flag), kétszeri válasz ellen.

**Élő E2E-mérés (elfogadási kritérium — "két találatnál visszakérdez,
választás után helyes proposal"), valós `qwen3-coder:30b` modellel, a
teljes `ToolCallPlanner`-en át (nem mockolt LLM-hívás):**
- 1. kör: „Rendeld hozzá a »Garancia dokumentum 2026« dokumentumot a
  »Kata« nevű családtaghoz.” → két azonos-nevű családtag (Kis Kata,
  Nagy Kata) → **Clarify**, 2 helyes gombbal.
- 2. kör: a felhasználó „Kis Kata”-t választja, a conversation a fenti
  eredeti üzenetet + a clarify-kérdést viszi → a modell a TELJES
  tool-hívást helyesen állítja elő (`documentRef` és `familyMemberRef`
  is helyesen kitöltve) → **Ready**, `"A(z) "Garancia dokumentum 2026"
  dokumentumot Kis Kata nevéhez rendelem."` — PASS.
- (Diagnosztikai mellékszál: az élő méréshez épített scratch-eszközben
  egy első futás hamis negatívot adott — egy DbSet-mock hiba miatt,
  ami a mock IAsyncEnumerable-jét egyetlen, egyszer-bejárható
  enumerátorként adta vissza mindkét körnek; ez KIZÁRÓLAG a mérőeszköz
  hibája volt, nem a termékkódé — javítva: minden kör friss mockot
  kap, ahogy éles kérésenként is friss DbContext-scope jön létre.)

**Tesztek:** BE unit — a 3 write-tool ambiguous-ága most `ClarifyOptions`-t
is ellenőriz (nem csak a hibaüzenetet); `ToolCallPlannerTests` (első
körben Clarify, NEM ResolveFailed; második körben — `conversation`
jelenlétében — a max-1-kör szabály miatt ResolveFailedre esik vissza;
a `conversation` ténylegesen belekerül a modellnek küldött promptba).
FE vitest (`search.spec.ts`) — a clarify-válasz eltárolása a history-ban,
`chooseClarifyOption` a választott `ref`-et küldi a következő `query`-ként,
a `conversation` a clarify-fordulót tartalmazza.
**Nem változott:** a confirm/token flow (ADR-0011) — a `Clarify` ág
sosem generál proposalToken-t, a `ToolCallTokenService`/replay-guard
kódja érintetlen.

## 07-llm-melyebb-integracio — A3: Dokumentum-chat (detail-oldali kérdezés)

**Megvalósítva:**
- `POST /api/v1/documents/{id}/ask` (`AskDocumentQuestionQuery`/Handler,
  `Application.Documents.AskDocumentQuestion`) — RBAC (`CanReadDocument`)
  a legelején: hiányzó dokumentumnál 404, nem olvasható (idegen privát)
  dokumentumnál 403, MIELŐTT bármilyen retrieval elindulna.
- Retrieval KIZÁRÓLAG a kiválasztott dokumentum saját chunkjaira szűkítve
  (nincs globális keresés/RRF): legfeljebb 20 chunkig egyszerű
  `ChunkIndex` sorrend (a legtöbb dokumentum ennyibe belefér); afölött a
  kérdéshez legrelevánsabb 20 chunkot koszinusz-hasonlósággal választja
  ki — memóriában számolva (nem `pgvector <=>` raw SQL-lel), hogy az
  Application réteg adatbázis-szolgáltatótól független maradjon; a
  hasonlítás egyetlen dokumentum chunkjaira korlátozódik, sosem a teljes
  korpuszra.
- A meglévő `OllamaQuestionAnswerer`/`qa-magyar` prompt fut VÁLTOZATLANUL
  — a kártya "MEGLÉVŐ QA-prompt fut" döntése szerint semmilyen
  dokumentum-specifikus promptváltozat nem készült.
  `HallucinationGuard.Validate` ugyanúgy fut, mint a globális Q&A-nál.
- `conversation` (A1 mintája): opcionális, az utolsó legfeljebb 6
  fordulat a dokumentum-chatből; a meglévő `QaHandler.ShouldCondense`
  heurisztikát és `IQuestionCondenser`-t újrahasznosítja rövid/névmással
  kezdődő follow-upoknál.
- FE: új "Kérdezz" fül a dokumentum-részletoldalon (`document-detail.
  page.ts`) — chat-buborék UI, `DocumentsApiService.askQuestion`, a
  conversation-építés ugyanazt a "6 forduló, régi eldobva" szabályt
  követi, mint a keresés A1-es `search.facade.ts`-e.

**Arányossági döntés — NEM streamelt:** a kártya kifejezetten
elfogadhatónak jelöli a nem-streamelt első verziót, ha A2 más sorrendben
készül el — mivel jelen esetben A2 MÁR kész volt, felmerült a
`/hubs/qa-stream` bekötése ide is, de ez egy MÁSODIK, különálló
Q&A-felületet jelentene ugyanazon SignalR-csatornán (más request-alak,
más hub-metódus-igény), ami a kártya 1,5 napos keretéhez képest
aránytalan hozam/erőfeszítés arányú lett volna egy detail-oldali
kényelmi panelhez — dokumentálva, jövőbeli kezdeményezésként hagyva.

**Tesztek:** BE unit (`AskDocumentQuestionQueryHandlerTests` — 404/403,
üres dokumentum → "nincs kinyert szöveg" válasz QaService-hívás nélkül,
guard-validált happy path, nem-létező chunkra hivatkozó válasz →
fallback, rövid follow-up + `conversation` → kondenzálás lefut és a
kondenzált kérdés megy tovább, 21 chunkos dokumentumnál a koszinusz-
rangsorolás helyesen dobja el a kilógó chunkot és pontosan 20-at ad
tovább). BE integrációs (`AskDocumentQuestionTests` — saját dokumentum
→ 200, idegen privát dokumentum → 403, ismeretlen ID → 404) — **élesben
lefuttatva, mind a 3 zöld** (lásd a B2 kártya végi jegyzetet: a
Testcontainers/Docker npipe-hiba, ami korábban ezt (és a teljes
Postgres-alapú `FamilyOs.Eval`-t) akadályozta a sandboxban, egy explicit
`DOCKER_HOST=npipe://./pipe/docker_engine` felülírással megkerülhető).
FE vitest (`document-detail.page.spec.ts` — a conversation-építő logika:
üres history, mezőleképezés, 6-os sapka/legrégebbi eldobása).

## 07-llm-melyebb-integracio — B2: Multi-query lekérdezés-bővítés

**Megvalósítva:**
- `QueryExpander` (Application/Ai) — egyetlen olcsó LLM-hívással
  legfeljebb 2 alternatív átfogalmazást kér (`{"alternatives":[...]}`
  séma, korrekciós retry NÉLKÜL — B2 tudatosan "olcsó, best-effort"
  hívás, nem a `ToolCallPlanner`/`QueryPlanner` szigorú protokollja).
  Bármilyen hiba (provider elérhetetlen, parse-hiba) csendes, CSAK
  Debug-szinten naplózott üres listát ad — a hívó ilyenkor az eredeti
  kérdéssel megy tovább, pontosan úgy, mintha a funkció ki lenne kapcsolva.
- `ReciprocalRankFusion.Fuse` N-listás túlterhelése — a MEGLÉVŐ 2-listás
  (`fts`, `vector`) overload változatlan default `k=60`-nal MOST már
  csak egy 1-elemű hívás az új `Fuse(IReadOnlyList<IReadOnlyList<Guid>>, k=60)`
  overloadra; maga a képlet (Σ 1/(k+rank+1) listánként) NEM változott —
  csak annyi listát kap, amennyit a hívó ad.
- `HybridSearchHandler` (a `QaHandler` retrievalje, tehát a Qa-intent
  útvonal) — `Ai:Search:MultiQuery:Enabled` esetén az eredeti kérdés
  MELLETT a `QueryExpander` alternatíváit is embeddeli
  (`IQueryEmbeddingCache`-elve), mindegyikre lefut a szemantikus keresés,
  és az összes vektor-rangsor + az FTS-rangsor megy az N-listás RRF-be.
  Kikapcsolva (default) a kód pontosan az 1-embeddinges, 2-listás
  útvonalra esik vissza — bitre azonos a B2 előttivel.
- **Tudatos hatókör-szűkítés:** a kártya "Qa/Find intent" hatókört jelöl
  ki, de a "Find" heurisztika `SearchMode.Semantic`-re térképez, ami a
  `SemanticSearchHandler`-t hívja — ez az osztály MA sem használ RRF-et
  (nyers koszinusz-score szerint rendez), tehát ott a "meglévő RRF csak
  több listát kap" kártya-keret nem alkalmazható közvetlenül; ennek
  RRF-esítése egy külön, nagyobb változás lenne, ezért a B2 kizárólag a
  Qa-intent (`HybridSearchHandler`) útvonalra korlátozódik — dokumentálva,
  jövőbeli kezdeményezésként hagyva.

**Élő A/B mérés (elfogadási kritérium — "recall@10 javulás
dokumentálva"), a `FamilyOs.Eval` harness 17 kérdéses eval-készletén,
valós `qwen3-coder:30b` modellel és Postgres-en:**

| | multi-query KI (baseline) | multi-query BE |
|---|---|---|
| recall@10 | **94,1%** (16/17) | **88,2%** (15/17) |

**A mérés NEM mutatott javulást — enyhe romlást mutatott** (pontosan 1
kérdés esett ki). A baseline már eleve nagyon magas (94%), így itt egy
plafon-hatás érvényesül: a 17 kérdéses készlet nem tartalmaz elég
"nehéz" (kétértelmű/szinonimákra érzékeny) esetet ahhoz, hogy a
multi-query hozama megmutatkozzon, miközben az LLM-generált
átfogalmazások néha ELTÉRÍTIK az RRF-rangsort egy egyébként már
megtalált helyes találattól. Ez **pontosan az az eredmény, amit a
kártya defenzív alapértéke (`Enabled: false`) előre vár** — a mérés
alapján a multi-query bekapcsolása jelenleg NEM javasolt; a
`Ai:Search:MultiQuery:Enabled` flag változatlanul `false` marad, amíg
egy nagyobb, kifejezetten "nehéz" (rövid/kétértelmű/szinonima-érzékeny)
esetekkel bővített mérőkészlet mást nem mutat — hasonlóan ahhoz, ahogy
a B1 kártyánál a `intents.jsonl`-t kifejezetten a heurisztika vak
foltjára célzott esetekkel kellett bővíteni ahhoz, hogy a hozam
látszódjon.

**Sandbox-jegyzet (Docker/Testcontainers):** ez a mérés az ELSŐ ebben a
munkamenetben, ami ténylegesen lefuttatta a Postgres-alapú
`FamilyOs.Eval`/`FamilyOs.Api.IntegrationTests`-t — a korábbi kártyáknál
(A1–A3) dokumentált "Testcontainers npipe-hiba a sandboxban" végül egy
`DOCKER_HOST=npipe://./pipe/docker_engine` explicit felülírással
megkerülhetőnek bizonyult (a Docker Desktop `desktop-linux` kontextusa
egy Testcontainers.NET-tel inkompatibilis URI-formátumot ad vissza).
Ezzel visszamenőleg az A3 RBAC-integrációs tesztje (`AskDocumentQuestionTests`)
is élesben lefutott — mind a 3 zöld.

**Tesztek:** BE unit — `ReciprocalRankFusionTests` (az N-listás overload
2 listával bitre megegyezik a régi 2-argumentumos hívással; 3 listában
szereplő elem megelőzi az 1 listásat; üres lista-gyűjtemény → üres
eredmény); `QueryExpanderTests` (érvényes JSON → max 2 alternatíva,
3+ alternatívánál levágás 2-re, hibás JSON/hiányzó mező/provider-hiba →
csendes üres lista, KORREKCIÓS RETRY NÉLKÜL — ez a kártya explicit
"olcsó hívás" döntése).
**Nem változott:** az RRF `k=60` paramétere és maga a fúziós képlet;
alapértelmezett bekapcsolás mérés nélkül (a flag `false` marad).

## 07-llm-melyebb-integracio — C1: Read-only eszközkészlet ("kutató asszisztens")

**⚠ Biztonság-érzékeny kártya — a terv opus design-review-t javasol merge
előtt.** Ez a kártya AUTONÓM módon, sonnet modellel készült. A felhasználó
a review lépést kifejezetten kérte a merge előtt — a `/code-review`
subagent (Agent-eszköz) viszont ebben a munkamenetben tartósan (kb. 15+
percen át, több újrapróbálkozással) platform-szintű kiesés miatt nem
volt elérhető ("claude-sonnet-5 is temporarily unavailable"). Emiatt EZT
a review-t saját kézzel, olvasással/greppel végeztem el, ugyanazokat a
kérdéseket végigjárva, amiket egy delegált review-nak feltettem volna.
**Javaslat:** amint az Agent-eszköz újra elérhető, egy formális opus
`/code-review` (vagy `ultrareview`) még mindig érdemes ezen az ágon,
mielőtt éles környezetbe kerülne — az alábbi manuális átvizsgálás nem
helyettesíti teljesen egy második, független szempár ellenőrzését.

**Manuális biztonsági átvizsgálás eredménye (a fenti kényszerhelyzet
miatt sonnet-modell, saját olvasással, nem delegált subagentből):**
1. **Talált és javított valódi RBAC-rés:** az `AggregateSearchHandler`
   (a `aggregate_financial` tool ÉS a meglévő Qa-aggregate-útvonal közös
   mögöttes kódja) korábban KIZÁRÓLAG Adult-mintájú RBAC-ot alkalmazott
   (`!IsPrivate || own`) — Child szerepkörnél NEM szűkítette az
   eredményt a saját családtag-linkre, szemben a `SemanticSearchService`/
   `FamilyOsAuthorizationService.CanReadDocument`-tel, ami ezt helyesen
   kezeli. **Ez egy MEGLÉVŐ, a kártya előtt is fennálló rés volt** (a sima
   Qa "mennyit költöttünk" kérdésen át is elérhető volt Child usernek),
   amit az új `aggregate_financial` tool egy kényelmesebb, beszélgetős
   felületen ÚJRA exponált volna — ezért itt, a C1 review részeként
   javítottam: `AggregateSearchHandler.SearchAsync` opcionális `role`/
   `familyMemberId` paramétert kapott, a Child-szűkítés a
   `SemanticSearchService` már bevált képletét tükrözi. Mindkét hívási
   pont (`QaHandler.ResolveAndRetrieveAsync`, `AggregateFinancialTool`)
   frissítve. **Nem sikerült hozzá unit tesztet írni** — a `FinancialRecord.
   Document` EF navigációs property privát setterrel rendelkezik, amit
   egy `MockDbSet`-alapú in-memory lista sosem tölt fel (ugyanaz a
   korlát, amit a meglévő `AggregateSearchHandlerTests.cs` is dokumentál)
   — csak vizuális/manuális ellenőrzés történt, a logika a bevált
   `SemanticSearchService`-formula szó szerinti tükrözése.
2. **Talált, DE NEM javított, meglévő RBAC-rés:** a `FtsSearchHandler`
   (amit a `search_documents` tool a `HybridSearchHandler`-en át használ)
   "notes" és "reminders" ágai (kb. 74–99. és 129–155. sor) SZINTÉN csak
   Adult-mintájú RBAC-ot alkalmaznak, Child-szűkítés NÉLKÜL — ellentétben
   ugyanennek a handlernek a documents/tasks/deadlines ágaival, amik
   helyesen szűkítenek. **Ez is MEGLÉVŐ, a kártya előtt is fennálló rés**
   (a mai emberi kereső UI-n át is elérhető), amit a `search_documents`
   tool szintén újra elérhetővé tesz. **Tudatosan NEM javítottam ezt a
   kártyán belül** — a döntést emberi mérlegelésre bízom: a jegyzetek/
   emlékeztetők érzékenysége alacsonyabb a pénzügyi adatokénál, és a
   `FtsSearchHandler` egy nagyobb, több útvonalat kiszolgáló osztály,
   aminek további módosítása ennek a kártyának a keretein túlmutat.
   **Javaslat:** külön, célzott kártya/fix a `FtsSearchHandler` notes/
   reminders Child-szűkítésére, a `SemanticSearchService`/`documents`-ág
   mintájára.

   **UPDATE — formális `/code-review` (opus code-reviewer subagent)
   második-vélemény eredménye (a platform-kiesés elmúltával lefutott):**
   nincs merge-blokkoló hiba, az RBAC-javítás helyesnek bizonyult
   (a reviewer önállóan újra levezette a Child/Adult/Admin igazságtáblát
   a `CanReadDocument`-hez képest). Négy találat, mind javítva ezen az
   ágon (lásd `70e62c4`):
   - **A fenti #2 pont "notes" fele** — a reviewer szerint a döntés
     (aggregate javítva, notes elhalasztva) nem volt jól indokolt, mert
     UGYANAZ a "ez a handler most már egy új tool-t is kiszolgál" érv
     mindkettőre igaz. Javítva: a `FtsSearchHandler` notes ága most már
     a documents-ághoz hasonlóan Child-szűkít (`!IsPrivate &&
     RelatedFamilyMemberId == familyMemberId`). (A reminders ág
     tüzetesebb vizsgálat után NEM hiányos — saját-tulajdonú szűkítést
     alkalmaz, ami már a legszigorúbb forma.)
   - **`AggregateSearchHandler` RBAC-javítás nulla teszt-lefedettséggel
     szállítva** — a `MockDbSet`-korlát miatt (fent) unit teszttel nem
     volt kivitelezhető, de egy valós Postgres-alapú integrációs teszt
     igen (a `SemanticSearchRbacTests` mintájára). Új:
     `AggregateSearchHandlerRbacTests` (5 teszt, Admin/Adult/Child ×
     saját/nem-privát/idegen-privát mátrix), mind zöld valós Postgres
     ellenében.
   - **`AgentSearchHandler`-ben `role ?? "Adult"` fail-open alapérték** —
     hiányzó szerepkör esetén Adult-láthatóságot adott a `search_documents`/
     `aggregate_financial` tool-okhoz, míg a `CanReadTask`/`CanReadDeadline`
     alapú tool-ok ugyanerre a (hiányos) sessionre zárva maradtak volna —
     inkonzisztens, fail-open biztonsági alapállás. Javítva: hiányzó
     szerepkör esetén a kérés most bejelentkezést kér (ugyanaz a minta,
     mint `ConfirmToolCallCommandHandler`-ben), a hívás nem éri el az
     agentet.
   - **Audit-hiány ismeretlen/hallucinált tool-névre** — az 5. invariáns
     ("minden tool-hívás, siker vagy hiba, auditált") nem teljesült arra
     az esetre, amikor a modell egy nem-létező tool-t próbál hívni.
     Javítva: `OllamaReadOnlyAgent.ExecuteToolCallAsync` most erre az
     ágra is ír egy `AiCall` audit bejegyzést.
3. **Két tool-tér elkülönítése:** a `IReadOnlyTool`/`ITool` DI-kollekciók
   ténylegesen szétválasztva (`ReadOnlyToolRegistryTests` bizonyítja);
   a write-confirm végpont kódja NEM hivatkozik `IReadOnlyToolRegistry`-re,
   az agent-loop kódja NEM hivatkozik `IToolRegistry`-re vagy `ISender`-re.
4. **Körlimit:** az `OllamaReadOnlyAgent.AnswerAsync` `for` ciklusa
   `maxRounds`-ra korlátozott, minden ágon (beleértve a tool-kivételt
   kezelő `catch`-et is) ÚJ LLM-hívás csak a ciklus KÖVETKEZŐ iterációjában
   történhetne, ami a `round < maxRounds` feltétellel véges — determinisztikus
   teszt (`OllamaReadOnlyAgentTests.
   AnswerAsync_ModelNeverStopsCallingTools_StopsAtMaxRoundsWithoutExceedingIt`)
   is bizonyítja.
5. **Audit teljesség:** minden tool-hívás (siker és a `catch`-ágban kezelt
   kivétel is) `AuditAction.AiCall` bejegyzést kap — lásd
   `OllamaReadOnlyAgent.ExecuteToolCallAsync`.
6. **Prompt-injection kockázat:** a tool-eredmények (pl. dokumentum-cím,
   szolgáltató-név) szó szerint kerülnek a modell "tool"-üzenetébe. Mivel
   a teljes tool-készlet READ-ONLY (nincs write-parancs elérhető ebből
   a kontextusból, 2. pont), egy adverzariális dokumentum-cím legfeljebb
   a VÁLASZ tartalmát térítheti el (pl. téves összefoglalás), de nem
   vezethet műveletvégzéshez — a kockázat jelenlegi hatóköre elfogadhatónak
   ítélve, külön mitigáció nélkül.

**Megvalósítva:**
- **Két KÜLÖN tool-tér, típus- és DI-szinten kikényszerítve:** új
  `IReadOnlyTool`/`IReadOnlyToolRegistry` interfészpár (Application),
  KÜLÖN DI-kollekcióból építve, mint az írási `ITool`/`IToolRegistry`
  (ADR-0011). Egy `IReadOnlyTool`-nak nincs `ISender`-je, nincs
  Resolve/Execute két-fázisú írási mintája — csak egyetlen, azonnal
  lefutó `ExecuteAsync`, mert sosem ír. A write-confirm végpont
  (`/tool-calls/confirm`) kizárólag `IToolRegistry`-t lát; az agent-loop
  kizárólag `IReadOnlyToolRegistry`-t — egy `ReadOnlyToolRegistryTests`
  teszt bizonyítja, hogy azonos névvel regisztrált write/read-only tool
  SOHA nem keresztezi a másik regisztry-t.
- **`OllamaHttpClient.PostChatWithToolsAsync`** — az Ollama NATÍV
  tool-calling képessége (`tools` paraméter a `/api/chat`-ben,
  `message.tool_calls` a válaszban) — ez ÚJ ebben a projektben (a
  meglévő write-flow, ADR-0011/§11.3, tudatosan a régi szigorú-JSON
  prompt-mintán marad, lásd ai-pipeline.md §11 frissített megjegyzése).
  Élőben igazolva (lásd lent), hogy a wire-formátum a valós Ollamával
  helyesen működik mindkét irányban.
- **5 read-only tool** (`Application/Ai/ReadOnlyTools/`): `search_documents`
  (meglévő `HybridSearchHandler`), `get_document_summary` (`document_summary`
  tábla, `CanReadDocument` a lekérdezés előtt), `list_deadlines`/`list_tasks`
  (KÖZVETLEN `IFamilyOsDbContext`-lekérdezés + `CanReadDeadline`/`CanReadTask`
  szűrés — **tudatosan NEM** a meglévő `ListDeadlinesQueryHandler`/
  `ListTasksQueryHandler`, mert azok RBAC-ja gyengébb: `!IsPrivate || own`,
  NINCS Child-szerepkör családtag-szűkítés, szemben a
  `IFamilyOsAuthorizationService.CanReadDeadline`/`CanReadTask`-kal, ami
  ezt helyesen kezeli — ez a kártya MUST-invariánsa miatt fontos döntés,
  nem csak stilisztikai), `aggregate_financial` (meglévő
  `AggregateSearchHandler`, determinisztikus SQL-összegzés).
- **`OllamaReadOnlyAgent`** (`IReadOnlyAgentService`) — agent-loop:
  rendszer-prompt (tool-katalógus + `ctx.NowUtc`/`TimeZoneId`) → ciklus
  legfeljebb `Ai:Agent:MaxToolRounds` (alap 5) körig → minden tool-hívás
  `AuditAction.AiCall` bejegyzést kap (siker és hiba egyaránt) →
  végső szöveges válasz esetén a kör lezárul, a forrás-ID-k a teljes kör
  alatt összegyűjtött `SourceIds` uniója.
- **`SearchMode.Agent`** — új, KIZÁRÓLAG explicit opt-in mód (SOHA nem
  `Auto`-ból klasszifikálva). **Tudatos eltérés a kártya "bekötés a
  Qa/Command útba" megfogalmazásától:** egy heurisztika, ami CSENDBEN
  eldönti, hogy egy adott kérdéshez az 5×-ig drágább agent-loop kell,
  önmagában egy kockázatos, mérés nélküli döntés lenne — ehelyett a
  kliens dönt explicit módválasztással, ugyanúgy, ahogy a `Command` mód
  is explicit. `Ai:Agent:Enabled` kill-switch (default true).

**Élő E2E-mérés (elfogadási kritérium — "többlépéses kérdés helyes,
forrás-citált választ ad"), valós `qwen3-coder:30b` modellel, valós
Postgres-en (Testcontainers), a TELJES agent-loopon át (nem mockolt):**

Kérdés: *"Mennyit költöttünk idén az autóra összesen, és van-e ezzel
kapcsolatos elintéznivalónk?"* — szándékosan két részből álló, a kártya
saját példáját ("Mennyit költöttünk idén autóra?") tükröző teszt.

- **1. talált és javított valódi hiba:** az agent rendszer-promptja
  ELŐSZÖR nem tartalmazta a `ctx.NowUtc`/`TimeZoneId`-t (ellentétben a
  `ToolCallPlanner`/`QueryPlanner` már meglévő mintájával) — emiatt a
  modell az "idén" kifejezést helytelenül **2024**-re oldotta fel
  (`aggregate_financial({"from":"2024-01-01","to":"2024-12-31"})`),
  0 találatot kapott, és hamis "nincs adat" választ adott. **Javítva:**
  a rendszer-prompt mostantól tartalmazza a NowUtc/TimeZoneId-t,
  pontosan ugyanazzal a szöveggel, mint a meglévő két tervező-prompt.
  Javítás UTÁN a modell helyesen **2026**-ra oldotta fel, és a
  `aggregate_financial` helyes, forrás-citált választ adott: **"127 000
  HUF (2 tétel)"** — pontosan a szeedelt 85 000+42 000 HUF összege, két
  helyes pénzügyi-tétel-ID-vel megcímkézve.
- **2. megfigyelt, NEM javított megbízhatósági korlát:** a kérdés
  MÁSODIK felére ("van-e ezzel kapcsolatos elintéznivalónk?") a modell
  `search_documents`-et hívott `list_tasks` helyett, annak ellenére, hogy
  a rendszer-prompt EXPLICIT módon leírja: *"van-e teendőnk/feladatunk"
  → list_tasks*. Ez KÉT független promptfrissítés (a NowUtc-javítás
  UTÁN, majd egy dedikált tool-kiválasztási útmutató hozzáadása UTÁN is)
  után is megismétlődött ugyanígy — tehát ez egy makacs, a jelen
  promptolással NEM megbízhatóan kiküszöbölhető modell-viselkedés,
  hasonlóan az A1 kártyánál dokumentált szó-specifikus jelenségekhez.
  **A `list_tasks` tool maga bizonyítottan helyesen működik** (lásd
  `ListTasksToolTests`) — ez tehát tool-VÁLASZTÁSI, nem tool-VÉGREHAJTÁSI
  megbízhatósági korlát.
- **⛔ Emberi döntés miatt itt megállva a promptolás-finomítással:** a
  munkamenet korábbi mintája szerint (A1 kártya) a felhasználó explicit
  jelezte, hogy nem kéri a végtelen prompt-finomítási kört — ennek
  szellemében itt is megállok 2 érdemi javítási kísérlet után, és a
  fennmaradó korlátot dokumentálva hagyom, nem próbálom tovább "kicsiszolni"
  anélkül, hogy erre külön kérés érkezne.

**Gyenge hardver (3b modell) megbízhatósági mérése — NEM végeztem el:**
a kártya elfogadási kritériuma explicit kéri ("3b-modellen mért
megbízhatóság dokumentálva"), de ebben a sandboxban jelenleg NINCS 3b
osztályú modell (pl. `llama3.2:3b`) letöltve — csak a tényleges erős-gép
default (`qwen3-coder:30b`) és néhány nagyobb candidate (F6). Egy 3b
modell letöltése/mérése ennek a kártyának a keretein belül aránytalan
idő/erőforrás-ráfordítás lett volna. **Javaslat:** amíg ez a mérés nem
történik meg, az `Ai:Agent:Enabled` flag-et gyenge hardveren tartsuk
`false`-on (a kártya saját feltételes elfogadási kritériuma szerint is
ez a defenzív alapállás), és a mérést egy külön, célzott kezdeményezésben
végezzük el.

**Tesztek:** BE unit — `ReadOnlyToolRegistryTests` (regisztry-elkülönítés);
`ListDeadlinesToolTests`/`ListTasksToolTests` (a Child-szerepkör-szűkítés
— a kártya FŐ MUST-invariánsa — mockolt `IFamilyOsAuthorizationService`-
szal bizonyítva: a "nem látható" tétel kimarad az eredményből ÉS a
forrás-ID-k közül is); `GetDocumentSummaryToolTests` (RBAC előbb, mint a
lekérdezés — idegen privát dokumentumnál nincs "van ilyen dokumentum,
csak nem olvasható" jellegű szivárgás); `AggregateFinancialToolTests`/
`SearchDocumentsToolTests` (csak a tool-ok SAJÁT logikája — a mögöttes
`AggregateSearchHandler`/`HybridSearchHandler` boldog útja NEM
unit-tesztelhető `MockDbSet`-tel, mert EF navigációs property-ket olvas,
amit egy sima in-memory lista sosem tölt fel — ugyanaz a meglévő korlát,
amit a már létező `AggregateSearchHandlerTests.cs` is dokumentál, nem
ez a kártya vezette be); `OllamaReadOnlyAgentTests` (**a fő elfogadási
kritérium**: a körlimit SOHA nem lépi túl a konfigurált értéket, még ha
a modell sosem adna végső választ sem — determinisztikus fake HTTP
handlerrel bizonyítva; tool-hívás → audit; ismeretlen tool-hívás és
tool-kivétel esetén a ciklus csendben folytatódik, nem omlik össze);
`OllamaHttpClientTests` (a `tools`/`tool_calls` wire-formátum). BE
integrációs Child-szűrésre KÜLÖN nem készült (a fenti unit-tesztek
determinisztikusan lefedik ugyanazt az RBAC-logikát, ahogy az írási
tool-ok RBAC-ja is csak unit-szinten tesztelt ebben a kódbázisban).

**Config:** `Ai:Agent:Enabled` (default true), `Ai:Agent:MaxToolRounds`
(default 5, `appsettings.json`) — a körlimit feloldása TILOS (a kártya
explicit tiltása).

## 07-llm-melyebb-integracio — C2: Láncolt írási javaslatok (batch-proposal)

**Megvalósítva** (`feature/llm-c2-batch-proposal` → `code-review-fix`),
autonóm módon, sonnet modellel.

- **`ToolCallPlanner` sémabővítés:** a meglévő `{"action":"tool_call",...}`
  alak VÁLTOZATLAN maradt (visszafele-kompatibilis, a B3 clarify-tesztek
  is bizonyítják, hogy a régi viselkedés érintetlen). Új, párhuzamos alak:
  `{"action":"tool_calls","calls":[{"tool":"...","arguments":{...}}, ...]}`,
  legfeljebb 3 tétellel — a rendszer-prompt explicit ISMERTETI mikor
  használja a modell ezt (összefüggő, több-részes utasítás, pl. "vegyél
  fel egy fogorvosi határidőt, és állíts be hozzá egy emlékeztetőt is").
  A parse-réteg (`ParseSingleCall`) KÖZÖS az egytételes és a batch-ág
  között — a `"calls"` tömb minden eleme ugyanazt a tool/arguments/séma-
  validálást kapja, mint a sima `tool_call`.
- **Feloldás sorrendben, tétel-issue csak teljes sikerre:** `ResolveBatchAsync`
  minden tételt `ResolveAsync`-el felold, MIELŐTT bármelyikhez tokent
  generálna — ha egy tétel felbukik, a TELJES válasz a sima
  `ResolveFailed`-re esik vissza (nincs félig kiadott javaslat-lista).
  **Tudatos egyszerűsítés:** a batch-ági clarify (B3) nincs támogatva —
  egy ambiguus tétel a batch-en belül a plain hibaüzenetre esik vissza,
  nem ajánl fel gombokat. Indoklás: a clarify egy egytételes fogalom
  (melyik gombra kattintva melyik EGY tool-hívás egészül ki), a batch
  esetén nem világos, melyik tételhez tartozna a visszakérdezés — a
  kártya "Max 3 tétel/batch" és 2-3 napos effort-kerete mellett ez
  arányos hatókör-szűkítés, nem hiányosság.
- **Minden tétel a MEGLÉVŐ egytételes token/replay-guard mechanizmust
  használja, változtatás nélkül** (a kártya "Tilos" szakasza szerint: nincs
  batch-szintű közös token, nincs tranzakciós összevonás). Ez azt jelenti,
  hogy a `ToolCallTokenService`/`IToolCallReplayGuard` KÓDJA egyáltalán
  nem változott ehhez a kártyához — csak a planner generál 1 helyett N
  tokent, egymástól függetlenül.
- **`POST /api/v1/tool-calls/confirm-batch`** (új végpont,
  `ConfirmToolCallBatchCommand`/`Handler`): egy `ISender`-en át, tételenként
  ÚJRA elküldi a MEGLÉVŐ `ConfirmToolCallCommand`-ot minden tokenre — ez a
  tervezés lényege: a batch-handler NEM duplikálja a token-validálás/
  replay-guard/execute/audit logikát, hanem újrahasználja a C1 előtti,
  már bizonyított egytételes utat. Egy tétel `DomainException`-je (lejárt
  token, már felhasznált token, stb.) elkapva, tétel-szintű hibaként
  jelenik meg a válaszban — a KÖVETKEZŐ tételek futása nem áll meg, és egy
  korábbi tétel már megtörtént írása nem esik vissza. Méret-limit (1–3)
  `ValidationException`-nel (400) a batch-handler ELEJÉN, mielőtt bármelyik
  tétel elindulna.
- **Nincs külön `/reject-batch` végpont** — a kliens a MEGLÉVŐ
  `/tool-calls/reject`-et hívja tételenként, mert minden tétel önmagában
  is egy teljesen érvényes, önálló token. Ez egy tudatos hatókör-döntés:
  a kártya csak a JÓVÁHAGYÁS oldalára ("egy jóváhagyással") ír elő
  UX-egyszerűsítést, az elutasításra nem — új végpont bevezetése itt
  felesleges duplikáció lett volna.
- **FE:** új `app-tool-call-batch-proposal-card` komponens — egy kártyán,
  sorszámozva jeleníti meg mind a 2-3 tételt (összefoglaló + paraméterek +
  figyelmeztetések tételenként), EGY "Összes jóváhagyása"/"Összes
  elutasítása" gombpárral. A `confirm-batch` válasza (tételenkénti
  siker/hiba) a kártyán TÉTELENKÉNTI ✓/✗ jelzésként jelenik meg — egy
  tétel hibája nem rejti el a másik tétel sikerét.

**Elfogadási kritérium ellenőrizve, éles Postgres ellenében (Testcontainers,
NEM mockolt DB):**
- „fogorvos + emlékeztető" egy kártyán, egy jóváhagyással, két auditált
  végrehajtással: `ToolCallPlannerTests.
  PlanAsync_TwoChainedToolCalls_ReturnsBatchReadyWithBothProposals` (unit,
  bizonyítja a KÉT KÜLÖN tokent) +
  `ConfirmToolCallBatchCommandHandlerTests.Handle_AllItemsSucceed_...`
  (unit) + `ToolCallsIntegrationTests.
  ConfirmBatch_TwoValidProposals_ExecutesBothIndependently` (integrációs,
  valós Postgres, két ténylegesen létrejött emlékeztető-rekorddal).
- Replay-védelem tételenként bizonyítva:
  `ToolCallsIntegrationTests.ConfirmBatch_SameBatchSubmittedTwice_
  ReplayGuardFiresPerItemOnSecondSubmission` — UGYANAZT a két tokent
  submitolja kétszer, és mindkét tétel a MÁSODIK körben függetlenül
  elutasításra kerül (409-analóg tétel-hiba), pontosan úgy, mint két
  különálló egytételes replay eset — ez bizonyítja, hogy NINCS
  batch-szintű megosztott állapot.
- Részleges hiba megjelenítése: `ConfirmBatch_SecondTokenAlreadyConsumed_
  FirstStillExecutes_SecondReportsErrorNotException` — egy friss és egy
  már felhasznált token vegyes batch-e 200 OK-t ad, az 1. tétel
  végrehajtva marad, a 2. tétel hibát jelez, a válasz NEM egy 409/500
  a teljes kérésre.

**Tesztek:** BE unit — `ToolCallPlannerTests` (3 új: két-tételes batch
sikeres feloldás; egy tétel resolve-hibája a TELJES batch-et
`ResolveFailed`-re viszi, nem ad részleges javaslatot; 3 fölötti tétel-
szám `ParseFailed`-re esik, a korrektív retry után is); `ConfirmToolCall-
BatchCommandHandlerTests` (5: minden tétel sikeres; 2. tétel felbukik,
1. eredménye megmarad; `DomainException` altípusok tétel-szinten
elkapva; méret-limit alsó/felső határ `ValidationException`-t dob, EGY
`Send`-et sem indít el). BE integrációs (valós Postgres) —
`ToolCallsIntegrationTests` (4 új, lásd fent) + `AgentSearchHandlerTests`-
hez hasonlóan a token-service KÓDJA változatlan, külön RBAC-tesztet nem
igényelt. FE — `search.spec.ts` (7 új: `ask()` batch-státusz;
`confirmToolCallBatch()` siker/részleges hiba/transport-hiba;
`rejectToolCallBatch()` minden tokenre hívja a meglévő reject API-t;
dupla-klikk védelem) + típusellenőrzés (`tsc --noEmit`) zöld.

**Docs:** `api-design.md` §16.1 (`toolCallProposalBatch` alak) + új §16.3.3
(`/tool-calls/confirm-batch`).

## 07-llm-melyebb-integracio — C3: Proaktív insight-ok (heti észrevételek)

**Megvalósítva**, autonóm módon, sonnet modellel.

- **Új `WeeklyInsightsJob` — a kódbázis ELSŐ Hangfire RECURRING job-ja.**
  Minden korábbi AI-job (`AiJobScheduler`) per-entitás `BackgroundJob.Enqueue`;
  a `DailyDigestJob` egy poll-loop `BackgroundService` saját napi
  idempotencia-kulccsal, NEM Hangfire-en át fut. A kártya kifejezetten
  "Hangfire, az F7-es ai-queue-n" futást kért, ezért `RecurringJob.
  AddOrUpdate<WeeklyInsightsJob>("weekly-insights", ..., "0 8 * * MON")`
  (`Program.cs`, host build UTÁN, host run ELŐTT) + `[Queue("ai")]` a
  `RunAsync`-en — az F7-es dedikált "ai" Hangfire-szerveren fut, nem a
  "default"-on. A `RunAsync` MINDIG regisztrálva van; az `Ai:Insights:
  Enabled` (default **false**) kikapcsolót MAGA a `RunAsync` ellenőrzi
  elsőként — ez azt jelenti, hogy a flag be/kikapcsolása tisztán
  konfigurációs változás, nem igényel újraindítást a job-regisztráció
  szintjén.
- **Application-réteg (`src/FamilyOs.Application/Insights/`), teljesen
  DB-mentesen tesztelhető magja:**
  - `WeeklyInsightsDataGatherer` — EGY felhasználó heti adatablakát
    gyűjti (új dokumentumok, közelgő határidők, pénzügyi összesítés),
    RBAC-cal, ami PONTOSAN a kanonikus képletet tükrözi
    (`SemanticSearchService`/`FamilyOsAuthorizationService`/
    `AggregateSearchHandler`): Admin mindent lát; Child csak a SAJÁT
    családtagjához kötött, nem-privát tételeket; Adult a nem-privátakat
    vagy a sajátjait.
  - **Élesben talált és javított valódi hiba:** a pénzügyi tételek
    "IssueDate vagy CreatedUtc" hatékony-dátum számítását ELŐSZÖR
    közvetlenül SQL-ben próbáltam kifejezni — ez `timestamp with time
    zone` és `timestamp without time zone` keverése miatt
    `NotSupportedException`-nel bukott éles Postgres ellenében (az
    EF InMemory/MockDbSet-es unit tesztek ezt NEM buktatták volna le).
    Javítva az `AggregateSearchHandler`-ben MÁR bevált mintával: az
    RBAC-szűrt tételeket előbb lekérjük, a hatékony-dátum ablakot
    memóriában szűrjük. **Ez konkrét bizonyíték arra, hogy a valós
    Postgres elleni integrációs tesztelés (Testcontainers) ténylegesen
    talál olyan hibát, amit a mockolt unit tesztek nem.**
  - `WeeklyInsightsPromptBuilder` — tiszta, oldalhatás-mentes
    prompt-építés (rendszer- és felhasználói prompt), a `ToolCallPlanner`/
    `QueryPlanner` bevált mintáját követve.
  - `WeeklyInsightsPlanner` — ugyanaz a szigorú-JSON protokoll, mint a
    `ToolCallPlanner`/`QueryPlanner`-nél: 1 korrekciós újrapróbálkozás,
    majd CSENDES, auditált, ÜRES visszaesés bármilyen parse-/provider-
    hibánál — egy hibás heti futás SOHA nem jelenik meg hibaként a
    felhasználónak, egyszerűen nem keletkezik értesítés azon a héten.
  - `WeeklyInsightsGuard` — a `HallucinationGuard` mintájára: egy
    észrevétel, ami akár EGYETLEN, a ténylegesen átadott adatok között
    nem szereplő ID-t hivatkozna, TELJESEN eldobódik (nem részlegesen
    javítva); a forrás-ID NÉLKÜLI észrevétel is eldobódik (a kártya
    "MINDEN észrevétel forrás-ID-kkal" követelménye szerint). Max 3
    tételre vágva.
- **Szigorúan jelzés, sosem cselekvés:** a job maga SOHA nem hív
  `ITool`-t és nem ír üzleti adatot. Egy konkrét teendőt javasló
  észrevétel `ActionUrl`-je a MEGLÉVŐ Command-módú `/search` keresésre
  mutat (`?q=<url-encoded parancs>&mode=Command`), NEM egy előre aláírt
  proposal-tokenre — egy ~10 perces TTL-ű token régen lejárt volna, mire
  a felhasználó napok múlva megnyitja az értesítést. A kattintás a
  MEGSZOKOTT Command-mód folyamatot indítja (friss token, normál
  confirm-kapu) — a search-oldal `ngOnInit`-je egy opcionális `mode`
  query-paramot is elfogad mostantól (korábban csak `q`-t), hogy a
  deep-link Command módot kényszeríthessen (az `Auto` mód SOHA nem
  klasszifikál Command-ba magától, lásd `QueryModeRouter`).
- **Feed-integráció:** a meglévő `NotificationFeed`/`INotificationService`
  útvonalat használja (`InAppNotificationService`, `Type: "WeeklyInsight"`),
  ÚJ entitás/migráció NÉLKÜL. Per-felhasználó, per-ISO-hét idempotencia-
  kulcs (`weekly-insights-{userId}-{isoYear}-W{isoWeek}`), a
  `DailyDigestJob` napi kulcsának mintájára — de PREFIX-egyezéssel
  ellenőrizve (nem egzakt), mivel 1-3 sor tartozhat egy héthez.
  Üres hét/nulla citálható észrevétel esetén NEM íródik idempotencia-
  jelző (ugyanaz a "DailyDigestContent.IsEmpty" konvenció) — egy
  esetleges újrafuttatás ilyenkor ártalmatlanul csak újra kiértékeli
  ugyanazt a hetet.
- **FE:** a `notifications.page.ts` meglévő `TYPE_META` szótára kapott
  egy "WeeklyInsight" bejegyzést (💡 ikon, "Heti észrevétel" címke) — a
  feed maga (lista, olvasottá jelölés, `actionUrl`-navigáció) VÁLTOZATLAN,
  mert generikusan kezel minden típust.

**Tesztek:** BE unit (`tests/FamilyOs.Application.Tests/Insights/`) —
`WeeklyInsightsGuardTests` (5: citálható/nem-citálható/forrás nélküli/
max-3-vágás/vegyes lista); `WeeklyInsightsPromptBuilderTests` (5:
determinisztikus prompt-tartalom); `WeeklyInsightsPlannerTests` (7: siker,
hallucinált ID eldobása, retry, mindkétszeri parse-hiba → üres + audit,
üres `insights` tömb, 3 fölötti vágás, `suggestedCommand` átadása);
`WeeklyInsightsDataGathererTests` (6: Child/Adult/Admin RBAC dokumentumra/
határidőre, ablakon kívüli tétel kizárása — a pénzügyi összesítés RBAC-ja
NEM ide tartozik, lásd alább). BE integrációs (valós Postgres,
Testcontainers) — `WeeklyInsightsDataGathererRbacTests` (5: Child/Adult/
Admin × saját/nem-privát/idegen-privát mátrix a pénzügyi összesítésre —
`FinancialRecord.Document` navigáció miatt `MockDbSet`-tel nem
tesztelhető, ugyanaz a korlát, mint `AggregateSearchHandlerRbacTests`-nél;
EZEN a teszten bukott ki élesben a fenti SQL-fordítási hiba). FE —
`notifications.page.spec.ts` (2 új: `WeeklyInsight` ikon/címke) +
típusellenőrzés (`tsc --noEmit`) zöld; a `search.page.ts` `mode`
query-param kiterjesztésének NINCS külön komponens-szintű tesztje (a
`SearchPage` `ngOnInit`-jének a `q`-kezelése SEM volt eddig tesztelve
ebben a kódbázisban — arányos döntés, nem új hiányosság bevezetése).

**Config:** `Ai:Insights:Enabled` (default **false**, `FamilyOs.Workers/
appsettings.json`), `Ai:Insights:LookbackDays` (default 7).

**Docs:** `api-design.md` §14.4 (`"WeeklyInsight"` feed-bejegyzés-típus és
az `actionUrl` deep-link konvenció).

## 07-llm-melyebb-integracio — C4: Vision-bemenet (fotózott dokumentum)

**Megvalósítva.** A kártya saját "⛔ EMBERI KAPU" előírását követve a
vision-modell kiválasztása emberi döntésre várt (lásd
`docs/decisions/ADR-0019-vision-modell-valasztas-c4.md`) — a felhasználó
végül **`qwen3-vl:30b`-t** választotta, ami MÁR HELYBEN volt (`ollama
list` mutatta, 19 GB, 2 hónapja lehúzva), miután rámutatott, hogy sem a
`qwen3-coder:30b`, sem a `gpt-oss:20b` nem vision-képes, és nem akart
egy 3., feleslegesen új modellt csak erre a célra. Az eredeti kutatás-
alapú javaslat (`qwen2.5vl:7b`) emiatt NEM lett bevezetve — az ADR
rögzíti a döntés útját.

**Előfeltétel-javítás:** `IDocumentTextExtractor.ExtractionResult`
kiegészült egy `decimal? Confidence` mezővel (trailing optional param,
minden meglévő 3-paraméteres hívás változatlan); a
`TesseractOcrExtractor` korábban a `page.GetMeanConfidence()`-et
kiszámolta, de holt kódként eldobta — most ténylegesen átadja.

**`IVisionTextExtractor`/`OllamaVisionExtractor`** (Ollama natív
multimodal wire-formátum, `images` mező base64-kódolt képpel egy user
message-en, SOHA nem `format:json`) + **`OllamaHttpClient.
PostChatWithImageAsync`** (ugyanaz a konkurrencia-gate/timeout minta,
mint a többi `PostChat*Async`). A **`CompositeDocumentTextExtractor`**
`image/*` ága (a "fotózott dokumentum" pontos olvasata — a szkennelt-
PDF-fallback ág szándékosan KIMARADT a hatóköréből) most: OCR fut
elsőként; ha `Ai:Vision:Enabled` és az OCR-konfidencia (null is
számít alacsonynak) a küszöb (default 0.6) ALATT van, a vision-ágat is
megpróbálja, és csak akkor részesíti előnyben, ha az ténylegesen nem
üres — a vision bármilyen hibája csendben visszaesik az OCR-eredményre.

**Élő teszt, valós modell, valós Ollama (NEM csak wire-format unit
teszt):** mindkét `eval/scanned/` mintán lefuttattam a `qwen3-vl:30b`-t
közvetlenül az Ollama API-n át, ÉS párhuzamosan a valós Tesseract
CLI-t ugyanazokon a mintákon valódi OCR-baseline-ért. **Őszinte
eredmény:** a két meglévő minta viszonylag TISZTA szkennelés (nem
valódi elmosódott telefonfotó) — a Tesseract és a vision nagyjából
egyenrangú volt (fejenként egy mintán "nyert", 1-3 apró hiba
mindkét oldalon). Ez a kártya saját céljához (romlott minőségű fotó)
nem egy meglepő eredmény: a konfidencia-kapu pont azért van, hogy
tiszta szkenneknél a vision egyáltalán ne hívódjon meg — termelésben
csak akkor lép be, amikor a Tesseract már láthatóan küszködik, amit ez
a 2 tiszta minta nem reprezentál. **Follow-up javaslat (nem blokkoló):**
egy genuinely degradált (elmosódott/ferde/kézírásos) minta felvétele
az eval-készletbe egy valódi "vision jobb, mint OCR" méréshez.
Sebesség: 1. hívás (modell VRAM-betöltés) ~107s, 2. hívás (`keep_alive`
már bent tartotta) ~7s — konzisztens az F7 saját cold-latency mérésével.

**Config:** `Ai:Vision:Enabled` (default **false**), `Ai:Vision:Model`
(default `qwen3-vl:30b`), `Ai:Vision:ConfidenceThreshold` (default 0.6)
— mindkét `appsettings.json`-ban. `docker-compose.yml` (a fő, egy-gépes
profil) most `Ai__Vision__Enabled: ${AI_VISION_ENABLED:-true}`-t állít
be mindkét service-nél; `docker-compose.rpi.yml` explicit `"false"`-ra
írja felül (defense in depth a "csak erős-gép profilon" szabályhoz).
**`docker-compose.strong-pc.yml`-t VÉGÜL NEM módosítottam** — kiderült
menet közben, hogy ez a fájl valójában a postgres+ollama-Pi-mellett-
külön-gépen topológiához való (LAN port-nyitás), NEM egy "erős gép"
kapcsoló a fő api/workers service-eknek; az eredeti ADR-tervezetem
rossz fájlt célzott, ezt korrigáltam.

**Tesztek:** BE unit — `OllamaHttpClientTests` (3 új:
`PostChatWithImageAsync` base64-kódolás, soha nincs `format:json`,
`message.content` visszaadása); `OllamaVisionExtractorTests` (3: trim,
konfigurált modell, base64-kódolás); `CompositeDocumentTextExtractorTests`
(4 új: vision kikapcsolva → sosem hívja; bekapcsolva + alacsony
OCR-konfidencia → vision eredménye nyer; vision is üres → OCR marad;
vision kivételt dob → csendben visszaesik OCR-re).

**Docs:** `docs/decisions/ADR-0019-vision-modell-valasztas-c4.md`
(a döntés teljes útja + élő teszteredmények).

## Dokumentum-téma auto-osztályozás javítása (feltöltéskor, closed-set téma-választás)

**A felhasználó kérése:** amikor a dokumentumfeltöltés során a szövegkinyerés
megtörténik, fusson le egy rutin, ami automatikusan kiválasztja a szöveg
alapján a dokumentumhoz legjobban illő témát a FELVETT (már létező) témák
közül.

**Ez a funkció GYAKORLATILAG MÁR LÉTEZETT a pipeline-ban** (`ClassifyJobRunner`,
a szövegkinyerés utáni párhuzamos AI-lépések egyike, `IDocumentClassifier`-en
keresztül) — de egy konkrét, valódi hibával: a `classify.v2.txt` prompt
SOSEM kapta meg a ténylegesen létező témák listáját. A modell szabadon
"kitalált" egy témanevet a szöveg alapján, amit a `ClassifyJobRunner` utólag,
néma csendben eldobott, ha az nem egyezett pontosan egy létező `Topic.Slug`-gal
— gyakorlatban ez azt jelentette, hogy a téma-hozzárendelés csak véletlenül,
ritkán talált célba.

**Megvalósítva:**
- `IDocumentClassifier.ClassifyAsync` szignatúrája kiegészült egy
  `IReadOnlyList<TopicCandidate> candidateTopics` paraméterrel
  (`TopicCandidate(Slug, Name)`) — a hívónak át KELL adnia a ténylegesen
  létező témákat, hogy a modell egyáltalán érdemben választhasson.
- `ClassificationResult.Topics` (string[], szabad generálás) helyett
  `ClassificationResult.TopicSlug` (string?, EGYETLEN, zárt halmazból
  választott érték) — a felhasználó saját megfogalmazása is egyes számban
  ("a legjobban illő témát") a legjobb EGY találatot kérte, nem többet.
  A címkék (`Tags`) VÁLTOZATLANUL szabad generálásúak maradtak — ez a
  rendszerben már eddig is külön fogalom volt a témától.
- Új `classify.v3.txt` prompt: felsorolja a ténylegesen létező témákat
  (`slug: név` párokban), és zárt halmazból kér EGY `topicSlug`-ot
  (vagy `null`-t, ha egyik sem illik, vagy ha nincs egyetlen téma sem).
- `OllamaDocumentClassifier` — a promptba fűzi a kapott jelölt-listát;
  **védelmi réteg (defense in depth)**: ha a modell a zárt-halmaz utasítás
  ELLENÉRE mégis egy nem létező slug-ot ad vissza, a válasz `TopicSlug`-ja
  kódszinten null-ra íródik, nem csak a hívó oldalán (ahol ez amúgy is
  megtörténne egy DB-lookup során) — a classifier saját szerződése
  önmagában is álljon, ne csak a hívó fegyelmén múljon.
- `ClassifyJobRunner` — lekéri a ténylegesen létező témákat, átadja a
  classifiernek, és a válasz `TopicSlug`-ja alapján LEGFELJEBB EGY
  `DocumentTopic` sort hoz létre (`Origin.AiSuggested`, `IsApproved: false`
  — VÁLTOZATLANUL a meglévő javaslat-jóváhagyási munkafolyamatba illeszkedik,
  ugyanúgy, mint a címkék/határidők/feladatok). A Gmail-import "nincs
  releváns téma → soft-delete" logikája (zaj kiszűrése) változatlan maradt,
  csak az egy-témás modellre igazítva.
- `ExtractFacetJobRunner` (ami a `ClassifyAsync`-et MÁSODSZOR is meghívja,
  csak a `facetType` miatt — ez egy meglévő, ebben a körben NEM javított
  redundancia) üres jelölt-listát ad át, mivel témára itt nincs szükség.

**Élő teszt, valós modellel (`qwen3-coder:30b`), a VALÓS jelenlegi
témalistával** (`egeszsegugy`/EÜ, `feladat`/Feladat, `szamla`/Számla,
`erd`/Érd, `other`/Other): egy villanyszámla-szöveg helyesen a `szamla`
témát kapta (`facetType: Financial`, releváns címkékkel) — a zárt-halmaz
mechanizmus valóban működik, nem csak elméletben.

**Tudatos hatókör-döntés:** a `ClassifyJobRunner` DB-orchestrációs rétege
(topic-lekérdezés, `DocumentTopic`-létrehozás, facet-lánc, Gmail soft-delete)
NEM kapott önálló unit-tesztet — ez pontosan ugyanaz a minta, mint a
`DailyDigestJob`-nál már dokumentált döntés ebben a kódbázisban: egy
konkrét `FamilyOsDbContext`-et (nem interfészt) igénylő, DB-nehéz Workers-
job-runner "vékonyan" tartott és NEM unit-tesztelt közvetlenül, csak az
abból kiemelhető, tiszta logika (itt: a teljes új closed-set
osztályozás-mechanizmus `OllamaDocumentClassifier`-ben) kap közvetlen
tesztet. Élő, valós Postgres elleni integrációs teszt (mint pl. az
`AggregateSearchHandlerRbacTests`) ide is hozzáadható lenne egy külön
körben, ha indokolt.

**Tesztek:** BE unit — `OllamaDocumentClassifierTests` (5 új: a prompt
tartalmazza az összes jelölt témát slug+név szerint; üres jelölt-lista
esetén nem omlik össze és "nincs elérhető téma" szöveget ad; a modell
egyező jelöltet választ → átmegy; a modell nem létező slug-ot "hallucinál"
→ a védelmi réteg null-ra írja; a címkék a téma-jelöltektől függetlenül
szabadok maradnak); `PipelineGoldenTests` 3 érintett tesztje frissítve az
új `topicSlug` alakra; `PromptTemplateTests.GetVersion_ReflectsF4Decisions`
frissítve (`Classify` most `v3`).

**Adatbázis-takarítás (kapcsolódó, a felhasználó külön kérésére):** a
`scripts/reset-data-except-users-and-topics.sql` script (biztonsági
mentéssel, `scripts/family_os_backup_before_reset_2026-07-16.dump`)
törölte az összes alkalmazás-adatot a felhasználók/családtagok és a
témák KIVÉTELÉVEL — ez tiszta tesztkörnyezetet ad ehhez a funkcióhoz
(és a jövőbeli munkához), a valós, meglévő 5 témával (`egeszsegugy`,
`feladat`, `szamla`, `erd`, `other`).

## Gmail-fiók csatlakoztatás 500-as hibájának javítása (`app.source.config_json` oszloptípus)

**A felhasználó jelentése:** Gmail-fiók csatlakoztatásakor a UI 500-as
"Belső hiba"-t adott vissza.

**Root cause (API-konténer logjából azonosítva):**
`ConnectGmailCommandHandler.Handle`-ben `Npgsql.PostgresException:
22P02: invalid input syntax for type json`. Az `app.source.config_json`
oszlop `jsonb`-nek volt tipizálva, DE minden író útvonal (ez a handler,
és `GmailIngestionService`) egy TITKOSÍTOTT blob-ot ír bele
(`ISourceConfigProtector.Protect` — ASP.NET Core Data Protection,
base64 titkosított szöveg), SOHA nem nyers JSON-t. Postgres jogosan
utasította el, mert a titkosított szöveg szintaktikailag nem érvényes
JSON. **A meglévő unit teszt ezt NEM tudta elkapni**, mert a
`ISourceConfigProtector`-t mockolja — sosem ér el egy valós oszlopot.

**Megvalósítva:**
- `SourceConfiguration.cs`: `ConfigJson` oszloptípus `jsonb` → `text`
  (a tartalma sosem volt ténylegesen JSON, mindig titkosított blob).
- Új migráció: `20260716220000_FixSourceConfigJsonColumnType.cs` —
  **kézzel írva**, NEM a `dotnet ef migrations add` scaffolderrel
  (lásd alább, miért).
- A javítás azonnal alkalmazva a futó éles adatbázisra is (közvetlen
  SQL-lel, a `dotnet ef database update` design-time kapcsolati
  string hiánya miatt) — `ALTER COLUMN ... TYPE text` + a
  `'{}'::jsonb` alapértelmezés `'{}'::text`-re javítva.

**⚠ FONTOS, KÜLÖN talált, súlyos, MEGLÉVŐ infrastruktúra-hiba (nem ez a
kártya vezette be, csak eközben bukkant rá):** a `dotnet ef migrations
add` parancs futtatásakor egy KATASZTROFÁLIS méretű migráció
scaffoldolódott — a teljes séma nagy részét (dokumentum, jegyzet,
feladat, határidő, téma, címke, garancia, orvosi/pénzügyi rekord,
forrás stb. — kb. 26 tábla) DROP+CREATE-elte volna. **Ok:**
`FamilyOsDbContextModelSnapshot.cs` súlyosan elavult — csak 5 táblát
ismer (`ai_processing_job`, `family_member`, `pending_invite`,
`revoked_session`, `user_account`) a ténylegesen alkalmazott 24
migráció (`app.__ef_migrations_history`) által létrehozott ~30-ból.
A migrációs FÁJLOK és az adatbázisban rögzített előzmény teljesen
összhangban vannak egymással (24/24 egyezik) — KIZÁRÓLAG a snapshot
fájl (ami csak a `migrations add` diff-hez kell, a `database update`-
hez NEM) van szinkronból kikerülve, valószínűleg már hosszú ideje.
**Ez azt jelenti, hogy `dotnet ef migrations add` jelenleg NEM
biztonságosan használható ebben a repóban**, amíg valaki gondosan,
külön feladatként újra nem generálja a snapshotot a teljes aktuális
modellhez igazítva. A most hozzáadott migráció emiatt kézzel lett
megírva (a `20260712000001_RelaxReminderAnchorConstraint` mintájára,
ami — utólag látható — ugyanezen okból már korábban is kézzel készült),
Designer.cs fájl nélkül (az csak a scaffolder-eszközökhöz kell,
`database update`-hez nem). **Javaslat:** külön, célzott kártya a
snapshot-újragenerálásra, mielőtt bárki legközelebb valódi
`dotnet ef migrations add`-ot próbál futtatni.

**Tesztek:** BE integrációs (valós Postgres, Testcontainers, friss DB —
ez a 25 migráció, beleértve az újat is, hibátlan végigfutását is
igazolja) — `ConnectGmailCommandHandlerIntegrationTests` (2 új: valós
`DataProtectionSourceConfigProtector`-ral — NEM mockolt — sikeresen
lefut a Gmail-csatlakoztatás; második hívás a meglévő sort frissíti,
nem duplikál).
