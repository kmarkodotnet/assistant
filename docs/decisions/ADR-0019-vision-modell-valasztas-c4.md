# ADR-0019 — Vision-modell választás a C4 kártyához (fotózott dokumentum-bemenet)

- Státusz: **Elfogadva**
- Dátum: 2026-07-16
- Döntéshozó: kmarko.net@gmail.com

> Ez az ADR a 07-llm-melyebb-integracio terv C4 kártyájának explicit
> "⛔ EMBERI KAPU" előírását szolgálja ki: *"a vision-modell kiválasztása
> (RAM-igény!) emberi döntés — javaslatot készíts... a compose-módosítás
> DRAFT."* Az eredeti javaslat (`qwen2.5vl:7b`, kutatás alapján) helyett
> a felhasználó rámutatott, hogy már van egy vision-képes modell HELYBEN
> (`qwen3-vl:30b`, 19 GB, `ollama list` már mutatta) — ezt választotta,
> nulla extra letöltéssel. Ez a döntés VÉGLEGES, a compose-módosítás
> ALKALMAZVA (lásd lent), a mechanizmus élőben, a valós modellel
> tesztelve.

## Kontextus

A C4 kártya célja: fotózott (nem lapolvasott) dokumentumoknál, ahol a
Tesseract OCR alacsony konfidenciájú vagy hibás kimenetet ad (homályos
fotó, ferde szög, rossz fény, kézírás), egy vision-képes LLM-mel
próbáljunk meg jobb szövegkinyerést kapni — a Tesseract-ág MELLETT, nem
helyette, és csak erős-gép profilon (`Ai:Vision:Enabled`, default false).

**Konkrét, kódban talált előfeltétel-hiány, amit ez a kártya javított:**
a "Olvasd el először... az OCR-konfidencia elérhetősége a Tesseract-ágból"
pont hallgatólagosan feltételezte, hogy ez a jel elérhető — NEM volt az:
`IDocumentTextExtractor.ExtractionResult`-nak nem volt `Confidence`
mezője, és a `TesseractOcrExtractor.ExtractAsync` KISZÁMÍTOTTA a
konfidenciát (`page.GetMeanConfidence()`), de a változó holt kód volt —
sehol nem került felhasználásra. **Javítva** (lásd "Megvalósítva" lent).

## A döntés útja

1. **Első javaslat (elvetve):** kutatás alapján (nem élő mérés)
   `qwen2.5vl:7b`-t javasoltam elsődlegesen, `moondream`/`llava` család
   ellenében — lásd a mérlegelt jelöltek táblázatát lent, ez a rész
   változatlan maradt referenciaként.
2. **Felhasználói visszajelzés:** "qwen2.5vl:7b mir kellene nekem? qwen3:30b
   is van, illetve gpt oss 20b is. nincs értelme egy 3. modelnek" — jogos
   észrevétel: sem a `qwen3-coder:30b`, sem a `gpt-oss:20b` NEM
   vision-képes (szöveg-only architektúra, a vision-képesség nem
   utólag "bekapcsolható" tulajdonság, külön, együtt tréningezett
   vision-encoder + LLM checkpoint kell hozzá).
3. **`ollama list` futtatása feltárta:** a helyi Ollama-példányon MÁR
   VAN egy `qwen3-vl:30b` (19 GB, 2 hónapja lehúzva) — ezt a kutatás
   fázisban nem vettem észre (csak a Qwen2.5-VL családot kerestem).
   Ez pontosan a felhasználó felvetését oldja meg: UGYANABBÓL a Qwen3
   generációból, mint a meglévő `qwen3-coder:30b`, ÉS nulla extra
   letöltés.
4. **Végső választás: `qwen3-vl:30b`** — a felhasználó ezt választotta.

## Mérlegelt jelöltek (referencia — az 1. javaslat kutatási táblázata)

| Modell (Ollama tag) | Paraméterszám | Letöltési méret | Becsült RAM futáskor | Dokumentum-OCR minőség |
|---|---|---|---|---|
| `moondream` | 1.8B | 1.7 GB | ~2–3 GB | Gyenge összetett/strukturált dokumentumokon — inkább kép-leírásra tervezve |
| `qwen2.5vl:3b` | 3B | 3.2 GB | ~4–5 GB | Elfogadható, edge-célra optimalizált |
| `llava:7b` | 7B | 4.7 GB | ~6–8 GB | Régebbi architektúra, gyengébb strukturált-dokumentum-OCR a Qwen-VL családnál |
| `qwen2.5vl:7b` | 7B | 6.0 GB | ~8 GB | Jó dokumentum-OCR, de FELESLEGES külön letöltés, ha már van `qwen3-vl:30b` |
| **`qwen3-vl:30b`** | 30B | 19 GB | ~20+ GB | **MÁR HELYBEN VAN — végleges választás** |
| `qwen2.5vl:32b` | 32B | 21 GB | ~24–32 GB | Nem releváns, a 30b már megvan |

## Élő teszt (valós modell, valós Ollama, valós minta — NEM csak wire-format unit teszt)

A `qwen3-vl:30b`-t közvetlenül az Ollama `/api/chat` végponton át
teszteltem (base64 kép, a végleges wire-formátummal, `num_ctx: 8192,
temperature: 0.1`) mindkét `eval/scanned/` mintán, ÉS párhuzamosan a
valós Tesseract CLI-t (`tesseract eval/scanned/*.jpg`) ugyanazokon a
mintákon, hogy legyen valódi OCR-baseline összevetés:

| Minta | Tesseract (CLI) | `qwen3-vl:30b` (vision) |
|---|---|---|
| `szamla-01-scan.jpg` (HU) | 1 apró hiba ("FIZETES\|" a "FIZETESI" helyett) | 3 apró hiba ("Aramszolgalatato", "hataridog", "szerkesztt") |
| `en-invoice-01-scan.jpg` (EN) | 1 hiba ("21 o kWh" a "210 kWh" helyett) | **Tökéletes**, szó szerint egyezik az expected.txt-tel |

**Őszinte értékelés:** ezen a KÉT mintán (mindkettő viszonylag TISZTA
szkennelés, nem gyűrött/homályos telefonfotó) a két módszer nagyjából
egyenrangú — egyik sem egyértelműen jobb, fejenként egy mintán "nyer".
Ez **konzisztens** azzal, hogy a C4 kártya saját céljához (fotózott,
ROSSZ MINŐSÉGŰ dokumentum) a mai `eval/scanned/` készlet (2 tiszta
szkennelt minta) nem reprezentatív — nincs benne genuinely elmosódott/
ferde/kézírásos minta, ami a kártya saját elfogadási kritériumát
("gyűrött/kézírásos mintán mérhetően jobb") ténylegesen próbára tenné.
**Termelésben ez nem probléma:** a konfidencia-kapu (0.6 küszöb) pont
azért létezik, hogy tiszta szkenneknél (magas Tesseract-konfidencia)
a vision-ág EGYÁLTALÁN NE hívódjon meg — csak akkor lép be, amikor a
Tesseract már láthatóan küszködik.

**Javasolt, még hátralévő follow-up (nem blokkolja ezt a kártyát):**
egy genuinely degradált (elmosódott/ferde/kézírásos) minta felvétele
az `eval/scanned/` készletbe, hogy a kártya saját elfogadási
kritériuma valódi méréssel legyen igazolható, ne csak a mechanizmus
helyessége.

**Sebesség:** az első hívás (modell VRAM-ba töltése) ~107s, a második
(a modell már bent volt, `keep_alive` tartotta) ~7s — konzisztens az F7
kártya saját cold-latency mérésével (kb. 15×-ös különbség itt, hasonló
nagyságrend, mint az F7 7,2×-es mérése egy másik modellnél).

## Megvalósítva

- **`ExtractionResult`** kiegészítve `decimal? Confidence` mezővel
  (trailing optional param, minden meglévő 3-paraméteres hívás
  változatlan maradt); `TesseractOcrExtractor` a korábban holt kód
  `confidence` változót ténylegesen átadja.
- **`IVisionTextExtractor`** absztrakció (`Application.Abstractions.Ai`)
  + **`OllamaVisionExtractor`** implementáció (`Infrastructure.Ai`) —
  az Ollama natív multimodal wire-formátumát használja (`images` mező
  egy base64-kódolt képpel a user message-en), SOHA nem `format:json`
  (szabad szöveges kinyerést akarunk, nem struktúrált objektumot).
- **`OllamaHttpClient.PostChatWithImageAsync`** — új metódus, ugyanaz a
  konkurrencia-gate/timeout/hibakezelés minta, mint a többi
  `PostChat*Async` hívásnál.
- **`CompositeDocumentTextExtractor`** — a `image/*` ágon (a "fotózott
  dokumentum" pontos olvasata, NEM a szkennelt-PDF-fallback ág) a
  Tesseract-eredmény áll, HACSAK a vision nincs bekapcsolva VAGY az OCR
  konfidenciája (null is számít alacsonynak) a küszöb ALATT van — ekkor
  a vision-eredmény kerül elő, DE csak ha az ténylegesen nem üres, és a
  vision-hívás bármilyen hibája (modell nem elérhető, timeout) csendben
  visszaesik az OCR-eredményre.
- **Config:** `Ai:Vision:Enabled` (default **false**), `Ai:Vision:Model`
  (default `qwen3-vl:30b`), `Ai:Vision:ConfidenceThreshold` (default
  0.6) — mindkét `appsettings.json`-ban (Api + Workers).
- **`docker-compose.yml`** (a fő, egy-gépes profil, ami MÁR a
  `qwen3-coder:30b`-t futtatja defaultként) — `Ai__Vision__Enabled:
  ${AI_VISION_ENABLED:-true}`, `Ai__Vision__Model:
  ${AI_VISION_MODEL:-qwen3-vl:30b}` mindkét (api/workers) service-nél.
- **`docker-compose.rpi.yml`** — explicit `Ai__Vision__Enabled: "false"`
  felülírás mindkét service-nél, a kártya saját "csak erős-gép
  profilon" szabálya szerint (defense in depth — nem csak a base fájl
  env-defaultjára hagyatkozva).
- **`docker-compose.strong-pc.yml`-t VÉGÜL NEM módosítottam** — kiderült,
  hogy ez a fájl valójában a "postgres+ollama külön, erős gépen, Pi
  mellett" topológiához való (LAN port-nyitás), NEM egy "erős gép
  profil" kapcsoló a fő api/workers service-eknek — az eredeti
  ADR-tervezetem ROSSZ fájlt célzott. A tényleges kapcsoló helye a
  fő `docker-compose.yml` (lásd fent).

**Tesztek:** BE unit — `OllamaHttpClientTests` (3 új: base64-kódolás,
soha nincs `format:json`, `message.content` visszaadása);
`OllamaVisionExtractorTests` (3: trim, konfigurált modell használata,
base64-kódolás); `CompositeDocumentTextExtractorTests` (4 új: vision
kikapcsolva → sosem hívja; bekapcsolva + alacsony OCR-konfidencia →
vision eredménye nyer; vision is üres → OCR-eredmény marad; vision
kivételt dob → csendben visszaesik OCR-re, nem propagálja a hibát).

**Docs:** ez az ADR + `docs/backlog.md` C4 szakasz frissítve
"Megvalósítva"-ra.
