# Change request, kontrakt és végrehajtási terv koherenciaaudit

Dátum: 2026-11-09. Forrás: az aktuális munkapéldány, a már meglévő módosításokkal együtt. Kizárólag dokumentum–ticket összevetés; a kód működését és a dokumentált teszteredmények valódiságát nem vizsgáltam. A későbbi ADR és a részletes lezárási bejegyzés elsőbbséget élvez a történeti tervvel szemben.

A ticket fogalma itt a `docs/devtasks/` mellett a backlog T-* sorait, a CR-eket, valamint az F*, A*/B*/C*, M* és L* végrehajtási kártyákat is magában foglalja. Egy másik dokumentumba mutató érdemi hivatkozás lefedés; nem követelmény minden specifikáció megismétlése a ticketben. A P1/P2 alább audit-javítási prioritás, nem a CR MoSCoW-prioritásának átírása.

## Dokumentumonkénti lefedettségi mátrix

A táblákban `R/` = `docs/fable_review/`, `S/` = `docs/fable_review_sonnet_implement/`, `CR/` = `docs/change-requests/`, `C/` = `docs/contracts/`, `D/` = `docs/decisions/`. A rövidített utak a bizonyítékokban is e feloldással értendők.

| Dokumentum | Ticketfelbontás / kapcsolódás | Minősítés |
|---|---|---|
| CR/cr260710-01-sql-aggregacio-qa.md:48 | Ötlépéses terv és G/W/T; aggregációs alap és későbbi S/07 C1; backlog aggregációs bejegyzések | Részleges nyomon követés: nincs saját T-* csomag és összesített CR-lezárás; ebből nem következik hiányzó funkció. S prioritás a CR-ben. |
| CR/cr260710-02-proaktiv-napi-osszefoglalo.md:51 | backlog:9–47, T-DIGEST-ARCH/BE/FE/QA/REVIEW; C/daily-digest-contract.md; ADR-0020 | Egyértelmű szerep- és függőségi bontás, S prioritás egyezik. Kontraktél-esetek: CH-04/05. |
| CR/cr260710-03-fontos-emailek-felismerese.md:48 | backlog:65–107, T-IMPMAIL-ARCH/DB/BE/QA/REVIEW; classify-email-kontrakt; ADR-0012 | Egyértelmű bontás, C prioritás egyezik. A korai osztályozás későbbi ADR-rel eldöntött, nem hiányzó ExtractDeadlines-integráció. |
| CR/cr260710-04-egeszsegugyi-idovonal.md:49 | Saját lépéslista és AC:32; nincs külön névvel visszakereshető T-* megvalósítási csomag a backlogban | DRAFT/C ötletként kidolgozott, szerepenkénti végrehajtási bontás még nincs. Ez tervezési lefedettség, nem vállalt szállítás elmulasztása. |
| CR/cr260710-05-penzugyi-intelligencia.md:51 | Saját lépéslista és AC:34; SQL-aggregációra épül | DRAFT/S; nincs önálló T-* csomag és regisztrált ütemezés. Az aggregáció megléte nem jelenti az anomália-/kategorizálás-AC teljes lefedését. |
| CR/cr260710-06-dokumentumkapcsolatok.md:42 | Saját adatmodell/API/UI terv és AC:27 | DRAFT/C; nincs külön T-* felbontás. A terv maga érdemi specifikáció, nem „hiányzó kontrakt”. |
| CR/cr260710-07-termeszetzetes-nyelvu-parancsok.md (helyes fájl: cr260710-07-termeszetes-nyelvu-parancsok.md):44 | ADR-0011, standalone A–H jegyzék; S/07 C2; S/04 cr260712-02 követő bővítés | Alap és követő munka több kártyában lefedett; teljes CR-lezárási kapcsolat széttagolt. C2 előfeltétel: CH-07. |
| CR/cr260710-08-ai-feedback-tanulas.md:41 | backlog:135–181, T-AIFB-ARCH/DB/BE/FE/QA/REVIEW; ai-feedback-kontrakt; ADR-0013 | Az első fázis részletesen bontott, C prioritás egyezik. A második tanulási fázis tudatosan külön scope. CH-08/09. |
| C/daily-digest-contract.md:1 | T-DIGEST-BE §1–8, QA §10; ADR-0020 | Jó közvetlen ticketbekötés; két specifikációs eltérés maradt. |
| C/classify-email-contract.md:1 | T-IMPMAIL-DB/BE/QA konkrét szakaszhivatkozásokkal | Részletes séma, pipeline, idempotencia és AC. A Tervezve fejléc történeti állapot; önmagában nem bizonyít jelenlegi hiányt. |
| C/ai-feedback-contract.md:1 | T-AIFB-* és szerepenkénti §7 | Részletes lefedés; ownership és logger-aláírás kétértelmű. |
| docs/backlog.md:1 | T-* csomagok, majd F0–F8 és A1–C4 megvalósítási napló | Vegyes terv/napló. A későbbi lezárások figyelembe vannak véve; a korai Tervezve és technikaiadósság-sorokat nem kezeltem automatikusan élő hiánylistaként. |
| S/00-README-sonnet-utasitasok.md:41 | Végrehajtási index | CH-03: Androidnál nem a legújabb végrehajtási tervre vezet. |
| R/05-ai-minoseg-javitasok.md:237 | R/06 és S/05 hibasoronkénti F*-kapcsolat | Elemző háttér, nem önálló végrehajtandó ticketlista. |
| S/05-ai-minoseg-javitasok.md:40 | 18 hibaleltár-tétel → F0–F8/B-hullám | Többség egyértelmű; #14 lezárási nyoma CH-06. |
| R/06-ai-minoseg-vegrehajtasi-terv.md:17 | F0–F8 fázisok → S/06 részletes kártyák | Egyértelmű bontás. A későbbi ADR-ek módosítják a kapu/modell-elvárásokat. |
| S/06-ai-minoseg-vegrehajtasi-terv.md:18 | F0–F8 ág, agent, AC, függőség; backlog:657 zárás | Végrehajtható; #14 kivételével a vizsgált referencia→lezárás kapcsolat követhető. |
| R/07-llm-melyebb-integracio.md:32 | A1–C4 → S/07 azonos kártyák | Teljes szerkezeti bontás. |
| S/07-llm-melyebb-integracio.md:1 | A1–C4, hullámok, AC; backlog megvalósítási bejegyzései | Részletes, dokumentált scope-eltérésekkel. C2 előfeltétel nincs lezáráshoz kötve: CH-07. |
| R/08-android-port-terv.md:208 | M0–M8 → S/08 v1 → full v2 | Történeti háttér; v1/v2 közötti már feloldott eltérések nem önálló hibák. |
| S/08-android-port-terv.md:1 | M0–M8 v1 | Full v2 által konszolidált történeti kártyák; index javítandó. |
| S/08-android-port-terv-hianyossagok.md:1 | X*/M* észrevételek → full v2 feloldási mátrix | Lefedett felülvizsgálati bemenet, nem új implementációs backlog. |
| S/08-android-port-terv-full.md:199 | M0–M8, K1–K4, részletes végrehajtási gráf és AC | Egyértelmű bontás, de CH-01/02/03 integrációs eltérések. |
| S/08-M0-emberi-elokeszuletek.md:1 | M0 és K2/K3/K4 kézi teendők | CH-01: M1-re visszamutató K2-előfeltétel. |
| R/09-hordozhato-telepitokeszlet.md:188 | L0–L8 → S/09 azonos kártyák | Egyértelmű bontás, az L6 követő CR saját kártyával szerepel. |
| S/09-hordozhato-telepitokeszlet.md:1 | L0–L8 ág, owner, AC, függőség | Részletes; 08 full v2 közös elemeinek átvezetése hiányos: CH-02. |
| R/09-telepitheto-termek-terv.md:1 | Átirányítás a hordozható telepítőkészletre | Helyes alias, nem hiányzó terv. |
| S/09-telepitheto-termek-terv.md:1 | Átirányítás a hordozható telepítőkészletre | Helyes alias, nem hiányzó ticketcsomag. |
| D/standalone-reminder-impl-plan.md:11 | A–H DB/BE/FE feladatok, függés és minőségkapuk | Egyértelmű bontás; külön T-* azonosító hiánya nem lefedetlenség. |

## Bizonyított eltérések és rendezésük

### CH-01 — P1 — M0/M1 függőségi kör

**Források:** `S/08-android-port-terv-full.md:219`, `:241`, `:319` M0→M1 sorrendet ír elő; `S/08-M0-emberi-elokeszuletek.md:63` az M0.3 előfeltételét jelentő K2-t csak M1 debug-build után tekinti teljesnek; `:99` ezt végrehajtási lépésként megismétli.

**Hatás:** a formális kártyagráf szerint M1 nem kezdhető, míg az M0-hoz szükséges emberi kapu M1-re vár. Az M0.2 hello-world scaffold lehetséges feloldás, de a checklist ezt nem nevezi meg. **Rendezés:** a spike debug-keystore/build és a végleges M1 külön nevet kapjon, a K2 annak tényleges előfeltételére mutasson. Ez tervezési kör, nem állítás a meglevő scaffold működéséről.

### CH-02 — P1 — A 08→09 közös komponens átadás nincs fogadó kártyába átvezetve

**Források:** `S/08-android-port-terv-full.md:77` fix `family-os.local` nevet, `:78` kötelező statikus/DHCP-foglalt IP-t ír; `S/09-hordozhato-telepitokeszlet.md:17` ezzel szemben `<hostname>.local`-t és statikus IP-igény nélküli telepítést rögzít, `:161` ezt L4-ben végrehajtatja. Ugyanitt a 08 full `:571` a `/downloads` tulajdonosának 09-et nevezi, és 09/L1-et fogyasztja; a 09 L1 `:59`–`:75` teljes lépés- és AC-listája csak konténerdisztribúciót tartalmaz, APK/nginx `/downloads` átadás nélkül.

**Hatás:** a két végrehajtó ugyanazt a hálózati konfigurációt eltérően készítheti el; a letöltési út owner-állítása és fogadó ticketje nem egyezik. **Rendezés:** 09 L4 közös név/IP/SAN szerződésének frissítése, és kifejezett `/downloads` alfeladat/AC L1-ben vagy más név szerint megjelölt kártyában. Az avahi NEM hiányzik: 09 L4 `:153`/`:161` lefedi; csak a kölcsönös „ha már megvan, használd” kapcsolat ütemezése tisztázandó.

### CH-03 — P2 — A végrehajtási index a felülírt Android-tervre mutat

**Források:** `S/00-README-sonnet-utasitasok.md:5` végrehajtási igazságforrásnak nevezi a mappát, `:52` viszont a régi `08-android-port-terv.md` fájlt listázza; a konszolidált `S/08-android-port-terv-full.md:1` v2 terv, a végén `:614`–`:643` a korábbi rések feloldását adja. A 09 terv `S/09-hordozhato-telepitokeszlet.md:6` szintén v1-re hivatkozik.

**Rendezés:** az index és keresztlinkek a full v2-re mutassanak; v1 kapjon történeti/átirányítási jelölést. A régi terv tartalmának puszta megmaradása nem hiba, az aktív belépési út elavulása igen.

### CH-04 — P2 — Az üres reggeli digest utáni napközbeni tétel viselkedése kétféle

**Források:** `D/ADR-0020-daily-digest-backgroundservice.md:73` reggeli pillanatképet, későbbi tételnél pótdigest nélküli működést dönt el. `C/daily-digest-contract.md:49`–`:60` viszont minden pollban újraértékel, ha nincs mai digest; `:219` üres esetben markert sem ír, és `:220` mégis azt állítja, ugyanaznap nincs újrapróbálkozás. `docs/backlog.md:40` és `:42` e kontraktot teszi T-DIGEST-BE/QA szerződésévé.

**Konkrét eset:** reggel üres eredmény; délben új, aznapi dokumentum; következő pollban a leírt feltételek teljesülnek, tehát digest küldhető. **Rendezés:** dönteni és AC-ban rögzíteni, hogy üres reggel után megengedett-e a késői első digest. Ha nem, a „kiértékelve, de üres” állapotot is reprezentálni kell. Nem a Hangfire→BackgroundService változás a hiba: azt az új ADR szabályosan rendezi.

### CH-05 — P2 — A digest reminder-kontraktja még kötelező horgonyból indul ki

**Források:** `C/daily-digest-contract.md:126` XOR-t, TaskId vagy DeadlineId kötelező jelenlétét feltételezi. `D/ADR-0011-tool-calling-vegrehajtasi-modell.md:125` D5 már horgony nélküli reminder mellett dönt; `D/standalone-reminder-impl-plan.md:62` és `:152` megadja a domain/FE felbontást. `docs/backlog.md:40` a régi digest-szakaszt adja a BE-ticketnek.

**Rendezés:** a digest lekérdezési és címképzési szabálya, továbbá a QA AC nevezze meg a standalone esetet. Ez szerződésdrift, nem a standalone ticket hiánya.

### CH-06 — P2 — A #14 referenciahibára nincs a teljes lezárást igazoló kártya-döntés

**Források:** `S/05-ai-minoseg-javitasok.md:54` a HallucinationGuard „egy rossz citáció miatt teljes eldobás” tételét F5-höz rendeli. `S/06-ai-minoseg-vegrehajtasi-terv.md:276`–`:304` F5 lépései prefix, vektortér, batch API, snippet/minSimilarity és feltételes modellváltás; guard-változtatás vagy elvetés nincs köztük. Ugyanakkor `docs/backlog.md:735` mind a 18 tételt lezártnak mondja, kizárólag #18 B-hullám részét kivéve. A végrehajtási DoD `S/06-ai-minoseg-vegrehajtasi-terv.md:428` kifejezett lezárást vagy halasztást kér.

**Rendezés:** #14 kapjon explicit „megtartva/elvetve/halasztva” indoklást és záró hivatkozást, vagy saját kártyát. Az audit nem javasolja a biztonsági guard automatikus gyengítését, és kódvizsgálat nélkül nem állítja, hogy a viselkedés változatlan maradt.

### CH-07 — P2 — C2 lezárásából nem követhető a tool-katalógus előfeltétel teljesülése

**Források:** `S/07-llm-melyebb-integracio.md:281` cr260712-02-t előbb elkészítendő előfeltételként nevezi meg. `S/04-cr-otletek.md:30`–`:34` e kártya négy új toolt határoz meg, és `:9` előzetes backlogba vételt ír. `docs/backlog.md:1572` C2 megvalósítási szakasza azonban nem azonosítja a cr260712-02 lezárását; a backlog egészében a CR-azonosító nem szerepel.

**Rendezés:** a C2-be visszahivatkozott tool-katalógus státuszát és bizonyítékát regisztrálni, vagy az előfeltételt dokumentált scope-döntéssel módosítani. Nem „nincs specifikáció”: a négytoolos CR-kártya létezik. Nem kódhiány-megállapítás.

### CH-08 — P2 — Az AI-feedback EF-mapping tulajdonosa ellentmondásos

**Források:** `C/ai-feedback-contract.md:185` a §2.3 mapping tulajdonosának backend-devet ír; ugyanazon kontrakt `:609`/`:617` db-engineer AC-ként adja. `docs/backlog.md:173` T-AIFB-DB tulajdona a mapping, miközben `:174` a BE párhuzamosítható.

**Rendezés:** a §2.3 fejléc kövesse a DB-ticketet, és az entity↔mapping átadási pont maradjon explicit. Különben ugyanaz a fájl két párhuzamos szereplő feladatának látszik.

### CH-09 — P2 — Az AI-feedback logger `jobType` szerződése két változatot ad

**Források:** `C/ai-feedback-contract.md:255`–`:263` minden logger-hívásnál kötelező `jobType` paramétert ír; `:293`–`:295` szerint facet/task/deadline esetben a logger vezeti le, a handler csak entityType-ot ad. `docs/backlog.md:174` mind a logger, mind a hookok megvalósítását e §3/§4 kontraktra bízza.

**Rendezés:** válasszon egy aláírást vagy explicit overloadokat; a hook-példák és a ticket AC ugyanazt használják. Ez a párhuzamos implementáció számára jelenleg nem egyetlen API-szerződés.

## Felülíró döntések és tudatos eltérések, amelyeket nem számoltam hibának

| Dokumentum | Figyelembe vett hatás |
|---|---|
| D/ADR-0003-mobil-csak-lan.md:1 | Android LAN-only és VPN/push korlátozás; az internetes push hiánya nem ticketlyuk. |
| D/ADR-0006-ai-modell-llama32.md:1 | A v2 döntés és backlog:717 szerint a jelenlegi modell megtartása elfogadott F6-eredmény; nem kötelező modellcsere. |
| D/ADR-0007-child-szerepkor-rbac.md:1 | A digest/AI/javaslat-szerepkörök normatív alapja; nincs feltételezett Child-jogbővítés. |
| D/ADR-0008-workers-realtime-jelzes.md:1 | Worker→API belső jelzés lefedett szerződés; nem kell minden feature-ticketbe újra leírni. |
| D/ADR-0009-reminder-generalas-es-csatorna.md:24 | Reminder-jóváhagyás és egycsatornás sor a későbbi elfogadott alap. |
| D/ADR-0010-compose-first-helm-kivetel.md:1 | Compose-first szállítás elfogadott eltérés; a 09 terv nem automatikusan hibás Helm nélkül. |
| D/ADR-0011-tool-calling-vegrehajtasi-modell.md:125 | D5 felülírja a korábbi kötelező horgonyt; a standalone jegyzék teljes feladatbontás. |
| D/ADR-0012-classifyemail-korai-fontossag.md:1 | A korai ClassifyEmail és meglévő későbbi dokumentum-extraction szétválasztása döntött, nem CR-lefedetlenség. |
| D/ADR-0013-ai-feedback-tanulas.md:1 | Gyűjtés/dashboard első fázis; a későbbi automatikus tanulás nem kimaradt elsőfázis-AC. |
| D/ADR-0014-eval-harness-es-kapu.md:1 | A rögzített mérési/kapuszabályt kell használni a régebbi feltétlen CI-gát megfogalmazás helyett. |
| D/ADR-0018-test-login.md:1 | A tesztbelépési út későbbi döntése érvényes; nem azonos a 09 L6 termékbeli helyijelszó-auth kártyával. |
| D/ADR-0019-vision-modell-valasztas-c4.md:1 | C4 tiszta scannel mért egyenlősége és további fotós korpusz igénye dokumentált, nem bizonyítatlanul „bukott feature”. |
| D/ADR-0020-daily-digest-backgroundservice.md:1 | BackgroundService és üres digest kihagyás felülírja a régi CR Hangfire/részben nyitott döntését. A fennmaradó él-eset CH-04. |

Az A2/A3/B2/C1 későbbi backlog-bejegyzései több helyen szűkítik az eredeti kártyákat (stream/E2E, intent-scope, opt-in agent). Ezeknél a döntés nyoma létezik, ezért nem számoltam automatikusan hiányzó implementációt. A karbantartási javaslat: az eredeti kártyák fejlécéből egyetlen link vezessen a végleges scope- és zárási bejegyzésre. Hasonlóan a CR-ek DRAFT fejléce nem bizonyítja, hogy a későbbi emberi döntések hiányoznak; az approval történet rekonstrukciója nem ennek a dokumentumauditnak a tárgya.

## Ellenőrzés és határ

A megnevezett CR-eket, három kontraktot, a teljes backlogot, az 05–09 tervpárokat és az Android-kiegészítéseket UTF-8-ként, adagokban olvastam; a releváns ADR-eket és a standalone jegyzéket külön összevetettem. A devtasks-katalógus és célzott szövegkeresés mellett nem követeltem új devtaskot olyan munkához, amely már F/M/L/CR-kártyaként részletesen bontott. A negatív megállapítások a vizsgált repo-dokumentumok nyomon követhetőségére vonatkoznak. Kódot, tesztet és külső issue-trackert nem ellenőriztem, forrásdokumentumot nem módosítottam.
