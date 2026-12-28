# AI feldolgozó pipeline — Family OS

> Státusz: DRAFT v0.1 · Dátum: 2026-06-26 · Nyelv: magyar
> Kapcsolódó: [architecture.md](architecture.md), [domain-model.md](domain-model.md),
> [search-strategy.md](search-strategy.md), [security-privacy.md](security-privacy.md)
> Rögzített döntések: [ADR-0001 pgvector](decisions/ADR-0001-vektor-tarolas-pgvector.md),
> [ADR-0002 Tesseract](decisions/ADR-0002-ocr-tesseract.md)

---

## 1. Cél és vezérlőelvek

A pipeline minden bejövő tartalmat (feltöltött dokumentum, manuális jegyzet,
Gmail-üzenet) ugyanazon a feldolgozó lánc-on enged át, hogy a struktúrázott
metaadat (összefoglaló, dátumok, javasolt feladatok, embedding) végül a saját
adatbázisba kerüljön.

Vezérlőelvek:

1. **Az AI nem aktivál.** Minden AI-eredmény `Origin = AiSuggested` státusszal
   kerül be (Task, Deadline, Tag, Topic — kapcsolódás). A user `Approve`-val
   állítja `AiApproved`-ra; addig nem tüzelnek belőle emlékeztetők.
2. **Idempotens lépések.** Egy lépés (`AiProcessingJob`) többszöri futása
   nem hoz létre duplikátumot. A target oldalon vagy upsert (egyetlen
   `IsCurrent = true` summary), vagy törlés-újraírás tranzakcióban
   (chunkok), vagy „suggestion ID" kulcs (deadline, task).
3. **Stage-enkénti queue.** Minden lépés külön `AiProcessingJob` sor.
   Indok: ha egy lépés elbukik (pl. embedding generálás), a többi nem
   szakad meg; külön retry, külön backoff.
4. **Privacy-guard.** A `PrivacyMode = LocalOnly` esetén a pipeline
   garantáltan csak lokális provider (Ollama) felé hív. Cloud provider
   még explicit task-konfigurációval sem aktiválható.
5. **Magyar nyelv first.** A promptok magyar nyelvűek, a kimenetnek
   magyarul kell visszajönnie (kivéve nyelvdetektálás és technikai mezők).
6. **Költségminimalizálás.** Minden lépés bemenete a *legkisebb* szükséges
   tartalom (chunk, summary), nem a teljes dokumentum, ha elkerülhető.

---

## 2. Pipeline áttekintés

```
                                    ┌──────────────────────────┐
                                    │ Bemenet (3 forrás)       │
                                    │  - Feltöltés (PDF, kép)  │
                                    │  - Manuális jegyzet      │
                                    │  - Gmail üzenet          │
                                    └────────────┬─────────────┘
                                                 │
                                                 ▼
                          ┌──────────────────────────────────────┐
                          │ 1. Bemenet rögzítés (Document/Note/  │
                          │    EmailMessage) + Sha256 dedup      │
                          │    processing_status = Pending       │
                          │    AiProcessingJob: ExtractText      │
                          └────────────┬─────────────────────────┘
                                       ▼
                          ┌──────────────────────────────────────┐
                          │ 2. Szövegkinyerés                    │
                          │    PDF text layer → Tesseract OCR fb │
                          │    → DocumentText (tsv generated)    │
                          │    AiProcessingJob: DetectLanguage   │
                          └────────────┬─────────────────────────┘
                                       ▼
                          ┌──────────────────────────────────────┐
                          │ 3. Nyelvdetektálás                   │
                          │    Document.Language frissítés       │
                          │    AiProcessingJob: Classify, Summa- │
                          │    rize, ExtractDeadlines, Extract-  │
                          │    Tasks, Embed (mind Queued)        │
                          │    processing_status = Analyzing     │
                          └────────────┬─────────────────────────┘
                                       │
            ┌──────────┬───────────────┼───────────────┬─────────────┐
            ▼          ▼               ▼               ▼             ▼
       ┌────────┐ ┌─────────┐    ┌──────────┐    ┌──────────┐  ┌──────────┐
       │ 4.     │ │ 5.      │    │ 6.       │    │ 7.       │  │ 8.       │
       │Classify│ │Summary  │    │Deadline  │    │Task      │  │Embedding │
       │+ facet │ │(hu)     │    │extract   │    │extract   │  │(chunks)  │
       │detect  │ │         │    │          │    │          │  │          │
       └───┬────┘ └────┬────┘    └────┬─────┘    └────┬─────┘  └────┬─────┘
           │           │              │               │             │
           ▼           ▼              ▼               ▼             ▼
   Topic/Tag link  DocumentSummary  Deadline      Task         DocumentChunk
   (Origin=AiSug)  (IsCurrent=true) (Origin=      (Status=     (vector 768)
                                    AiSuggested)  Suggested,
                                                  Origin=
                                                  AiSuggested)
           │           │              │               │             │
           └───────────┴──────────────┴───────────────┴─────────────┘
                                       ▼
                          ┌──────────────────────────────────────┐
                          │ 9. Finalizálás (PipelineOrchestrator)│
                          │    mind az 5 job lezárult →          │
                          │    Done (ha nem MIND Failed);        │
                          │    mind Failed → Failed              │
                          │    → user jóváhagy / elvet            │
                          └──────────────────────────────────────┘
```

**Finalizálási szabály (normatív, a `PipelineOrchestrator` szerint):**
minden job-befejezés után az orchestrator ellenőrzi az 5 párhuzamos job
(Classify, Summarize, ExtractDeadlines, ExtractTasks, Embed) legutóbbi
futásait. Ha mind lezárult: `Done`, kivéve ha **mindegyik** `Failed` —
akkor `Failed`. Részleges hiba (pl. 4 sikeres + 1 Failed) tehát `Done`-t
ad; a hibás lépés az admin `/admin/jobs` felületén látható és
retry-olható. A feldolgozási progress push a Workers-ből MVP-ben nem
valós idejű ([ADR-0008](decisions/ADR-0008-workers-realtime-jelzes.md)) —
a UI polling/refresh útján frissül.

**Sorrend megjegyzések:**
- A 4–8. lépések közül a 4. (osztályozás) befejezésére várhat a 6. és 7.
  (topic-érzékeny prompttal jobb deadline/task kinyerés). MVP-ben a négy
  AI lépés szekvenciálisan fut egymás után (egy worker = egy modell),
  mert az Ollama lokálisan szekvenciális, így a párhuzamosítás nem nyerő.
- Az 5. (summary) függetlenül futtatható; 8. (embedding) szintén — ezek
  bármikor előzhetik a többit, ha a queue így ütemezi.

---

## 3. Lépésenkénti specifikáció

### 3.1 Bemenet rögzítés (job nélkül, szinkron API hívás)

- **Trigger:** REST endpoint (`POST /api/v1/documents`, `POST /api/v1/notes`)
  vagy `EmailIngestionPoller`.
- **Műveletek:**
  - Sha256 dedup ellenőrzés (`document.sha256` UNIQUE) — duplikátum esetén
    a meglévő rekord URL-jét adjuk vissza, új feldolgozás nélkül.
  - Fájltár-mentés (`IDocumentStorage.SaveAsync`).
  - `Document` insert (`processing_status = Pending`, `origin = Manual`
    vagy `ImportedFile`/`ImportedEmail`).
  - Egyetlen `AiProcessingJob` (type = `ExtractText`) létrehozása ugyanabban
    a tranzakcióban.
  - **Note-oknál szűkített pipeline:** manuális jegyzet csak `Embed` jobot
    kap (nincs Classify/Summarize/Extract* — a jegyzet nem igényel
    összefoglalót, a user maga címkézi).
- **Sikermérce:** 201 + Document DTO < 500 ms (50 MB-os fájlra is, mert
  ez I/O dominált, nem AI).

### 3.2 Szövegkinyerés (`JobType = ExtractText`)

- **Cél:** Egy nyers `DocumentText.Content` előállítása. Output: `DocumentText`
  rekord vagy `failed`.
- **Algoritmus:**
  1. MIME alapján megnézi: PDF → próbáljon szöveg-réteget kinyerni (`PdfPig`).
     Ha a kinyert text > 100 char és > 80% nyomtatható, OK.
  2. Egyébként **Tesseract OCR** (`hun + eng` nyelvi csomag, `EngineMode.Default`).
     OCR előtt deskew-előfeldolgozás fut (`Pix.Deskew()`, 06-ai-minoseg-
     vegrehajtasi-terv F8) — biztonságos, alacsony bizalmi szint esetén az
     eredeti kép klónjára esik vissza. Binarizálás **nem** fut: mérve lett
     (2 szintetikus scan, több paraméter-kombináció) és minden kipróbált
     beállítás rontotta a felismerést legalább az egyik nyelven — lásd
     `docs/backlog.md` F8 szakasz.
  3. Kép → közvetlenül Tesseract (ugyanaz a deskew-előfeldolgozás).
  4. TXT / DOCX → natív parser (DOCX-hez `DocumentFormat.OpenXml`).
  5. EmailMessage body → már elérhető a `EmailMessage.BodyText`-ben; csak
     copy.
- **Eredmény tárolás:**
  - `DocumentText` upsert (1:1 `document_id` UNIQUE).
  - `extraction_method` enum kitöltése (`PdfTextLayer`, `TesseractOcr`,
    `EmailBody`, `ManualPaste`).
  - `ocr_confidence` átlag, ha OCR futott.
  - `char_count` cache.
- **Következő lépés:** új `AiProcessingJob` (`DetectLanguage`).
- **Hibakezelés:** ha az OCR is üres outputot ad → `DocumentText.Content = ''`,
  `Document.processing_status = Failed`. **NEM** próbáljuk újra automatikusan —
  csak emberi újrafeltöltéssel (rosszabb minőségű scan jellemzően OCR-rel sem
  megy magasabb retry-jal).

### 3.3 Nyelvdetektálás (`JobType = DetectLanguage`)

- **Cél:** `Document.Language` kitöltése.
- **Algoritmus:** Lokális, NEM AI provider hívás. `NTextCat` csomag, a
  `DocumentText.Content` első 1000 karakteréből. A bundled `Core14.profile.xml`
  nyelvi profil NEM ismeri a magyart (06-ai-minoseg-vegrehajtasi-terv F8) —
  ezért `Ai:Ollama:SupportedLanguages` egyetlen bejegyzésen (`"hu"`) marad, és
  a detektálás ténylegesen NEM fut (minden dokumentum `"hu"`-nak számít);
  lásd `docs/backlog.md` F8 szakasz.
- **Indok a külön lépésre:** olcsó, gyors, de nem kell minden írásnál újra
  futtatni; külön job-ként jól mérhető és retry-olható.
- **Eredmény:** `Document.Language` (`hu`, `en`, …); ha eltér a feltöltéskor
  manuálisan megadottól, marad a manuális. `DocumentText.LanguageDetected`
  külön mező a tényleges detekcióhoz (audit célra).
- **Következő:** egyszerre 5 új `AiProcessingJob` enqueue:
  `Classify`, `Summarize`, `ExtractDeadlines`, `ExtractTasks`, `Embed`.
  `Document.processing_status = Analyzing`.

### 3.4 Osztályozás (`JobType = Classify`)

- **Cél:** Legfeljebb egy Topic és Tag(ek) javaslat + facet típus felismerés (ez egy
  Warranty / MedicalRecord / FinancialRecord-e?).
- **Bemenet:**
  - A `DocumentText.Content` head+tail ablaka (`AiTextWindow.HeadTail`:
    első 8000 + utolsó 4000 karakter, F3/F4 — a határidők/összegek gyakran
    a dokumentum VÉGÉN vannak, ezért nem elég egy flat első-N-karakter vágás).
  - A létező témák slug–név listája (`TopicCandidate`).
- **Prompt template (magyar):** lásd 4.1.
- **Kimenet (várt JSON, `OllamaDocumentClassifier.ParseResult`):**
  ```json
  {
    "topicSlug": "biztositas",
    "tags":   ["axa", "2026"],
    "facetType": "Financial"     // "Warranty" | "Medical" | "Financial" | null
  }
  ```
  Nincs `confidence` mező — a `ClassificationResult` nem tartalmaz ilyet.
  A `topicSlug` egy létező téma slug-ja vagy `null`, ha nincs találat,
  üres a jelöltlista, vagy a modell ismeretlen slug-ot ad vissza.
  A `topic.slug` globálisan egyedi, `/` nélküli azonosító; a prompt
  a slug–név listát kapja meg. A hierarchia csak megjelenítési kérdés. A tag-nevek lowercase-normalizáltak.
- **Adatbázis-művelet:**
  - Topic-slug feloldás → ha létezik, legfeljebb egy `DocumentTopic` insert
    (`origin = AiSuggested`, `IsApproved = false`); ha nem létezik, **nem hozunk létre** új Topic-ot
    automatikusan — csak az ismert taxonómiához igazítunk.
  - Tag insert idempotens (`name lower(.)` UNIQUE) — új Tag-et **létrehozhatunk**
    (lapos, olcsó), `usage_count` növelése.
  - Facet típus → ennek alapján az 5. lépés után létrejön a megfelelő
    facet entitás (Warranty / MedicalRecord / FinancialRecord). A facet
    mezőit (`product_name`, `purchase_date`, `vendor`, `amount`, …) az
    entitás-kinyerés tölti — lásd a megfelelő lépéseket.

### 3.5 Összefoglaló (`JobType = Summarize`)

- **Cél:** 3–5 magyar mondat tömör összefoglaló a dokumentumról.
- **Bemenet:** `DocumentText.Content` (max 12 000 char-ig; ha hosszabb,
  map-reduce: 4000 char-os chunkonként mini-összefoglaló → meta-összefoglaló —
  `OllamaDocumentSummarizer.MaxSinglePassChars`/`ChunkSize`).
- **Prompt template:** 4.2.
- **Kimenet:** JSON `{ "summary": string }` (a 6.3 parse-validáció miatt
  minden LLM-kimenet JSON).
- **Tárolás:** `DocumentSummary` insert (`is_current = true`); a korábbi
  `is_current` átállít `false`-ra ugyanabban a tranzakcióban (partial UNIQUE
  index miatt sorrend kötelező).
- **Megj.:** Ez a leggyakrabban újrafuttatott lépés (új prompt-verzió / új
  modell esetén). A `prompt_version` mező teszi átláthatóvá.

### 3.6 Határidő-kinyerés (`JobType = ExtractDeadlines`)

- **Cél:** Strukturált `DeadlineSuggestion` lista a dokumentum szövegéből.
- **Bemenet:**
  - `DocumentText.Content` head+tail ablaka (első 8000 + utolsó 4000 char,
    `AiTextWindow.HeadTail` — a határidők gyakran a dokumentum VÉGÉN vannak,
    F3/F4 fix a korábbi flat-fejvágásra).
  - A mai dátum (`IClock.Today`), hogy a relatív dátumok („30 napon belül")
    értelmezhetők legyenek.
- **Prompt template:** 4.3.
- **Kimenet (várt JSON tömb, `OllamaDeadlineExtractor.ParseDeadlines`):**
  ```json
  [
    {
      "title": "Autó kötelező biztosítás lejár",
      "dueDate": "2026-09-14",
      "description": "Kötvény lejárati dátuma: 2026.09.14."
    }
  ]
  ```
  Nincs `category`, `confidence` vagy `evidenceQuote` mező — csak
  `title`/`dueDate`/`description` létezik a kinyerőben és a promptban.
- **Adatbázis-művelet:** minden bejegyzés egy `Deadline` insert
  (`status = Upcoming`, `origin = AiSuggested`, `source_document_id` mutatva
  a dokumentumra). Mindegyikhez egy default Reminder javaslat is születik
  (lásd 3.10).
- **Validáció:** `title` és `dueDate` kötelező (egyébként a bejegyzés
  eldobva); `dueDate` a `yyyy-MM-dd` formátumnak megfelel ÉS `>= ma`
  (múltbeli dátumú javaslat eldobva zaj-szűrésként).
- **De-duplikáció:** ugyanazon `(source_document_id, title, due_date_utc)`
  kombinációra nem hozunk létre újat (idempotencia újrafutásra).

### 3.7 Feladat-kinyerés (`JobType = ExtractTasks`)

- **Cél:** `TaskSuggestion` lista — tennivalók, amik a dokumentumból
  következnek (nem azonosak a határidőkkel).
- **Bemenet:**
  - `DocumentText.Content` (mint a 3.6).
  - A háztartás `FamilyMember`-ek listája (név + relation), hogy a modell
    javasolhasson felelőst.
- **Prompt template:** 4.4.
- **Kimenet (várt JSON, `OllamaTaskExtractor.ParseTasks`):**
  ```json
  {
    "tasks": [
      {
        "title":  "Kötelező biztosítás megújítása",
        "description": "Ajánlatot kérni 30 napon belül több biztosítótól.",
        "dueDate": "2026-08-15",
        "assignedToHint": "Apa"
      }
    ]
  }
  ```
  A tömb egy `"tasks"` kulcs alatt van (nem flat top-level tömb); nincs
  `priority` vagy `confidence` mező.
- **Adatbázis-művelet:** `Task` insert, `status = Suggested`,
  `origin = AiSuggested`. Az `assignedToHint` alapján próbáljuk
  feloldani egy konkrét `FamilyMember`-re (egyezés `display_name` vagy
  `relation` alapján); ha bizonytalan, `assigned_to_family_member_id = null`.
- **Megj.:** A `Task` és `Deadline` overlapping. A pipeline megengedi,
  hogy ugyanaz az esemény mindkettőben szerepeljen — a felhasználó
  döntheti el, melyiket fogadja el (vagy mindkettőt). De-duplikáció:
  ha egy `Task` és egy `Deadline` ugyanarra a dokumentumra utal, és a
  cím + dátum 85%+ levenshtein hasonlóságú, az UI vizuálisan összevonja.

### 3.8 Entitás-kinyerés a facet-hez (sub-step a 3.6/3.7 mellett)

**Láncolás:** a 3.4 Classify lépés a `facetType != null` eredmény esetén
enqueue-ol egy `JobType = ExtractFacet` jobot (idempotensen: ha már van
Queued/Running facet-job a dokumentumra, nem duplikál). A facet-lépés a
9. lépés (`Done`) *után* is befejeződhet — a facet-adat késleltetve
jelenik meg a UI-n, ez vállalt viselkedés. A 3.4 osztályozó által
visszaadott `facet` érték alapján az alábbi extra lépés fut:

- **Ha `facet = Warranty`:** `JobType = ExtractEntities`, `OllamaWarrantyExtractor`,
  kimeneti JSON-ja: `productName`, `purchaseDate`, `expiryDate`,
  `warrantyMonths`, `notes` (`WarrantyExtraction` record — nincs `brand`,
  `model`, `serialNumber`, `purchasePrice`, `currency`, `seller` mező). →
  `Warranty` insert (1:1 a Document-re).
- **Ha `facet = Medical`:** `OllamaMedicalRecordExtractor`, kimenet:
  `recordType`, `doctorName`, `recordDate`, `diagnosis`, `notes`
  (`MedicalRecordExtraction` record — nincs külön `title` mező). Kötelező a
  `family_member_id` — ha az AI nem tudja eldönteni, akkor a facet-rekord
  nem jön létre automatikusan, hanem egy *megerősítendő* javaslat-blokk
  jelenik meg a UI-on.
- **Ha `facet = Financial`:** `OllamaFinancialRecordExtractor`, kimenet:
  `recordType`, `vendor`, `amount`, `currency`, `issueDate`, `dueDate`,
  `isPaid`, `recurrencePeriod` (`FinancialRecordExtraction` record). →
  `FinancialRecord` insert.

A facet-entitás-kinyerés MVP-ben **egyetlen** AI hívás dokumentumonként;
a prompt template a facet típusa alapján kerül kiválasztásra.

### 3.9 Embedding generálás (`JobType = Embed`)

- **Cél:** A tartalom chunkolása és minden chunk-ra embedding generálása →
  `DocumentChunk` / `NoteChunk` / `TaskChunk` / `DeadlineChunk`.
- **Érintett entity-típusok:**
  - **Document:** a `DocumentText.Content` alapján (OCR/szöveg-kinyerés eredménye).
  - **Note:** a `Note.Body` alapján.
  - **Task:** szintetizált szöveg formátuma: `"Feladat: {Title}\nPrioritás: {Priority}\n{Description}\nEsedékes: {yyyy-MM-dd}"`.
  - **Deadline:** szintetizált szöveg formátuma: `"Határidő: {Title}\nKategória: {Category}\nEsedékes: {yyyy-MM-dd}\n{Description}"`.
- **Trigger:**
  - Document/Note: az AI pipeline 3. lépésében (DetectLanguage után) enqueue-olódik.
  - Task/Deadline: a `Create` és `Patch` command handler-ek enqueue-olnak egy `Embed` jobot minden egyes mentés után.
  - **Backfill:** az `EmbedBackfillService` (Workers startup) felkutatja a chunk nélküli Task és Deadline rekordokat (pl. az embedding infrastruktúra bevezetése előtt létrehozottakat) és Embed jobokat vesz fel hozzájuk.
- **Algoritmus:**
  1. A szöveget szakaszokra bontjuk (preferáltan bekezdés-határok mentén,
     max 800 token / chunk, ~100 token overlap-pel).
  2. Tokenizáció: heurisztika — átlagos magyar szöveg ~1.4 token / szó.
  3. `IEmbedder.EmbedAsync(batch)` — alapmodell `nomic-embed-text:v1.5` (768-dim).
  4. Upsert a megfelelő chunk-táblába (`(entity_id, chunk_index)` UNIQUE).
- **Idempotencia újrafuttatáskor:** ha az `embedding_model` változatlan,
  a `chunk_index`-en upsert; ha modellt cserélünk, törlünk minden chunkot
  a régi modellnévre és újra generáljuk.
- **Hibakezelés:** modell timeout / hosszú text → exponenciális backoff.
  Ha 5 attempt után sem sikerül: `Document.processing_status = Failed`,
  de a Summary/Deadline/Task lépések eredménye **megmarad** (külön job).

### 3.10 Default Reminder-ek a jóváhagyáskor

**A pipeline a Deadline-javaslathoz NEM hoz létre Reminder-t**
([ADR-0009](decisions/ADR-0009-reminder-generalas-es-csatorna.md)).
A default reminderek a felhasználói jóváhagyáskor
(`POST /deadlines/{id}/approve`) generálódnak a `DefaultReminderPolicy`
szerint, csak jövőbeli trigger-időpontokra:

| Category | Default reminder offset-ek | Csatorna |
|---|---|---|
| Insurance | 30, 7, 1 nap előtt | InApp |
| Inspection | 30, 7 nap előtt | InApp |
| Invoice | 14, 3 nap előtt | InApp |
| Subscription | 14, 3 nap előtt | InApp |
| Medical | 7, 1 nap előtt | InApp |
| School | 7, 1 nap előtt | InApp |
| Personal / Other | 7, 1 nap előtt | InApp |

Email-értesítés az eszkalációnál (új, `Email` csatornás Reminder-sor)
vagy explicit felhasználói reminderrel jön létre. Részletek:
`reminder-engine.md` 2.4.

---

## 4. Prompt template-ek

Minden prompt egy közös rendszer-prompt prefixet kap, amely magyar nyelvű
JSON kimenetet kér és tiltja a kitalálást.

### 4.0 Közös rendszer-prompt (sysprefix)

```
Te egy magyar nyelvű családi információkezelő rendszer feldolgozó modulja vagy.
A feladatod mindig egy konkrét feladatra korlátozódik, amelyet alább kapsz.

Általános szabályok:
- A válaszodnak SZIGORÚAN érvényes JSON formátumúnak kell lennie a kért
  sémában. Semmi extra szöveg, semmi magyarázat, semmi markdown blokk.
- Ha az információ nem áll rendelkezésre, használj null-t. Soha ne találj ki adatot.
- A dátumokat ISO 8601 formátumban add vissza (YYYY-MM-DD).
- A nyelv: magyar, ahol szöveges output van.
- Ha a forrásszöveg nem magyar nyelvű, a kimenetnek akkor is magyarul kell lennie
  (kivéve a tulajdonneveket, márkákat, számokat).
- Csak az adott lépés kimeneti sémájában szereplő mezőket add vissza.
```

### 4.1 Osztályozó prompt

```
Feladat: a dokumentum besorolása témakörökbe és típusokba.

Engedélyezett témakörök (slug-okkal):
{topic_taxonomy_json}

Lehetséges facet típusok: "Warranty", "Medical", "Financial", null.

Add vissza:
{
  "topicSlug": string | null,  // egy létező slug; találat nélkül null
  "tags":   [string],          // 0..5 szabad-szöveges címke
  "facetType": "Warranty" | "Medical" | "Financial" | null
}

Dokumentum szövege:
"""
{text}
"""
```

### 4.2 Összefoglaló prompt

```
Feladat: a dokumentum tartalmának 3-5 mondatos, magyar nyelvű, tényszerű
összefoglalása.

Szabályok:
- Csak a dokumentumban szereplő tények.
- Nincs vélemény, nincs következtetés.
- Kerüld a "valószínűleg", "valószínű" megfogalmazásokat.

Válasz formátum:
{
  "summary": string
}

Dokumentum szövege:
"""
{text}
"""
```

### 4.3 Határidő-kinyerő prompt

```
Feladat: a dokumentumban szereplő összes idő-kötött határidő, lejárati dátum,
megújulási dátum kinyerése.

Mai dátum: {today_iso}

Add vissza JSON tömb formájában (üres tömb, ha nincs):
[
  {
    "title": string,                       // rövid, magyar
    "dueDate": "YYYY-MM-DD",
    "category": "Insurance" | "Invoice" | "Inspection" | "School" |
                "Medical" | "Subscription" | "Personal" | "Other",
    "confidence": number,                  // 0.0-1.0
    "evidenceQuote": string                // a forrásszöveg pontos idézete
  }
]

Csak olyan határidőket vegyél fel, amelyek explicit dátumot tartalmaznak,
vagy a mai dátumhoz képest egyértelműen kiszámolhatók (pl. "30 napon belül").

Dokumentum szövege:
"""
{text}
"""
```

### 4.4 Feladat-kinyerő prompt

```
Feladat: javasolt teendők a dokumentum alapján.

A háztartás tagjai (név | szerep):
{family_members_list}

Add vissza JSON tömb formájában (üres tömb, ha nincs egyértelmű teendő):
[
  {
    "title":   string,                    // imperatívuszban, max 80 char
    "description": string,                // 1-2 mondat, opcionális
    "dueDate": "YYYY-MM-DD" | null,
    "assignedToHint": string | null,      // egy név vagy szerep a fenti listából
    "priority": "Low" | "Normal" | "High",
    "confidence": number
  }
]

Csak akkor javasolj feladatot, ha a dokumentum konkrét emberi cselekvést kíván
(megrendelés, megújítás, ügyintézés). A puszta információ-jellegű tartalom
NEM teendő.

Dokumentum szövege:
"""
{text}
"""
```

### 4.5 Facet-entitás prompt (példa: Warranty — `extract-warranty.v1.txt`)

```
Kerd le a jotallasi informaciokat az alabbi dokumentumbol.

Dokumentum:
{{document}}

Valasz kizarolag ervenyes JSON formatumban:
{"productName": "...", "purchaseDate": "YYYY-MM-DD|null", "expiryDate": "YYYY-MM-DD|null", "warrantyMonths": null, "notes": "..."}
```

Ez az 5 mező a teljes séma (`WarrantyExtraction` record) — nincs `brand`,
`model`, `serialNumber`, `purchasePrice`, `currency`, `seller` vagy
`confidence` mező sem a promptban, sem a parse-olóban.

### 4.6 Q&A prompt (kérdés-válasz, használati felület)

```
Te egy magyar nyelvű családi tudásbázis asszisztense vagy. Válaszolj a
felhasználó kérdésére KIZÁRÓLAG a megadott idézett források alapján.

Szabályok:
- Ha a források nem tartalmazzák a választ, mondd ki egyértelműen, hogy
  "Nincs erre vonatkozó adat a rögzített dokumentumok között."
- Soha ne találj ki tényt.
- Minden ténynél hivatkozz vissza a forrásra a "[forrás: <doc_id>]" jelöléssel.
- Légy tömör (max 3 mondat), kivéve, ha a kérdés részletes kifejtést kér.

Idézett források:
{retrieved_chunks_json}

Kérdés:
{question}
```

---

## 5. Javaslat → jóváhagyás állapotgép

Minden AI-eredeti entitásra (Task, Deadline, DocumentTopic, DocumentTag,
Warranty / Medical / Financial facet, Reminder) az alábbi állapotok
értelmezettek:

```
            ┌─────────────────────┐
            │  AiSuggested        │   alap állapot, NEM aktív
            └─────────┬───────────┘
            user     │ user
            "Reject" │ "Approve"        ┌──────────────┐
            ┌────────┴────────┐         │ AiApproved   │ aktív,
            │ (törlés vagy    │         │ (Origin=     │ tüzelnek
            │  IsDismissed)   │         │  AiApproved) │ reminderek
            └─────────────────┘         └──────────────┘
```

- A **Task**-nál: a `Status` átáll `Suggested → Open`-re a jóváhagyás-akcióban
  *és* az `Origin` átáll `AiSuggested → AiApproved`-ra ugyanabban a
  tranzakcióban; `approved_by_user_account_id` + `approved_utc` kitöltve.
- A **Deadline**-nál: `Status` marad `Upcoming` (vagy `Due`/`Passed`
  számolódva), de az `Origin = AiApproved` lesz; csak ettől kezdve generálja
  a Reminder Dispatcher a kapcsolódó emlékeztetőket.
- A **DocumentTag/Topic** join-rekordnál: jóváhagyás = az `Origin` átírása.
- A **facet** (Warranty/Medical/Financial) entitásnál: a soft-delete-tel
  törli, ha elveti; a jóváhagyás = `Origin = AiApproved`.

A jóváhagyási UI batch-műveletként is működik: egy dokumentumra az összes
javaslat egyetlen kattintással elfogadható (lásd `frontend-structure.md`).

---

## 6. Hibakezelés, retry, idempotencia

### 6.1 Retry mátrix

| Lépés | Max attempt | Backoff | Megj. |
|---|---|---|---|
| ExtractText (text layer) | 1 | – | determinisztikus, nincs retry |
| ExtractText (OCR) | 2 | 30s | csak ha futási hiba (segfault), nem üres output |
| DetectLanguage | 3 | 10s, 30s | |
| Classify | 5 | 60s × 2^attempt, max 6h | LLM hívás, hálózati hiba |
| Summarize | 5 | 60s × 2^attempt, max 6h | |
| ExtractDeadlines | 5 | 60s × 2^attempt, max 6h | |
| ExtractTasks | 5 | 60s × 2^attempt, max 6h | |
| Embed | 5 | 60s × 2^attempt, max 6h | hosszú szöveg → chunk-szintű retry |

### 6.2 Idempotencia kulcsok

- **DocumentSummary:** partial UNIQUE `(document_id) WHERE is_current = true`
  → tranzakció: régi `is_current = false`, új insert `is_current = true`.
- **DocumentChunk:** `(document_id, chunk_index)` UNIQUE → upsert.
- **Deadline / Task suggestion:** ha ugyanaz a `(source_document_id, title,
  due_date)` tripla már létezik nem-Dismissed státuszban, skip insert.
- **Topic/Tag link:** `(document_id, topic_id)` / `(document_id, tag_id)`
  PRIMARY KEY → idempotens insert ON CONFLICT DO NOTHING.

### 6.3 JSON parse-hibák

Az LLM kimenet validációja Newtonsoft/STJ + sémavalidátor (JsonSchema). Ha
a kimenet nem érvényes:
- 1. retry: ugyanaz a prompt, de a sysprefixhez hozzáfűzve „Az előző válasz
  nem érvényes JSON volt: <röviden mi a hiba>. Pontosan a kért séma szerint
  válaszolj."
- 2. retry után: `Failed` státusz, error log, **nem** szakítja meg a többi
  lépést.

### 6.4 PrivacyMode kapu

Ha futás közben a config átáll `LocalOnly`-ra, a futó cloud-job
befejezi a jelenlegi hívást (nem szakítjuk meg adatszivárgási kockázat
nélkül), de a *következő* lépés Ollama provider-rel megy.
**Új** dokumentum cloud provider-t soha nem fog hívni `LocalOnly` alatt.

### 6.5 Ollama-konkurrencia és dedikált job-queue (F7, 06-ai-minoseg-vegrehajtasi-terv)

A Hangfire `WorkerCount=4`-es defaultja önmagában akár 4 párhuzamos LLM-
hívást engedne egyetlen (jellemzően egygépes) Ollamára, ami timeout-
lavinát okozhat egy 30b-s modellel. Két, egymást kiegészítő korlát védi
ez ellen:

- **`OllamaConcurrencyGate`** — egy per-process `SemaphoreSlim`, amit az
  `OllamaHttpClient` (chat) ÉS az `OllamaEmbedder` (embedding) is megoszt,
  mert mindkettő ugyanazt a helyi Ollama-példányt terheli.
  `Ai:Ollama:MaxConcurrentRequests` (default 2, RPi-profil 1).
- **Dedikált Hangfire `"ai"` queue** — `[Queue("ai")]` az `AiJobExecutor.
  ExecuteAsync`-en, külön `AddHangfireServer` regisztrációval és saját
  workerszámmal (`Hangfire:AiQueueWorkerCount`, default 2, RPi-profil 1);
  a `"default"` queue változatlanul 4 workerrel fut (jövőbeli, nem-AI
  jobokhoz — jelenleg nincs ilyen a kódbázisban).

Per-task HTTP timeout-felülbírálás is létezik (`OllamaInferenceOptions.
TimeoutSeconds`, null = globális `Ai:Ollama:TimeoutSeconds`) — pl. a
`summarize` feladat 180s-ra van állítva nagy dokumentumokhoz, a többi a
globális 120s-on marad.

---

## 7. Offline / catch-up viselkedés

### 7.1 PC kikapcsolt → bekapcsolt

- Új feltöltés a PC-n nem történik (LAN-only, ADR-0003).
- A `EmailIngestionPoller` indulás után azonnal lefut egy „catch-up sync"-et
  a Gmail-en (a `last_sync_utc` óta érkezett üzenetek).
- Az `ai_processing_job` régi `Queued` és `Failed AND next_attempt_utc <=
  now()` rekordok feldolgozása megkezdődik, prioritás szerint.
- A `DueReminderDispatcher` az 1.3 katch-up módban a kihagyott
  emlékeztetőket egyszerre küldi ki (batch-elve, hogy az UI ne robbanjon).

### 7.2 Ollama nem elérhető

- Az AI lépések `Failed`-be esnek `error_message = 'AI provider unavailable'`-lal,
  `next_attempt_utc` backoff-fal — a scheduler a `Failed` sorokat is
  felveszi, amikor az idő lejárt (database-schema.md 4.16), így az Ollama
  visszatértekor a queue magától feldolgozódik.
- A `/healthz/ready` az Ollama-t csak *degraded* jelzésként mutatja, nem
  buktatja a readiness-t (a nem-AI funkciók Ollama nélkül is működnek).
- Nincs cloud-fallback `LocalOnly` esetén.

### 7.3 Hibrid mobil → lokális PC (jövőbeli, nem MVP)

Az `idea.md` brief eredetileg felvetette, hogy a telefon detektálja a hazai
hálózatot és az AI feladatokat „delegálja" a PC-nek. Ez **az ADR-0003 LAN-only
döntéssel egybevágva** azt jelenti: a mobil app *eleve* csak otthon kommunikál
a backenddel — nincs külön „remote delegation" mechanizmus szükséges.
A mobil offline tartalmat (pl. lefotózott számla) feltölti, amint a telefon
visszacsatlakozik a háztartási Wi-Fi-re. A „stacked tasks" fogalmát a
durable AI job queue valósítja meg — semmilyen kliens-oldali sorba állítás
nem kell.

---

## 8. Provider képességmátrix

> Modell-alapértelmezés: **`llama3.2:3b`** gyenge hardveren; erős
> hardveren (16+ GB RAM) **`qwen3-coder:30b`** (ADR-0006 v2 —
> 06-ai-minoseg-vegrehajtasi-terv F6 eval-alapú felülvizsgálata után
> tudatosan megtartva a `docker-compose.yml`-ben, a `gpt-oss:20b`
> jelölttel szemben mérve jobbnak bizonyult). A mátrix az erős gépes
> defaultra vonatkozik; a 3b-nél a magyar kimenet minősége gyengébb,
> a latency alacsonyabb.

| Képesség | Ollama (`qwen3-coder:30b`) | Anthropic Claude | OpenAI |
|---|---|---|---|
| Magyar nyelvű kimenet | jó | kiváló | jó |
| Strict JSON mode | promptengineering | natív | natív |
| Tool use | nincs (prompt-engineering) | natív | natív |
| Embedding modell | igen (`nomic-embed-text`) | nincs külön | `text-embedding-3-*` |
| Költség | 0 (lokális) | token-alapú | token-alapú |
| Latency (LAN, 4000 token in) | 5-15 s | 1-3 s | 1-3 s |
| Privacy-compliant `LocalOnly`-ben | igen | nem | nem |

A pipeline-nak ezt a mátrixot az `IAiProvider.Capabilities` flag-ekkel
látja: amennyiben a kiválasztott provider nem támogat „strict JSON mode"-ot,
az alkalmazás extra parse + retry réteget használ.

### 8.1 Ollama inference-paraméterek (F1, 06-ai-minoseg-vegrehajtasi-terv)

Az `OllamaHttpClient` minden `/api/chat` hívása explicit inference-opciókat
küld — korábban egyik sem ment ki, ami az Ollama csendes 2048-as `num_ctx`
default-jára hagyatkozott (egy tipikus 12k karakteres kinyert dokumentum kb.
felét némán levágva, mielőtt a modell látná).

- `OllamaOptions.Defaults` (`OllamaInferenceOptions`): `NumCtx=8192`,
  `Temperature=0.1`, `KeepAlive="30m"`, `JsonMode=true` (`Seed` alapból
  `null` — eval-futásokhoz állítható fixre, lásd F2).
- `OllamaOptions.Tasks[normalizedPromptId]`: opcionális per-feladat
  felülbírálás. A kulcs a `AiPrompt.PromptId` normalizált alakja
  (`OllamaInferenceOptions.NormalizePromptId`: `"extract-deadlines.v1.txt"`
  → `"extract-deadlines"` — verzió és kiterjesztés nélkül, hogy egy
  prompt-verzióváltás ne törje néma csendben a felülbírálást).
  `OllamaAiProvider.CompleteAsync` old fel: ismert kulcs → `Tasks[...]`,
  egyébként → `Defaults`.
- Config: `Ai__Ollama__Defaults__NumCtx` stb. (lásd `appsettings.json` és
  `docker-compose.yml`); `docker-compose.rpi.yml` felülírja
  `Ai__Ollama__Defaults__NumCtx=4096`-ra (memóriakorlát miatt).
- `format:"json"` csak `JsonMode=true` esetén megy ki — ez minden jelenlegi
  feladatra igaz (a Q&A válasza is JSON), de a mechanizmus task-szintű
  kikapcsolást is megenged, ha egy jövőbeli feladat szabad szöveget várna.

---

## 9. Tesztelési stratégia

### 9.1 Golden samples és eval-harness

Két külön szint van, tudatosan elválasztva (06-ai-minoseg-vegrehajtasi-terv
F2, ADR-0014):

- **`PipelineGoldenTests`** (`tests/FamilyOs.Infrastructure.Tests/Pipeline/`)
  — kódba ágyazott stub-provider válaszokkal fut, a determinisztikus
  viselkedést teszteli (sémakonformitás, idempotencia, dedup), NEM valós
  modell-minőséget.
- **`FamilyOs.Eval`** (`tests/FamilyOs.Eval`, `make eval` / `dotnet test
  tests/FamilyOs.Eval --filter "Category=Eval"`) — a `eval/` mappa golden
  készletén (`datasets/documents`, `datasets/emails`, `datasets/questions.jsonl`,
  `datasets/intents.jsonl`, `expected/`) VALÓS, élő Ollama-hívással futtatja
  a teljes pipeline-t, és metrikákat ír az `eval/results/*.json` fájlokba
  (classify accuracy, deadline precision/recall/F1, summarize keyword
  coverage, email High-recall, intent accuracy, retrieval recall@10, QA
  groundedness/factCoverage). **Mérőeszköz, nem bukó kapu** — lásd
  ADR-0014 és `eval/thresholds.json`.

### 9.2 End-to-end smoke

Egy `@e2e-pipeline` címkés Playwright + xUnit kombóteszt feltölt egy
mintadokumentumot, vár a `Document.processing_status = Done`-ra, és
ellenőrzi a generált entitásokat (DocumentSummary, DocumentChunk count,
Deadline + Task suggestion). Lokális Ollama-val fut, csak nightly CI-ben.

### 9.3 Promptregresszió

A `Prompts/` mappa minden prompt template-ének van verziója
(`prompt_version`). Új verzió bevezetésekor újrafut a teljes
`FamilyOs.Eval` harness (9.1) az `eval/` golden készleten, és a
baseline vs. új eredmény `eval/results/*.json` fájljait emberi reviewer
hasonlítja össze — bukó küszöb szándékosan nincs (ADR-0014).

---

## 10. Korlátok és későbbi bővítések

- **Long context** — `num_ctx=8192` (F1); summarize 12 000 char/prompt felett
  map-reduce (3.5); classify/deadline/task-kinyerés head(8000)+tail(4000)
  ablakot használ, nem flat vágást (F3/F4, 3.4/3.6/3.7). Ennél hosszabb,
  egyben feldolgozandó dokumentumokhoz további map-reduce bővítés
  szükséges — jövőbeli feladat.
- **Multi-modal** — kép → text-aware OCR-en túl nem értelmezünk
  fotótartalmat (pl. autó kárfotók). Későbbi képi modell-bővítés.
- **Streaming response a Q&A-ban** — MVP-ben szinkron, batch-válasz.
  Streaming SSE-vel későbbi enhancement.
- **Fine-tuning** — nem cél; minden javítás prompt-engineering-gel.
- **Aktív AI-akciók** — pl. „Az AI maga indítsa el a renewal folyamatot
  a biztosítónál" — szándékosan **kizárva**, agent autonómia nem cél
  családi adatokon.

---

## 11. Tool-calling — természetes nyelvű parancsok

> Bevezetve: CR260710-07 (ai_features.md §4.4). Végrehajtási modell:
> [ADR-0011](decisions/ADR-0011-tool-calling-vegrehajtasi-modell.md).
> Ez a szakasz a párhuzamos backend/frontend agentek **szerződése** —
> teljes és normatív. API-oldal: [api-design.md §16.3](api-design.md).

**Alapelv (nem gyengíthető):** az LLM kimenete kizárólag egy tool-hívási
*javaslat*. Végrehajtás csak a felhasználó explicit megerősítése után, egy
whitelistelt tool-on keresztül, kontrollált paraméterekkel történhet. Az LLM
soha nem futtat SQL-t vagy tetszőleges műveletet. Minden végrehajtás
auditált (ADR-0011 D4).

### 11.1 `ITool` interfész (Application-abstrakció)

Namespace: `FamilyOs.Application.Abstractions.Ai`. Minden tool egy DI-service,
amely a szükséges üzleti belépési pontokat konstruktoron kapja
(`ISender`, `IFamilyOsDbContext`, `IFamilyOsAuthorizationService`) — a tool
**nem** ír közvetlenül DbContexttel adatot, csak MediatR command-okon át.

```csharp
public interface ITool
{
    // Stabil, whitelistelt azonosító; ez megy a promptba és a tokenbe.
    string Name { get; }               // pl. "create_reminder"
    // Magyar leírás a prompt tool-katalógusához.
    string Description { get; }
    // JSON Schema (draft 2020-12) a nyers LLM-argumentumokra.
    JsonElement JsonSchema { get; }

    // 1. fázis (search/Command idő): validál + feloldja a neveket/relatív
    //    dátumokat konkrét ID-kre és UTC időpontokra. NEM ír adatot.
    Task<ToolResolution> ResolveAsync(
        JsonElement rawArguments, ToolExecutionContext ctx, CancellationToken ct);

    // 2. fázis (confirm idő): a feloldott argumentumokból MediatR command(oka)t
    //    épít és ISender.Send-del végrehajtja. Itt történik minden írás.
    Task<ToolResult> ExecuteAsync(
        JsonElement resolvedArguments, ToolExecutionContext ctx, CancellationToken ct);
}

// A hívó user pillanatképe (ICurrentUserAccessor-ból); a tool ebből veszi
// a TargetUserAccountId/CreatedBy defaultokat és a relatív dátumok bázisát.
public sealed record ToolExecutionContext(
    Guid UserAccountId, Guid? FamilyMemberId, string Role,
    DateTime NowUtc, string TimeZoneId);

public sealed record ToolResolution(
    bool Ok,
    JsonElement ResolvedArguments, // konkrét ID-k + abszolút UTC-k
    string Summary,                // magyar, emberi megerősítő szöveg
    IReadOnlyList<ToolParamDisplay> Display, // címke/érték párok a kártyához
    IReadOnlyList<string> Warnings,
    string? Error);               // ha !Ok, magyar hibaüzenet

public sealed record ToolParamDisplay(string Label, string Value);

public sealed record ToolResult(
    string ResultType,            // pl. "Reminder"
    Guid ResultId,
    string Summary);              // magyar visszaigazolás

public interface IToolRegistry
{
    IReadOnlyList<ITool> All { get; }           // csak a regisztrált whitelist
    bool TryGet(string name, out ITool tool);
}
```

`IAiProvider`-t (a strict-JSON, egyszeri javaslatot adó write-flow-hoz)
**nem** bővítjük tool-use-szal — ez a döntés változatlan, ld. §11.3. Az
Ollama natív tool-use támogatását (`tools` paraméter a `/api/chat`-ben)
a 07-llm-melyebb-integracio C1 kártya AZÓTA kihasználja, de KIZÁRÓLAG a
read-only "kutató asszisztens" (§11.4) agent-loopjában — a §8-as
állítás ("nincs natív tool-use") ezért elavult, lásd a frissített §8-at.
A write-flow tudatosan MARAD a szigorú-JSON prompt-mintán (§11.3):
natív tool-use bevezetése ide új kockázatot vinne be a
confirm-tokenes végrehajtási modellbe (ADR-0011) minden előny nélkül,
hiszen a write-flow-nak már ma is van egy jól bevált, tesztelt
mechanizmusa. A tool-katalógus összeállítása és a szigorú-JSON parse a
`ToolCallPlanner` (Application) szolgáltatásba kerül, amely a meglévő
`IAiProvider.CompleteAsync`-et hívja.

**Végrehajtási sorrend:**
1. `POST /api/v1/search` (Command mód) → `ToolCallPlanner` → LLM → parse →
   `ResolveAsync` → aláírt `proposalToken` (ADR-0011 D1) a válaszban.
2. UI megerősítő kártya → `POST /api/v1/tool-calls/confirm` → token
   validálás → `ExecuteAsync` → az érintett MediatR command(ok) futnak
   (`AuditBehavior` auto-naplóz) + a `ToolCall` explicit `Approve` audit.

### 11.2 Whitelistelt tool-ok — nyers LLM-argumentum sémák

Az LLM ezeket a **szemantikus** (nevekkel/relatív dátumokkal megadott)
argumentumokat adja; a `ResolveAsync` fordítja ID-kre. A mögöttes MediatR
command minden esetben létező (kivéve `add_tag`, lásd ADR-0011 D3).

**`create_reminder`** → `CreateReminderCommand` (garancia esetén
`CreateDeadlineCommand` + `CreateReminderCommand` lánc, ADR-0011 D2):

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "type": "object",
  "additionalProperties": false,
  "required": ["anchorType", "anchorRef", "offsetDays"],
  "properties": {
    "anchorType": { "enum": ["task", "deadline", "warranty"] },
    "anchorRef":  { "type": "string", "minLength": 2, "maxLength": 200,
                    "description": "A feladat/határidő címe vagy a termék neve." },
    "offsetDays": { "type": "integer", "minimum": 0, "maximum": 365,
                    "description": "Ennyi nappal a horgony dátuma ELŐTT; 0 = aznap." },
    "channel":    { "enum": ["inApp", "email"], "default": "inApp" },
    "recurrence": { "type": ["string", "null"], "default": null,
                    "description": "RRULE, általában null." }
  }
}
```
Resolve: `anchorType=warranty` → `Warranty` feloldás `anchorRef` (ProductName)
alapján a user által látható dokumentumokból; `TriggerUtc =
WarrantyEndDate - offsetDays` (a user TZ-jében 09:00-ra normalizálva, majd
UTC-re). `TargetUserAccountId = ctx.UserAccountId`,
`CreatedByUserId = ctx.UserAccountId`. Task/Deadline horgony esetén a
`ResolvedArguments` a konkrét `TaskId`/`DeadlineId`-t tartalmazza;
warranty esetén a `SourceDocumentId`-t, `WarrantyEndDate`-et és a
számolt `DueDateUtc`-t (a szintetizált Deadline-hoz).

**`assign_document`** → `PatchDocumentCommand`:

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "type": "object",
  "additionalProperties": false,
  "required": ["documentRef", "familyMemberRef"],
  "properties": {
    "documentRef":     { "type": "string", "minLength": 2, "maxLength": 200 },
    "familyMemberRef": { "type": "string", "minLength": 1, "maxLength": 100 }
  }
}
```
Resolve → `DocumentId` + `RelatedFamilyMemberId`. A `RowVersion`-t **nem**
tesszük a tokenbe: az `ExecuteAsync` a végrehajtás pillanatában olvassa ki
az aktuális `RowVersion`-t, hogy elkerülje a hamis optimistic-concurrency
hibát. Command: `PatchDocumentCommand(DocumentId, Title: null,
DocumentDate: null, RelatedFamilyMemberId, IsPrivate: null, RowVersion)`.

**`add_tag`** → `AddDocumentTagCommand(Guid DocumentId, Guid TagId)` (új, D3):

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "type": "object",
  "additionalProperties": false,
  "required": ["documentRef", "tagName"],
  "properties": {
    "documentRef": { "type": "string", "minLength": 2, "maxLength": 200 },
    "tagName":     { "type": "string", "minLength": 1, "maxLength": 60 }
  }
}
```
Resolve → `DocumentId` + `TagId` (case-insensitive létező tag). Ha a tag nem
létezik → `Ok=false`, magyar figyelmeztetés; MVP-ben az LLM nem hoz létre új
tag-et.

**Egyértelműsítés:** ha egy `*Ref` több entitásra illik (pl. két „biztosítás"
nevű dokumentum) vagy egyre sem, a `ResolveAsync` `Ok=false`-t ad a
`Warnings`-ba tett magyarázattal — a resolve **soha nem tippel**.

### 11.3 Ollama szigorú-JSON tool-hívási protokoll

Az Ollamának nincs natív tool-use (§8), ezért prompt-engineering. A
`ToolCallPlanner` egy rendszer-promptot állít össze, amely tartalmazza a
whitelist minden tool-ját (`Name` + `Description` + `JsonSchema`), majd a
felhasználói üzenetet. A modelltől **pontosan egy** JSON-objektumot várunk,
minden más szöveg nélkül:

```json
{
  "action": "tool_call",
  "tool": "create_reminder",
  "arguments": { "anchorType": "warranty", "anchorRef": "mosógép",
                 "offsetDays": 3, "channel": "inApp" },
  "userConfirmationText": "Létrehozzak egy emlékeztetőt a mosógép garanciájának lejárta előtt 3 nappal?"
}
```
Ha nincs illeszkedő szándék:
```json
{ "action": "none", "reason": "A kérés kérdés, nem utasítás." }
```

**Robusztus parse (normatív lépések):**
1. Az első kiegyensúlyozott `{...}` blokk kinyerése a kimenetből (a modell
   néha bevezető szöveget ír); `System.Text.Json` parse.
2. `action ∈ {tool_call, none}`. `none` → visszaesés a normál Q&A/keresésre
   (a Command mód ilyenkor a Q&A-választ adja vissza, tool-javaslat nélkül).
3. `tool_call` esetén: `tool ∈ IToolRegistry` (különben elutasítás), majd
   `arguments` validálása a tool `JsonSchema`-ja ellen (kötelező mezők,
   típusok, `additionalProperties:false`, enum-ok, min/max).
4. Hiba (nem-JSON, ismeretlen tool, séma-sértés) esetén **egyszeri** retry
   korrekciós prompttal ("Válaszolj KIZÁRÓLAG a fenti sémának megfelelő
   érvényes JSON-nal, magyarázat nélkül."). Második hiba → **nincs
   végrehajtás**, a felhasználó udvarias magyar üzenetet kap ("Nem
   sikerült értelmeznem ezt utasításként..."), és `AuditAction.AiCall`
   nyom készül `success=false` details-szel.
5. Sikeres parse után a `ResolveAsync` fut; ha `Ok=false`, a válasz a
   `Warnings`/`Error`-t közli, javaslat nélkül. Ha `Ok=true`, elkészül a
   `toolCallProposal` (aláírt token + display), lásd api-design §16.3.

A modell hőmérséklete alacsony (0–0.2) a determinisztikusabb JSON-ért. Az
erős gépes default `qwen3-coder:30b` jobb JSON-hűséget ad, mint a gyenge
gépes `llama3.2:3b` (§8, ADR-0006 v2 — a `gpt-oss:20b` jelölt mérve, de
elvetve); a Command mód gyenge hardveren opcionálisan letiltható
(`FEATURE_NL_COMMANDS=false`).

### 11.4 Read-only tool-tér — "kutató asszisztens" (07-llm-melyebb-integracio C1)

> **KÉT KÜLÖN TOOL-TÉR.** A §11.1–11.3 write-flow-ja (`ITool`/`IToolRegistry`,
> confirm-token, ADR-0011) és az itt leírt read-only agent-loop
> (`IReadOnlyTool`/`IReadOnlyToolRegistry`) STRUKTURÁLISAN elkülönített
> DI-terek: egyik regisztrációs lista sem tartalmazza a másik
> tool-típusát. A write-confirm végpont (`/tool-calls/confirm`) kizárólag
> `IToolRegistry`-t lát; az agent-loop kizárólag `IReadOnlyToolRegistry`-t.
> Egy read-only tool DEFINÍCIÓ SZERINT nem hívhat írási commandot — nincs
> `ISender`-je, nincs `ResolveAsync`/`ExecuteAsync` két-fázisú írási
> mintája, csak egyetlen `ExecuteAsync`, ami mindig azonnal, megerősítés
> nélkül lefut (nincs mit megerősíteni, mert nem ír).

```csharp
public interface IReadOnlyTool
{
    string Name { get; }
    string Description { get; }
    JsonElement JsonSchema { get; }
    // Azonnal fut — nincs confirm-lépés, mert soha nem ír.
    Task<ReadOnlyToolResult> ExecuteAsync(
        JsonElement arguments, ToolExecutionContext ctx, CancellationToken ct);
}

public sealed record ReadOnlyToolResult(
    bool Ok, string ResultJson, IReadOnlyList<string> SourceIds, string? Error = null);
```

**Whitelistelt read-only tool-ok** (mind meglévő, RBAC-szűrt lekérdezésre épül):

| Tool | Mögötte | RBAC |
|---|---|---|
| `search_documents(query)` | `HybridSearchHandler` (meglévő FTS+szemantikus+RRF) | a handler saját role/familyMemberId-alapú SQL-je |
| `get_document_summary(documentId)` | `document_summary` tábla | `CanReadDocument` a lekérdezés ELŐTT |
| `list_deadlines(from?, to?, familyMemberRef?)` | `Deadlines` tábla, közvetlen `IFamilyOsDbContext`-lekérdezés | `CanReadDeadline` minden sorra |
| `list_tasks(status?, familyMemberRef?)` | `Tasks` tábla, közvetlen `IFamilyOsDbContext`-lekérdezés | `CanReadTask` minden sorra |
| `aggregate_financial(kind?, from?, to?)` | `AggregateSearchHandler` (meglévő determinisztikus SQL-összegzés) | a handler saját `IsPrivate`/`CreatedByUserAccountId` szűrése |

**FONTOS eltérés a `ListDeadlinesQueryHandler`/`ListTasksQueryHandler`-től:**
a `list_deadlines`/`list_tasks` tool-ok NEM ezeket a meglévő MediatR
query-ket hívják, mert azok RBAC-ja gyengébb (`!IsPrivate || own`, Adult-
mintájú), és NEM implementálja a Child-szerepkör családtag-szűkítését,
amit `IFamilyOsAuthorizationService.CanReadDeadline`/`CanReadTask` (és a
`CreateReminderTool` már meglévő mintája) helyesen kezel. A tool-ok ezért
közvetlenül `IFamilyOsDbContext`-et lekérdeznek, majd a teljes eredményt
`CanReadX`-szel szűrik — ugyanaz a minta, mint az írási tool-ok
resolve-lépésében.

**Natív Ollama tool-use** (`OllamaHttpClient.PostChatWithToolsAsync`):
a `tools` paraméter a `/api/chat` kérésben minden read-only tool
nevét/leírását/JSON-sémáját tartalmazza; a modell válasza (`message.
tool_calls`) egy vagy több `{function:{name, arguments}}` hívást
tartalmazhat — az `arguments` már parse-olt JSON objektumként érkezik
(nem string-kódolva, mint OpenAI-nál). **NEM ugyanaz a mechanizmus**,
mint a §11.3 write-flow strict-JSON promptja — lásd a §11 elején lévő
frissített megjegyzést, hogy miért marad a write-flow a régi mintán.

**Agent-loop** (`OllamaReadOnlyAgent`, `IReadOnlyAgentService`):
1. Rendszer-prompt (a tool-katalógussal, `ctx.NowUtc`/`TimeZoneId`-vel a
   relatív dátumok normalizálásához — ugyanaz a minta, mint a §11.1
   `ToolExecutionContext`-nél) + a felhasználói kérdés.
2. Ciklus, legfeljebb `Ai:Agent:MaxToolRounds` (alap 5) körig: ha a modell
   `tool_calls`-t ad, minden hívást végrehajt (`IReadOnlyToolRegistry.
   TryGet` + `ExecuteAsync`), a `ToolExecutionContext`-et VÁLTOZATLANUL
   továbbadva (a hívó user RBAC-kontextusa — Child-dal a tool sem lát
   többet), majd `role:"tool"` üzenetként visszaadja az eredményt a
   modellnek. Minden tool-hívás (siker és hiba egyaránt) `AuditAction.
   AiCall` bejegyzést kap (invariáns #5).
3. Ha a modell szöveges választ ad `tool_calls` nélkül, a ciklus lezárul;
   a válasz forrás-ID-i a teljes kör alatt összegyűjtött
   `ReadOnlyToolResult.SourceIds` uniója (a RAG-Q&A `HallucinationGuard`-
   jának legközelebbi megfelelője, mivel itt nincs egyetlen strukturált
   JSON-válasz, amit validálni lehetne).
4. Ha a körlimit elfogy anélkül, hogy a modell szöveges választ adna, a
   felhasználó egy udvarias magyar üzenetet kap ("túl sok lépés kellene").
   **A körlimit feloldása TILOS** (költségplafon).

**Bekötés:** új, KIZÁRÓLAG explicit opt-in `SearchMode.Agent` érték (SOHA
nem `Auto`-ból klasszifikálva — a kártya "bekötés a Qa/Command útba"
megfogalmazását itt egy külön módként valósítottuk meg, mert egy
heurisztika, ami CSENDBEN eldönti "ehhez a kérdéshez az 5x drágább
agent-loop kell", önmagában egy kockázatos, mérés nélküli döntés lenne —
lásd backlog.md a részletes indoklásért). Ugyanaz az `ai` rate-limit
policy vonatkozik rá, mint a Qa/Command módra.
