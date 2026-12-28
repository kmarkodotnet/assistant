# Family OS: dokumentumok és ticketek koherenciája

**Audit dátuma:** 2026-11-09. **Verdikt: részben koherens; a ticketcsomag jelen formájában nem ad mindenhol egyértelmű végrehajtási utasítást.**

A funkciók többségének van epicje, story-ja és részletes feladata. A problémák fő oka, hogy a később módosított dokumentumok és ADR-ek változásai csak részben kerültek át a régi ticketekbe. Emellett vannak ténylegesen egymásnak ellentmondó API-, adatmodell- és jogosultsági előírások, illetve hibás függőségek az újabb tervek között.

## Hatókör és értelmezés

- A helyi repó aktuális munkapéldányát vizsgáltuk, a már meglévő, nem commitolt dokumentummódosításokkal együtt.
- Ticketnek számítottak az A–M MVP-story-k, a 24 `docs/devtasks/epic-*.md` fájl 323 külön azonosított feladata, a `docs/backlog.md` tételei, a nyolc CR és a `fable_review_sonnet_implement/` végrehajtási kártyái.
- A dokumentumokat és az adott munkacsomagokat szakaszosan, teljes szöveggel olvastuk; a részjelentések tételesen felsorolják a beolvasott kört. A kapcsolatok és sorhivatkozások ellenőrzésére célzott keresés is történt.
- Nem külső issue-rendszer állapotát auditáltuk. Nem történt kódreview, tesztfuttatás, ticket-lezárás vagy termékmódosítás. A dokumentumok „kész”, „megvalósítva”, „piros teszt” állításait nem tekintjük most újra igazolt futási eredménynek.
- A későbbi, kifejezett ADR/döntés feloldhat egy régi tervet. Ilyenkor a finding az elavult ticket vagy hiányzó felülírási hivatkozás, nem automatikusan hiányzó funkció.
- A korábbi `*.review.md` és `codex-review.md` történeti értékelések; az archív implementációhiány-lista, sablonok és adatbázis-takarítási jegyzet nem aktuális termékspecifikáció. A `full_tests/scenarios/` külön tesztréteg teljes tesztlefedettségi auditja nem része ennek a dokumentum–ticket vizsgálatnak.

## Elsőként rendezendő eltérések

| Prioritás | Eltérés | Érintett ticket | Részletes bizonyíték és javítási irány |
|---|---|---|---|
| Magas | Az érzékeny command naplózása teljesen kihagyható a ticket szerint, miközben a biztonsági terv az esemény megtartását és a tartalom elhagyását kéri. | T-JBE-03 | [CORE-09](coherence-core-2026-11-09.md#core-09--magas-érzékeny-command-teljes-audit-kihagyására-ad-engedélyt-a-ticket) |
| Magas | A C4 story az eredeti OCR-szöveget audit logba is engedné menteni; a biztonsági előírás ezt tiltja. A részletes T-CBE-13 már a helyes OriginalContent-mezőt követi. | C4, T-CBE-13 | [Core jelentés, CORE-10](coherence-core-2026-11-09.md) |
| Magas | A keresési/Task ticket explicit „saját vagy nem privát” szabálya nem tartalmazza a Child számára előírt kapcsolati korlátozást. | T-EBE-06, T-FBE-04 | [Flow jelentés, FLOW-07](coherence-flows-2026-11-09.md) |
| Közepes | PATCH: a ticket If-Match fejlécet kér, az API body-ban küldött rowVersion mezőt; a Notes kereső-útvonala és a notification hub URL-je is eltér. | T-FBE-04, T-HBE-04/06, T-GFE-13 | [FLOW-01–03](coherence-flows-2026-11-09.md) |
| Közepes | A preferenciák tárolási helye és alapértékei eltérnek a sémától; a Topic módosítás Adult/Admin szabálya sem egységes. | T-ABE-18, T-BBE-07, T-IBE-04 | [CORE-02/08](coherence-core-2026-11-09.md) |
| Közepes | A feldolgozási JSON-sémák és a ticketből hivatkozott promptminták különböznek; a dashboard FE öt számlálót kér a hárommezős DTO-ból. | T-DBE-16/17, T-LFE-05 | [FLOW-04/05](coherence-flows-2026-11-09.md) |
| Közepes | A worker-progress QA-ticket SignalR-t vár, holott ADR-0008 pollingot ír elő. A nyolc smoke-hiba összefoglalása két külön gyökérokot mos össze. | QA-D11-01, QA-S1-01/04, BUG-3/4 | [QA-01/02](coherence-planning-2026-11-09.md) |

A magas prioritás itt **veszélyes vagy félrevezető végrehajtási előírást** jelent. A jelentés nem állítja, hogy a futó rendszerben ezekből bizonyított adatvédelmi incidens történt.

## Dokumentumonkénti olvasási eredmény

| Dokumentum | Hozzá tartozó ticketek | Koherencia |
|---|---|---|
| [product-vision.md](../product-vision.md) | A–M, UC-01…08 | A termékkör lefedett; Child olvasási navigációja elavult ticketben szűkebb. CORE-05. |
| [architecture.md](../architecture.md) | A, C, D, G, M | Alapbontás megvan; Domain-függőség és worker-progress explicit eltérés. CORE-01/06. |
| [domain-model.md](../domain-model.md) | A/B/C/F/G/H/I/J | Többségében leképezett; preferenciák, multi-facet UI és standalone reminder régi előírásai egyeztetendők. CORE-02/07, Flow feloldott baseline-eltérések. |
| [database-schema.md](../database-schema.md) | A2 és feature-migrációs taskok | A teljes sémahivatkozás érvényes lefedettség; a preferencia/invite régi alternatívák elavultak. CORE-02/03. |
| [security-privacy.md](../security-privacy.md) | A/B/C/E/F/I/J/K/M | Nem teljesen koherens: audit, Child RBAC és Topic-jogosultság. CORE-08–10, FLOW-07. |
| [coding-standards.md](../coding-standards.md) | Minden epic baseline, különösen T-ABE-21 | A kötelező Respawn-AC eltér a dokumentált shared-fixture stratégiától. CORE-04. |
| [ai-pipeline.md](../ai-pipeline.md) | D1–D11, F/H/K, E8 | Alapfolyamat lefedett; JSON-minták, summarizer küszöb és későbbi változások átvezetése hiányos. FLOW-05/06 és baseline-tábla. |
| [search-strategy.md](../search-strategy.md) | E1–E8, H | Alapkereső le van bontva; RBAC és kibővített entitáslista nincs összhangban minden régi AC-val. FLOW-07/08. |
| [reminder-engine.md](../reminder-engine.md) | F/G, L2 | Generálás és catch-up lefedett; quiet-hours leírása kétféle, hibás szakaszhivatkozások maradtak. FLOW-09/10. |
| [frontend-structure.md](../frontend-structure.md) | A/B/C/E/F/G/H/I/J/K/L FE | Fő UI-feladatok megvannak; hub-útvonal, Child menü és több facet megjelenítése eltér. FLOW-03, CORE-05/07. |
| [api-design.md](../api-design.md) | BE/FE epicfájlok, újabb CR-k | Több konkrét wire-kontrakt eltérés: PATCH token, Notes search, dashboard DTO. FLOW-01–04. |
| [mvp-backlog.md](../mvp-backlog.md) | 323 T-* task, E8/CR260710-07 | Jó szerkezeti bontás, de több story régi döntési alternatívát őriz. CORE-10/11, PLAN-02. |
| [implementation-plan.md](../implementation-plan.md) | 12 fázis, A–M | Fázisleképezés alapvetően megvan; D4 alcsomag és H FE jelölés javítandó. PLAN-03/04. |
| [implementation-context-matrix.md](../implementation-context-matrix.md) | Minden epic olvasási csomagja | A későbbi ADR-ek hiánya miatt elavult kontextuscsomagot ad. PLAN-01. |
| [devtasks/README.md](../devtasks/README.md) | 24 epicfájl | Az index célfájljai és a teljes task-ID hivatkozások léteznek; ez önmagában nem tartalmi koherencia. |
| [ai_features.md](../ai_features.md) | CR260710-01…08 | Mind a nyolc bővítéshez van CR; a dátumozott státuszfelmérés történeti pillanatkép. Részletek a változtatási auditban. |
| [qa/ui-test-scenarios.md](../qa/ui-test-scenarios.md) | QA-* / backlog tesztadósság / BUG-* | Több belső és ticketközi ellentmondás. QA-01–04. |
| [DELIVERY.md](../DELIVERY.md) és [deploy-raspberry-pi.md](../deploy-raspberry-pi.md) | K3, M1–M4, T-MOP-* | Telepítési kiegészítő összevetés a core részjelentésben. |
| [backlog.md](../backlog.md), [change-requests/](../change-requests/), [contracts/](../contracts/) | DIGEST / IMPMAIL / AIFB és CR260710-01…08 | CR–kontrakt–ticket szinten vizsgált; részletes eredmény a változtatási jelentésben. |
| [fable_review/](../fable_review/) → [fable_review_sonnet_implement/](../fable_review_sonnet_implement/) | 01–09 elemzések és végrehajtási kártyák | 01/02 párok a core, 03/04 párok a flow, 05–09 párok a változtatási jelentésben. Az elavult 09-es csonk nem önálló implementációs igény. |

## Részletes jegyzőkönyvek

1. [Alapok, adatmodell, biztonság, telepítés és 01/02 kártyapárok](coherence-core-2026-11-09.md).
2. [AI, kereső, emlékeztető, frontend/API és 03/04 kártyapárok](coherence-flows-2026-11-09.md).
3. [CR-ek, kontraktok, AI/Android/telepítő roadmap és 05–09 kártyapárok](coherence-changes-2026-11-09.md).
4. [Fázisterv, kontextusmátrix, QA és strukturális ellenőrzések](coherence-planning-2026-11-09.md).

Minden konkrét findinghoz ticketazonosító, dokumentum- és ticketoldali `fájl:sor` bizonyíték, hatás és javítási irány tartozik. Az átfedő findingok nem független hibák: például a worker-push/polling eltérés több epic és a QA anyagában is megjelenik. Emiatt a részjelentések darabszámait nem szabad egyszerűen összeadni.

## Javasolt rendezés

1. Az explicit jogosultsági és audit-ellentmondásokat egységesíteni az irányadó döntésekkel. Ahol maga a normatív dokumentum ellentmondásos, előbb azt kell rendezni; az audit alapján nem szabad automatikusan jogosultságot módosítani.
2. A wire-kontraktokat és a JSON-sémákat egységesíteni; a BE/FE ticketek ugyanazt a kérés- és válaszformát írják elő.
3. A felülírt ticketekre pontos ADR/CR-hivatkozást és történeti státuszt tenni. A lezárt döntést nem kell újra megnyitni csak azért, mert régi AC maradt a repóban.
4. Az újabb roadmapek függőségeit és a közös telepítési feladatok tulajdonosát kijavítani, majd a kontextusmátrixot ezekkel frissíteni.
5. A QA-státuszokat és a backlog javítási utasításait egyeztetni a részletes BUG-kártyákkal; tényleges lezárás csak külön verifikáció alapján történjen.

Az audit új jelentésfájlokat hozott létre. A meglévő specifikációkat, ticketeket és kódot nem módosította.
