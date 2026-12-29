# Dokumentum–ticket koherencia: tervezés és QA

Dátum: 2026-11-09. Az aktuális munkapéldány dokumentumait hasonlítja össze; a leírt implementációs és tesztállapotokat nem ellenőrzi újra a kódban vagy futtatással.

## Dokumentumonkénti áttekintés

| Dokumentum | Kapcsolódó ticket / dokumentum | Eredmény |
|---|---|---|
| `idea.md` | 13 fő tervezési dokumentum, MVP A–M story-k | A fő termékterületek visszakereshetők. Az eredeti modellpreferenciát és későbbi Kotlin-irányt a későbbi ADR-ek/roadmap pontosítják; ezek nem elveszett MVP-követelmények. |
| `README.md` | Factory workflow, `implementation-plan.md` | Maga jelzi, hogy a factory egy része célállapot; a requirements-hiányt nem lehet egy konkrét feature hiányának tekinteni. |
| `implementation-plan.md` | `mvp-backlog.md`, `devtasks/` | A 12 fázis alapvetően leképezi az epiceket, de a modellválasztás és a Notes FE fázisjelölés nincs teljesen egyeztetve. |
| `implementation-context-matrix.md` | Az összes epic ticketfájl olvasási listája | A mátrix csak ADR-0001–0004-et tartalmaz; az újabb, közvetlenül ticket-AC-t módosító döntéseket nem vezeti át. |
| `devtasks/README.md` | 24 epic ticketfájl | Minden indexelt epicfájl megvan. A teljes formában megadott task-ID hivatkozások feloldhatók. |
| `mvp-backlog.md` | 323 részletes T-* task + újabb CR-ek | Szerkezeti lefedettség jó; a D1 modelltelepítési utasítás elavult. E8 rendelkezik saját story-val és CR/ADR-hivatkozással, így az E8-at nem minősítem hiányzó követelménynek. |
| `ai_features.md` | CR260710-01…08, újabb kontraktok és backlog | Mind a nyolc bővítéshez van CR. A dokumentum kifejezetten 2026-07-10-i felmérés; „Nincs” státuszai nem mai állapotbizonyítékok. A későbbi ütemezési döntéseket a CR/ADR/kontrakt alapján kell olvasni. |
| `qa/ui-test-scenarios.md` | QA-* forgatókönyvek, backlog tesztadósság, BUG-1/3/4 | A QA-elvárások nagy része story-hoz kötött, de több korábbi állapot és egy tévesen összevont hibadiagnózis bent maradt. |
| `bugs/BUG-1.md` | Tool-calling lejárt proposal-token, QA-E8-05 | Konkrét repro és várt viselkedés van; ezt a dokumentum nem kész javításként írja le. Friss futtatás nélkül a hiba jelenlegi fennállását nem állítom. |
| `bugs/BUG-3.md`, `BUG-4.md` | Backlog „8/54” és QA smoke-leírás | A részletes bugok két külön okra bontják a nyolc hibát; az összefoglaló backlog ezt hibásan egy okként írja le. |
| Korábbi `*.review.md`, `codex-review.md` | Korábbi auditmegállapítások | Történeti kontrollként kezelendők, nem automatikusan nyitott ticketként. Például a régi dupla ADR-0011 a jelen munkapéldányban már ADR-0020-ra különült. |

## Megállapítások

### PLAN-01 — P2: az olvasási mátrix kihagyja az AC-ket felülíró ADR-eket

- **Forrás:** `docs/implementation-context-matrix.md:21`, `:59` körüli mátrix csak ADR-0001–0004-et sorol; `:379` a mátrixon kívüli ADR-ek betöltését alapból mellőzi.
- **Ticketoldal:** `docs/devtasks/epic-D-ai-pipeline-backend.md:240` ADR-0009-et, `:359` ADR-0008-at tesz az elfogadási feltétel részévé. E8 már ADR-0011-re épül (`docs/mvp-backlog.md:580`).
- **Hatás:** a dokumentált kontextuscsomagot pontosan követő implementáló nem feltétlenül kapja meg az irányadó döntést; ez magyarázza a vegyesen frissített AC-k egy részét.
- **Javítás:** epicenként felvenni az alkalmazandó új ADR-eket és CR/kontraktokat; a „ne töltsd be” szabály csak valóban irreleváns döntésre vonatkozzon. Ez a mátrix saját karbantartási szabályából is következik (`:408`).

### PLAN-02 — P2: D1 más modellt telepíttet, mint a jelenlegi terv és döntés

- **Ticket:** `docs/mvp-backlog.md:292` D1 `gpt-oss:20b` model-pull scriptet kér.
- **Terv:** `docs/implementation-plan.md:350`, `:363` `qwen3-coder:30b`-t kér.
- **Döntés:** `docs/decisions/ADR-0006-ai-modell-llama32.md` v2 kiegészítés megtartja az erős gépen a qwen modellt; az MVP kisgépes default llama3.2:3b.
- **Hatás:** a story alapján elkészülő modellletöltés nem a választott profilt szolgálja ki.
- **Javítás:** D1 profilfüggő, ADR-0006 v2-re hivatkozó AC-t kapjon. Az eltérés dokumentált modellváltásból ered; nem kell új modellválasztási döntés.

### PLAN-03 — P3: a nyelvdetektálás két külön alcsomaghoz van rendelve

- **Terv:** `docs/implementation-plan.md:296` D4 a 6. fázis; `docs/implementation-context-matrix.md:140` D-Infra = D1–D4.
- **Ticketindex:** `docs/devtasks/epic-D-ai-pipeline-backend.md:24` D-Infra csak T-DBE-01…09, `:26` D-Tartalom már T-DBE-10-től indul.
- **Konkrét ticket:** ugyanott `:156` T-DBE-10 a nyelvdetektor, még a D-Infra fejezet alatt; a D-Tartalom fejezet csak `:168`-nál kezdődik.
- **Javítás:** a fejléc tartományait a tényleges fejezetekhez igazítani: T-DBE-10 a D-Infra része.

### PLAN-04 — P3: a fázislista a Notes frontendjét nem nevezi meg

- **Normatív fázisterv:** `docs/implementation-plan.md:552` H1/H2 kizárólag BE jelölést kap; a fájllista és a „minden UI oldal befejezése” szöveg ugyanakkor FE-t is feltételez.
- **Ticket:** `docs/devtasks/epic-H-notes-frontend.md:9` H1/H2 FE, `:10` Fázis 11.
- **Javítás:** a 11. fázis backlog-sorában H1/H2 BE+FE. Ez jelölési hiány, nem bizonyítottan gazdátlan frontend-feladat.

### QA-01 — P2: a worker-progress tesztadósság az elfogadott frissítési modelltől eltér

- **Irányadó döntés:** `docs/decisions/ADR-0008-workers-realtime-jelzes.md` döntése szerint MVP-ben nincs Workers→UI push; a következmények kifejezetten a QA-D11-01 polling-alapú átírását írják elő.
- **QA:** `docs/qa/ui-test-scenarios.md:332` QA-D11-01 továbbra is SignalR progress-eseményt vár; `:636` emiatt a full-stack rétegbe utalja.
- **Ticket:** `docs/backlog.md:255` ugyanezt SignalR-tesztként tartja nyilván.
- **Javítás:** a worker progress AC-ja polling/refresh után ellenőrizze az állapotot. Az API-oldali SignalR külön érvényes eset maradhat. A később bevezetett Q&A-streamelés nem cáfolja a dokumentum-workerre vonatkozó ADR-t.

### QA-02 — P2: a nyolc smoke-hibára megadott közös javítás két esetben téves

- **Összefoglaló:** `docs/backlog.md:221` és `docs/qa/ui-test-scenarios.md:84` mind a nyolc bukást strict-mode locator-ütközésként írja le, beleértve QA-S1-01/04-et.
- **Részletes ticketek:** `docs/bugs/BUG-3.md:21`–`:37` a két keresési tesztnél hiányzó szövegegyezést ír le: „dokumentumaidról” vs „tartalmaidról”. `docs/bugs/BUG-4.md:5` külön a másik hat teszt strict-mode hibáját sorolja.
- **Hatás:** a generikus locator-pontosítás önmagában nem oldja meg a két szövegeltérést.
- **Javítás:** a backlogot 6 locator + 2 szöveg/spec-egyeztetés alfeladatra bontani, BUG-3/BUG-4 hivatkozással. Ez a dokumentált diagnózisok összevetése, nem mostani tesztfutás eredménye.

### QA-03 — P2: az aktuális QA-elvárás még a javított szövegbetöltési hibát követi

- **AC:** `docs/qa/ui-test-scenarios.md:292` QA-C3-01 szerint a szöveg tab mindig „kinyerése folyamatban” üzenetet mutat.
- **Ugyanazon dokumentum javítási bejegyzése:** `:296`–`:301` szerint a hiba javítva, tabnyitáskor betöltődik a szöveg; a folyamatban üzenet 404 esetén marad.
- **További bent maradt státusz:** `:316` QA-C4-01 még „nem írható meg”; `:645` szerint már megírható.
- **Javítás:** külön AC a meglévő szövegre és a 404-re, a korábbi hibaleírás teljes blokkjának egyértelmű történeti jelölése. Így az aktuális tesztleírás nem a régi hibát követeli meg.

### QA-04 — P3: ugyanaz a QA-doksi késznek és meg nem építettnek jelöli az E/F UI-t

- **Kész:** `docs/qa/ui-test-scenarios.md:75`–`:77`, valamint QA-S1/QA-T1/QA-D1 felsorolás (`:343`, `:361`, `:378` körül).
- **Hiányzó:** `:638` a keresés/feladat/határidő UI-t továbbra is meg nem építettként írja le.
- **Javítás:** a §8 korlátozáslistáját a dokumentum saját §3/§6 állapotához igazítani. A futó tesztek és az automatizálatlan AC-k maradjanak külön jelölve.

## Strukturális ellenőrzések

- `docs/devtasks/`: 24 epic ticketfájl, 323 különböző `### T-…` fejléc.
- Nem találtam duplikált task-ID-t vagy nem létező taskra mutató, teljes `T-<betűk>-<szám>` alakú hivatkozást ezekben a fájlokban. A rövidített számtartományok és a függőségi ciklusok nem részei ennek a mechanikus ellenőrzésnek.
- A `docs/` nem-review Markdown-fájljaiban a szokásos `[szöveg](relatív-fájl.md)` alakú helyi dokumentumlinkek célfájljai léteznek. Ez nem ellenőrizte az anchorokat, a sima kódformátumú útvonalakat vagy a tartalmi helyességet.
- Nem futott build, unit vagy E2E teszt: a feladat a dokumentumok és ticketek összehasonlítása volt.
