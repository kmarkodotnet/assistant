# Dokumentum–ticket koherencia audit: feldolgozás és felhasználói folyamatok

Dátum: 2026-11-09. Kizárólag dokumentációs audit; implementációt és futási eredményeket nem ellenőriztem. A jelentés állításai a dokumentumok szövegére vonatkoznak akkor is, ha azok megvalósult kódra hivatkoznak.

## Lefedettség és módszer

A következő öt dokumentumot teljes egészében, UTF-8 olvasással, szakaszosan áttekintettem. A megadott 13 epic-fájl teljes tartalmát, az MVP-backlog D–H/K/L történeteit és E8-at is összevetettem. `.review.md` fájlokat nem használtam bizonyítékként.

| Dokumentum | Összevetett ticketek | Eredmény |
|---|---|---|
| `docs/ai-pipeline.md` §1–11 | T-DBE-01–29; T-FBE-05/07/08/10; T-HBE-02/07; T-KBE-04; D1–D11, E8 | Az alapfolyamat, approval, idempotencia, privacy és facet-orchestráció lefedett. A promptok és a summarizer-határ explicit ellentmondást tartalmaznak; újabb döntések után több régi AC frissítendő. |
| `docs/search-strategy.md` §1–11 | T-EBE-01–20; T-EFE-01–13; T-HBE-06/10; E1–E8 | A retrieval, RRF, slotok, cache, forráshivatkozások és UI le vannak bontva. A régi retrieval-entitáslista és az explicit RBAC-predikátum nem követi a bővített dokumentumot. |
| `docs/reminder-engine.md` §1–13 | T-GBE-01–17; T-GFE-01–15; T-FBE-07/08; T-LBE-06; G1–G6, L2 | CRUD, recurrence, catch-up, eszkaláció, feed és időszimuláció lefedett. Az ADR-0009 alapján a default-reminder-generálás rendezett. A quiet-hours két dokumentumbeli leírása közül a ticket csak az egyiknek felel meg. |
| `docs/frontend-structure.md` §1–16 | E/F/G/H/K/L frontend-fájlok teljesen; kapcsolódó backend-kontraktok | A vizsgált feature-oldalak, állapotkezelés, komponensek és tesztfeladatok lefedettek. Egy konkrét hub-URL eltér. A shell/auth/admin feature-ek teljes ticket-auditja nem ennek a részjelentésnek a tárgya. |
| `docs/api-design.md` §1–25 | D/E/F/G/H/K/L backend és frontend fájlok; kapcsolódó MVP-story-k | A vizsgált erőforrások fő műveletei lefedettek. Konkrét eltérés a PATCH konkurenciakontrakt, a notes keresési útvonala és a dashboard számlálókészlete. Az újabb Command/Agent/stream/digest bővítéseket nem minősítettem régi E/G ticketből hiányzó MVP-funkciónak. |

Teljesen olvasott ticketfájlok: `epic-D-ai-pipeline-backend.md`; `epic-E-search-backend.md`, `epic-E-search-frontend.md`; `epic-F-tasks-deadlines-backend.md`, `epic-F-tasks-deadlines-frontend.md`; `epic-G-reminders-backend.md`, `epic-G-reminders-frontend.md`; `epic-H-notes-backend.md`, `epic-H-notes-frontend.md`; `epic-K-integrations-backend.md`, `epic-K-integrations-frontend.md`; `epic-L-dashboard-backend.md`, `epic-L-dashboard-frontend.md` (mind `docs/devtasks/` alatt).

Teljesen olvasott releváns döntések: ADR-0001, ADR-0002, ADR-0004, ADR-0006 (v2-vel), ADR-0007, ADR-0008, ADR-0009, ADR-0011 (D5-tel), ADR-0012, ADR-0014, ADR-0020. A későbbi fejlesztések elkülönítéséhez célzottan olvastam a `docs/backlog.md` F5/F8 eredményeit és a kártyák tartalomjegyzékét. Az újabb elfogadott döntés elsőbbséget kap; egy beépített dokumentumhivatkozás önmagában érvényes részletátadás, nem hiány.

Súlyosság: **P1** = jogosultsági szerződést sértő eltérés; **P2** = integrációt/elfogadást érintő konkrét eltérés; **P3** = dokumentációs navigációs hiba. A bizonyítékok fájl:sor alakúak; a megadott sor a releváns bekezdés kezdete vagy konkrét AC sora.

## Konkrét eltérések

### FLOW-01 — P2 — PATCH: If-Match helyett body rowVersion

- **Ticket:** T-FBE-04, T-HBE-04.
- **Dokumentum:** `docs/api-design.md:86` kifejezetten kizárja az If-Match/ETag formát; `docs/api-design.md:176` a PATCH-body `rowVersion` mezőjét teszi kötelezővé.
- **Ticketoldal:** `docs/devtasks/epic-F-tasks-deadlines-backend.md:73` és `docs/devtasks/epic-H-notes-backend.md:61` kifejezetten If-Match-et kér.
- **Hatás:** a ticket szerint készült kliens/backend más helyen várja a konkurenciatokent, mint az API-kontrakt. A ticket általános API-hivatkozása ezt nem oldja fel, mert az AC explicit ellenkező utasítás.
- **Javítás:** mindkét AC body-rowVersion formára igazítandó; 409-ellenőrzés ugyanazon kontrakt szerint.

### FLOW-02 — P2 — A Note-kereső ticket megszüntetett erőforrás-útvonalat ír

- **Ticket:** T-HBE-06; érintett kliens: T-HFE-01.
- **Dokumentum:** `docs/api-design.md:433` kizárja a jegyzet-specifikus keresővégpontot; helyette `/api/v1/search`, `entityTypes: ["notes"]`.
- **Ticketoldal:** `docs/devtasks/epic-H-notes-backend.md:71` címe `POST /api/v1/notes/search`. Ugyanott a fájlfelsorolás már a SearchModule bővítését kéri (`:73`), tehát a ticket önmagában is félreérthető.
- **Hatás:** endpoint és generált kliens eltérhet; a `docs/devtasks/epic-H-notes-frontend.md:27` „CRUD + search” AC-ja nem választ útvonalat.
- **Javítás:** T-HBE-06 címe és AC-ja a globális kereső Notes-szűrését nevezze meg.

### FLOW-03 — P2 — Hibás notification hub URL a frontend-ticketben

- **Ticket:** T-GFE-13.
- **Dokumentum:** `docs/frontend-structure.md:335`, illetve `docs/api-design.md:1037`: `/hubs/notifications`.
- **Ticketoldal:** `docs/devtasks/epic-G-reminders-frontend.md:125`: `/realtime/notifications`.
- **Hatás:** a kontrakt szerinti szerverhez a ticket szerinti kliens nem ugyanarra az útvonalra csatlakozik. Az ADR-0008 a worker-push korlátját rendezi, ezt az URL-eltérést nem írja felül.
- **Javítás:** egységes `/hubs/notifications`.

### FLOW-04 — P2 — Ötféle dashboard-számlálóhoz csak három mező szerződött

- **Ticket:** T-LFE-05, T-LBE-01.
- **Dokumentum:** `docs/api-design.md:988`: `pendingSuggestions { tasks, deadlines, facets }`.
- **Ticketoldal:** `docs/devtasks/epic-L-dashboard-backend.md:28` ezt a három mezőt követi; `docs/devtasks/epic-L-dashboard-frontend.md:59` öt kategóriához kér számlálót, tags/topics mezőkkel is.
- **Hatás:** az egyetlen dashboard-hívásból (`docs/devtasks/epic-L-dashboard-frontend.md:27`) a frontend kért két további számlálója nem áll rendelkezésre. A külön Suggestions API öt kategóriája nem helyettesíti automatikusan ezt az egyhívásos szerződést.
- **Javítás:** dashboard DTO bővítése tags/topics számlálókkal, vagy a FE-AC három kategóriára szűkítése; egyetlen irányt kell rögzíteni.

### FLOW-05 — P2 — A kinyerő-ticketek eltérő JSON-sémára mutató promptot követnek

- **Ticket:** T-DBE-16, T-DBE-17.
- **Dokumentum aktuális feldolgozási sémája:** `docs/ai-pipeline.md:248` határidő: title/dueDate/description, category/confidence/evidenceQuote nélkül; `docs/ai-pipeline.md:279` feladat: `{ "tasks": [...] }` wrapper, priority/confidence nélkül.
- **Ticketoldal:** `docs/devtasks/epic-D-ai-pipeline-backend.md:236` §4.3-ra, `:251` §4.4-re utalja a prompt implementációját.
- **Az átadott részlet:** `docs/ai-pipeline.md:457` a határidőpromptban category/confidence/evidenceQuote van description helyett; `:486` a feladatprompt lapos tömböt kér priority/confidence mezőkkel.
- **Hatás:** itt nem hiányzó ticketszövegről van szó: az érvényes hivatkozás által átadott részlet mond ellent ugyanazon dokumentum deklarált kimeneti sémájának. A prompt és parser külön agentnél eltérő alakot követhet.
- **Javítás:** §4.3/§4.4 minták igazítása §3.6/§3.7-hez, majd a ticket-hivatkozások ellenőrzése.

### FLOW-06 — P2 — Összefoglaló map-reduce határ: 12 000 kontra 16 000 karakter

- **Ticket:** T-DBE-12.
- **Dokumentum:** `docs/ai-pipeline.md:226` 12 000 karakter felett map-reduce, 4000 karakteres chunkok; megerősítés `docs/ai-pipeline.md:770` §10 korlátleírásban.
- **Ticketoldal:** `docs/devtasks/epic-D-ai-pipeline-backend.md:191`: csak 16k karakter felett map-reduce.
- **Hatás:** a 12–16k tartományra más végrehajtás és elfogadási feltétel következik.
- **Javítás:** az AC küszöbe a normatív dokumentum szerinti 12 000 legyen.

### FLOW-07 — P1 — Explicit keresési/Task RBAC-AC túl tág a Child szabályhoz

- **Ticket:** T-EBE-06, T-FBE-04.
- **Dokumentum:** `docs/search-strategy.md:449` a Child számára csak a hozzá kötött nem privát Document/Task/Deadline rekordokat engedi; döntési forrás `docs/decisions/ADR-0007-child-szerepkor-rbac.md:24`.
- **Ticketoldal:** `docs/devtasks/epic-E-search-backend.md:93` minden nem privát rekordot engedő explicit WHERE-predikátumot ír; `docs/devtasks/epic-F-tasks-deadlines-backend.md:72` ugyanígy „saját + nem-private” szabályt ad szerepkör-különbség nélkül.
- **Hatás:** a szó szerint követett AC a gyermeknek más családtag nem privát dokumentumát/feladatát is engedné. A ticketszintű security-hivatkozás mellett ez explicit ellentmondás marad.
- **Feloldás már létezik:** az ADR-0007 a mérvadó; új jogosultsági döntés nem kell. A ticket AC-ba szerepkörönkénti szűrés és Child-negatív eset kerüljön. Ez **nem állítás a futó implementáció jogosultsági hibájáról**. A Note különleges újabb szabályát nem terjesztettem ki a többi entitásra.

### FLOW-08 — P2 — Retrieval-entitások explicit listája a régi ticketben szűkebb

- **Ticket:** T-EBE-06, T-EBE-07.
- **Dokumentum:** `docs/search-strategy.md:69` FTS-forrásként Document, Note, Task, Suggestion, Deadline, Reminder; `:153` vektorkeresésként DocumentChunk, NoteChunk, TaskChunk, DeadlineChunk.
- **Ticketoldal:** `docs/devtasks/epic-E-search-backend.md:92` Document + Note UNION ALL; `:102` DocumentChunk + NoteChunk együtt.
- **Hatás:** a régi AC-lista nem a jelenlegi keresési forráskészletet rögzíti. A dokumentum teljes átolvasásának előírása nem teszi egyértelművé, hogy az explicit kétentitásos AC minimum vagy teljes lista.
- **Javítás:** a ticketeken jelölni az eredeti MVP-baseline határát, és rámutatni a későbbi Task/Deadline keresési kiterjesztésre, vagy frissíteni a teljes forráslistát. **Nem új implementációhiány:** a dokumentum maga későbbi kiterjesztést ír le.

### FLOW-09 — P2 — Csendes órák: feed-beírás vagy teljes halasztás

- **Ticket:** T-GBE-06.
- **Dokumentum:** `docs/reminder-engine.md:235` szerint az InApp feedbe bekerül az esemény, csak az email/kifelé küldés halasztott. Ugyanakkor `:268` szerint csendes órában nem történik tüzelés.
- **Ticketoldal:** `docs/devtasks/epic-G-reminders-backend.md:88` az utóbbit követi: QuietHoursEnd-re halaszt, „nem tüzel most”.
- **Hatás:** a dokumentum §5.4 alapján írt UI/elfogadási eset éjjeli InApp-bejegyzést várna, míg a ticket nem. A ticket a dokumentum egyik ágával koherens, a másikkal nem.
- **Javítás:** §5.4/§6.1 egységesítése és annak egyértelmű rögzítése, a feed-insert is halasztott-e. Az ADR-0009 egycsatornás modellje (`:32`) mellett ne szerepeljen egy sor kétcsatornás viselkedéseként.

### FLOW-10 — P3 — Nem létező default-reminder policy szakaszra mutató hivatkozások

- **Ticket:** T-FBE-07; F backend/frontend kontextuslista.
- **Dokumentum:** `docs/reminder-engine.md:72` a releváns §2.4; a részletes kategóriatáblázat `docs/ai-pipeline.md:358` §3.10.
- **Ticketoldal:** `docs/devtasks/epic-F-tasks-deadlines-backend.md:8`, `:102`, valamint `docs/devtasks/epic-F-tasks-deadlines-frontend.md:8` a `reminder-engine.md §3.10` szakaszt nevezi meg, amely ebben a dokumentumban nincs.
- **Hatás:** rossz navigációs szerződés; a policy tartalmát T-FBE-08 és ADR-0009 már helyesen átadja, ezért ezt nem funkcionális hiánynak minősítem.
- **Javítás:** reminder-engine §2.4 / ai-pipeline §3.10 / ADR-0009 megfelelő linkjének használata.

## Újabb döntéssel már feloldott eltérések — baseline-jelölés szükséges

Ezek nem új tervezési blokkolók és nem hiányzó megvalósítások. Az eredeti ticketek jelenlegi AC-ként történő használata azonban visszavezetné a régi viselkedést, ezért célszerű „superseded” hivatkozást adni.

| Súlyosság | Érintett ticket/story és régi előírás | Aktuális dokumentum/döntés | Értékelés |
|---|---|---|---|
| P2, feloldott | T-GBE-01/04: `docs/devtasks/epic-G-reminders-backend.md:36`, `:66`; T-GFE-09: `docs/devtasks/epic-G-reminders-frontend.md:95`; G1: `docs/mvp-backlog.md:681`; `docs/api-design.md:526` pontosan egy horgony | `docs/decisions/ADR-0011-tool-calling-vegrehajtasi-modell.md:125` D5: legfeljebb egy, standalone is megengedett; `docs/mvp-backlog.md:601` E8 már ezt követi | D5 felülírja a szigorú XOR-t. Nem kell új döntés; a régi API/pipeline/ticket szövegeket átvezetni vagy történeti scope-pal ellátni. |
| P2, feloldott | T-DBE-10: `docs/devtasks/epic-D-ai-pipeline-backend.md:163`; D4: `docs/mvp-backlog.md:341` hu/en detektálás és 95% magyar pontosság | `docs/ai-pipeline.md:180` a tényleges detektálás kikapcsolását írja; felhasználói döntés: `docs/backlog.md:563` | Tudatos egynyelvű rövidzárlat. Az eredeti D4 AC-t nem szabad teljesített többnyelvű detektálásként értelmezni; további kezdeményezésként dokumentált. |
| P2, feloldott | T-DBE-04: `docs/devtasks/epic-D-ai-pipeline-backend.md:82` tárolt modellazonosító `nomic-embed-text:v1.5` | `docs/search-strategy.md:221`: logikai azonosító `nomic-embed-text:v1.5#p1`; F5 lezárás `docs/backlog.md:363` | Prefix-séma miatt elfogadott verziózás. Ticketbe F5-hivatkozás kell, hogy ne keverjenek prefixelt/prefix nélküli vektorokat. |
| P2, feloldott | D1: `docs/mvp-backlog.md:292` gpt-oss:20b pull | `docs/ai-pipeline.md:682`; `docs/decisions/ADR-0006-ai-modell-llama32.md:94`: gyenge gépen llama3.2:3b, erős gépen qwen3-coder:30b | A régi modell nem aktuális default. ADR-0006 v2 elsőbbsége egyértelmű. |

## Tudatosan nem hibának minősített tételek

- **Realtime:** T-DBE-26 (`docs/devtasks/epic-D-ai-pipeline-backend.md:359`) és T-GBE-13 (`docs/devtasks/epic-G-reminders-backend.md:176`) explicit követi ADR-0008-at. A frontend általános push-leírásai és D11/G6 régi backlog-AC-i önmagukban nem bizonyítanak hiányzó backend-funkciót; a worker-eseményekre polling a döntés (`docs/decisions/ADR-0008-workers-realtime-jelzes.md:25`). A QA-forgatókönyvek auditja külön részjelentésbe kerül.
- **Default reminder:** T-DBE-16 nem készít reminder-sort a javaslatnál (`:240`); T-FBE-07/08 approvalkor generál, egycsatornás policy-val (`:100`, `:110`). ADR-0009 felülírja az ai-pipeline §3.6 elavult „Reminder javaslat is születik” mondatát; új reminder-generálási feladat nem hiányzik.
- **Golden stub kontra valódi eval:** T-DBE-28 determinisztikus stub-feladata és ai-pipeline §9 valódi eval-harness-e külön szint. ADR-0014 (`:28`, `:42`) nem teszi a stub-tesztet modellminőségméréssé és nem vezet be bukó metrikakaput.
- **Command/Agent/streaming és korai fontos-email:** E1–E7 régi öt módjához képest későbbi scope E8, ADR-0011, ADR-0012 és az API-ban név szerint hivatkozott 07-es terv. Nem pusztán azért hiányosak a régi epic-ticketek, mert e bővítéseket nem ismétlik meg.
- **Jövőbeli/system settings perzisztencia:** `docs/api-design.md:1011` explicit `applied:false`/restart szerződést ad. T-KBE-09 általános API-hivatkozása és T-KFE-04 Mentés gombja önmagában nem állítja, hogy adatbázisba mentésnek kell történnie, ezért ebből nem állapítottam meg bizonyított ellentmondást.
- **Dashboard top 10 kontra top 5:** T-LBE-01 tíz közelgő elemet ad, T-LFE-04 ötöt mutat. A kliens megjeleníthet részhalmazt; ez nem kontrakthiba.

## Következtetés

Az ellenőrzött folyamatok nagy része le van bontva és hivatkozásokkal összekötött. A fő kockázat az, hogy a régi ticketek explicit AC-i néhol eltérnek a frissített API- és feldolgozási szerződéstől. Elsőként FLOW-07 jogosultsági AC-ját, majd FLOW-01–05 integrációs ellentmondásait célszerű egyértelművé tenni. A feloldott baseline-eltérésekhez új termékdöntés helyett a meglévő ADR/kártya elsőbbségének jelölése elegendő.

## Függelék — Fable review 03/04 → implementációs kártyák

A `docs/fable_review/03-doksik-vs-tesztek.md` és `04-cr-otletek.md`, valamint a `docs/fable_review_sonnet_implement/` azonos nevű két fájlja teljes egészében olvasva. A review korabeli kódállításait nem ellenőriztem újra; csak azt, hogy a kártyák megfelelően adják-e tovább a dokumentált teendőket és betartják-e a hivatkozott kontraktokat.

| Forrás | Kártyalefedés | Értékelés |
|---|---|---|
| 03 §2.1–2.3 törött kapuk | G1 privacy; G2 → 01/T1; G3 npm/vitest | Lefedett. G2 delegálása érvényes kereszthivatkozás; nem hiányzó feladat. |
| 03 §3.1 endpoint tesztek | TD1 tool-calls/reminders most, többi név szerint backlog | Tudatos fázisbontás (`implement/03:107`), a coding-standards teljes célja nem törlődik. Egy konkrét reminder-akciónév eltér: FABLE-03-01. |
| 03 §3.2 izoláció | TD2 tényleges izoláció dokumentálása | A forrás maga engedi a dokumentációigazítást (`review/03:94`); nincs eltérés. |
| 03 §3.3 coverage | TD3 warning-first mérés | Explicit, dokumentálandó döntés a bukó küszöb halasztásáról (`implement/03:165`), nem néma kihagyás. |
| 03 §3.4 security/UC | TD4 security; TD5 UC-státuszok és feature-függő backlog | A forrás UC-03 explicit spec-kérését (`review/03:115`) TD5 név szerint backlogra teszi (`implement/03:242`); halasztás, nem teljesítés. |
| 03 §3.5 CI/QA szinkron | TD5 + 01/T3 ADR-0018 hivatkozás | Lefedett, a full-stack CI-integráció tudatosan külön backlog. |
| 03 §3.6 nem automatizált esetek | TD6 priorizált QA-ID-lista | A felsorolt területek átvezetve; a SignalR-eset ADR-0008 szerinti polling-értelmezését a közös audit QA-részének kell egységesítenie. |
| 04 cr260712-01 biztonság | 01/T4, T6, T8; 02/B-S5 | Érvényes gyűjtőkártya, nincs duplikált implementáció. |
| 04 cr260712-02 tool-katalógus | Négy konkrét tool, confirm/RBAC; batch → 07/C2 | A forrás alternatív snooze/acknowledge lehetőségéből a snooze választott; batch opcionális volt és külön kártyára került. Koherens szűkítés. |
| 04 cr260712-03 több Gmail | Fiókonkénti source/owner/sync, idempotens reconnect, migráció | A forrásban nyitott címzés kérdését ownerre dönti (`implement/04:169`); önálló tervezési fázist és DRAFT-migrációt ír elő. |
| 04 cr260712-04 naptár/iCal | Aggregált naptár, tokenes és visszavonható feed, preferencia-UI | A funkciók lefedettek; a hozzáadott Child-szabály sérti a hivatkozott RBAC-ot: FABLE-04-01. |
| 04 cr260712-05 push | ntfy-választás, csatorna, eszkaláció és UI | A forrás ntfy/VAPID alternatívájából dokumentált döntés választ; a VAPID kihagyása nem lefedetlenség. |
| 04 cr260712-06 telemetria | SQL-aggregátum, admin fül, token/latency/hiba/model/trend | Lefedett; tárolási előfeltétel ellenőrzése és hiányakor megállás explicit. |
| 04 cr260712-07 backup | DB + dokumentum-volume, age, retenció, restore-próba, status API/UI | Lefedett és pontosított ütemezés; a forrás nem rögzített eltérő retenciót. |
| 04 cr260712-08 gyerek-nézet | Pont/streak, Child-dashboard, complete/approve út | A terméki cél átadva, de a régi állapotgép és read-only ADR mellett nem végrehajtható változatlan flow-ként: FABLE-04-02. |

A táblázat rövidítései: `review/03` = `docs/fable_review/03-doksik-vs-tesztek.md`, `implement/03` = `docs/fable_review_sonnet_implement/03-doksik-vs-tesztek.md`; `04` analóg.

### FABLE-03-01 — P2 — TD1 nem létező Reminder-resolve műveletet teszteltet

- **Ticket:** TD1.
- **Forrás célja:** `docs/fable_review/03-doksik-vs-tesztek.md:84` az állapotváltós reminder-végpontok integrációs tesztelése; az aktuális akciókontrakt `docs/api-design.md:535` acknowledge/snooze/skip/delegate.
- **Kártya:** `docs/fable_review_sonnet_implement/03-doksik-vs-tesztek.md:130` reminder létrehozás → listázás → **resolve**, és `:131` idegen privát reminder **resolve** tiltása.
- **Eltérés:** a `resolve` a Deadline akciója (`docs/api-design.md:513`), nem a Reminderé. A kártya meglévő endpointokra célzott tesztet kér, nem új műveletet, így az átadás rossz műveletnevet rögzít.
- **Javítás:** `acknowledge` és annak konkrét állapotátmenete, vagy az aktuális Reminder-akciók név szerinti tesztlistája.

### FABLE-04-01 — P1 — A naptár-mini-spec hozzáadott Child-szabálya túl tág

- **Ticket:** cr260712-04.
- **Forrás:** `docs/fable_review/04-cr-otletek.md:59` egységes naptárt és feedet javasol, nem jogosultságbővítést; érvényes láthatósági szabály `docs/decisions/ADR-0007-child-szerepkor-rbac.md:24` (saját családtaghoz kötött ÉS nem privát).
- **Kártya:** `docs/fable_review_sonnet_implement/04-cr-otletek.md:202` „saját + családi nyilvános” tételeket enged, a listaoldalakra hivatkozva.
- **Hatás:** a kártya hozzáadott konkretizálása más családtag nyilvános tételét is megengedné Childnak, miközben ugyanott `:197` RBAC-szűrt aggregátumot ígér. Ez nem a forrás által kért naptárfunkció szükségszerű következménye.
- **Javítás:** ADR-0007 szerinti konjunkció és ugyanez a tokenes feednél; új policy csak külön jóváhagyott döntéssel.

### FABLE-04-02 — P1 — A gyerek-flow változatlan complete/approve újrahasználata nem fér össze az ADR-rel

- **Ticket:** cr260712-08.
- **Forrás:** `docs/fable_review/04-cr-otletek.md:112` Child általi pipálást és szülői jóváhagyást javasol; `:115` az ADR-0007-re és meglévő állapotgépre hivatkozik.
- **Kártya:** `docs/fable_review_sonnet_implement/04-cr-otletek.md:268` pipálás a meglévő complete-flow-n, `:270` Child → complete → szülő approve → pontnövekedés, de `:273` tiltja az RBAC-lazítást.
- **Ütköző szerződés:** `docs/decisions/ADR-0007-child-szerepkor-rbac.md:22` Child semmit nem módosíthat; `docs/api-design.md:492` approve a Suggested → Open átmenet, `:495` complete → Done. A meglévő approve nem a gyermek Done állapotának szülői jóváhagyása.
- **Értékelés:** a forrásjavaslatban már meglévő nyitott terméki/policy-ellentmondást a mini-spec „zárt döntésként” továbbviszi, miközben változatlan RBAC-ot követel. A pont-tábla DRAFT-kapuja (`implement/04:251`) ezt nem oldja fel.
- **Javítás:** ARCH-ban külön gyermek-teljesítési javaslat és szülői elfogadás állapotmodellje, illetve a szükséges jogosultsági döntés; addig a kártya nem teljesíthető a megadott korlátok mindegyikével.
