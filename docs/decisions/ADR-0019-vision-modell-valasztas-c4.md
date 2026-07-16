# ADR-0019 — Vision-modell választás a C4 kártyához (fotózott dokumentum-bemenet)

- Státusz: **JAVASLAT — emberi jóváhagyásra vár, NEM elfogadva**
- Dátum: 2026-07-16
- Döntéshozó: kmarko.net@gmail.com (a döntés még nem született meg)

> Ez az ADR a 07-llm-melyebb-integracio terv C4 kártyájának explicit
> "⛔ EMBERI KAPU" előírását szolgálja ki: *"a vision-modell kiválasztása
> (RAM-igény!) emberi döntés — javaslatot készíts... a compose-módosítás
> DRAFT."* A dokumentum kutatás alapján (nem élő eval-mérés — lásd
> "Mit NEM csináltam" lent) készült javaslatot rögzít; a tényleges
> modell-letöltés/eval és a compose-módosítás alkalmazása a felhasználó
> jóváhagyására vár.

## Kontextus

A C4 kártya célja: fotózott (nem lapolvasott) dokumentumoknál, ahol a
Tesseract OCR alacsony konfidenciájú vagy hibás kimenetet ad (homályos
fotó, ferde szög, rossz fény, kézírás), egy vision-képes LLM-mel
próbáljunk meg jobb szövegkinyerést kapni — a Tesseract-ág MELLETT, nem
helyette, és csak erős-gép profilon (`Ai:Vision:Enabled`, default false).

**Konkrét, kódban talált előfeltétel-hiány, ami a C4-et megelőzően
mindenképp javítandó lesz** (a kártya "Olvasd el először... az
OCR-konfidencia elérhetősége a Tesseract-ágból" pontja HALLGATÓLAGOSAN
feltételezi, hogy ez a jel már elérhető — a kódban ez NEM igaz):

- `IDocumentTextExtractor.ExtractionResult` mai alakja:
  `(string Text, string ExtractionMethod, string? Language)` —
  **nincs Confidence mező**.
- `TesseractOcrExtractor.ExtractAsync` KISZÁMÍTJA a konfidenciát
  (`var confidence = (decimal)page.GetMeanConfidence();`, 48. sor), DE
  ez a változó utána **sehol nem kerül felhasználásra** — az
  `ExtractionResult`-ba `null` megy a `Language` mezőbe, a `confidence`
  lokális változó holt kód.
- **Következmény:** a C4 "akkor aktiválódik, ha az OCR-konfidencia
  alacsony (küszöb konfigból)" döntése ma nem valósítható meg
  változtatás nélkül — az `ExtractionResult`-ot ki kell egészíteni egy
  `decimal? Confidence` mezővel, és a `TesseractOcrExtractor`-nak
  tényleg át kell adnia a már kiszámított értéket. **Ez egy kis, a
  modellválasztástól FÜGGETLEN, alacsony kockázatú javítás** — nem
  igényel emberi döntést, de a C4 tényleges implementációja előtt
  mindenképp el kell végezni. (Ebben az ADR-ben szándékosan NEM
  javítottam — a felhasználó kifejezetten kutatás+javaslatot kért,
  kód-módosítás nélkül; a fix a C4 kártya tényleges indításakor esedékes.)

## Mérlegelt jelöltek (Ollama-könyvtár, 2026-07-16-i kutatás alapján)

| Modell (Ollama tag) | Paraméterszám | Letöltési méret | Becsült RAM futáskor | Dokumentum-OCR minőség |
|---|---|---|---|---|
| `moondream` | 1.8B | 1.7 GB | ~2–3 GB | Gyenge összetett/strukturált dokumentumokon (számla, táblázat) — inkább kép-leírásra tervezve, nem OCR-re |
| `qwen2.5vl:3b` | 3B | 3.2 GB | ~4–5 GB | Elfogadható, edge-célra optimalizált, de gyengébb, mint a 7b |
| `llava:7b` | 7B | 4.7 GB | ~6–8 GB | Régebbi architektúra — több forrás szerint gyengébb strukturált-dokumentum/OCR-teljesítmény, mint a Qwen2.5-VL család |
| **`qwen2.5vl:7b`** | 7B | 6.0 GB | ~8 GB | **Ebben a súlyosztályban a legjobb dokumentum-OCR (OCRBench, InfoVQA benchmarkok) — kifejezetten számlák/táblázatok/szkennelt dokumentumok kinyerésére ajánlott több független forrás szerint** |
| `qwen2.5vl:32b` | 32B | 21 GB | ~24–32 GB | Legjobb minőség, de a mai `qwen3-coder:30b` chat-modellel EGYÜTT (ha egyszerre töltve) 45+ GB RAM-ot igényelne — az erős-gép profil (16+ GB, ADR-0006) ezt önmagában NEM fedezi |

**Források:**
- [Local Vision Models 2026: LLaVA, Llama 3.2 Vision, Qwen3-VL & Ollama Multimodal Setup](https://www.promptquorum.com/power-local-llm/local-vision-models-llava-ollama-2026)
- [Local AI Vision Tasks (2026): OCR, Invoices & Alt-Text with Open VLMs](https://localaimaster.com/blog/local-ai-vision-tasks)
- [Qwen2.5-VL Technical Report](https://arxiv.org/pdf/2502.13923)
- [Ollama library — qwen2.5vl tags](https://ollama.com/library/qwen2.5vl)
- [Ollama library — moondream](https://ollama.com/library/moondream)
- [Ollama library — llava tags](https://ollama.com/library/llava)

## Javaslat (jóváhagyásra vár)

**Elsődleges javaslat: `qwen2.5vl:7b`**, KÜLÖN modellként, a
`qwen3-coder:30b` (fő chat-modell) MELLETT, a meglévő `OLLAMA_MAX_LOADED_MODELS`-
alapú model-swap mechanizmuson keresztül (ugyanaz a minta, mint az F6
router+QA-modell együttélésnél) — NEM egyidejű, folyamatos RAM-foglalás,
csak akkor töltődik be, amikor egy alacsony-konfidenciájú OCR-eredmény
tényleg trigger-eli.

**Indoklás:**
- A dokumentum-OCR/strukturált-tartalom (számla, táblázat) feladatra
  a kutatás szerint konzisztensen ez a legjobb minőség/RAM arány ebben
  a súlyosztályban — pontosan a C4 use case-e (fotózott számlák, nem
  általános kép-leírás).
- 6 GB lemez / ~8 GB RAM egy erős-gép profilon (16+ GB) elfér, még ha
  időlegesen a chat-modell mellé is töltődik be egy ingesztálási
  művelet idejére.
- A `llava` család a kutatás szerint gyengébb ezen a konkrét feladaton
  (strukturált dokumentum-OCR), a `moondream` pedig kifejezetten NEM
  erre lett tervezve (kép-leírás/captioning, nem szöveg-kinyerés).

**Konzervatívabb alternatíva, ha a +8 GB csúcs-RAM-igény sokall(!)ó
lenne még az erős-gép profilon is: `qwen2.5vl:3b`** (3.2 GB / ~5 GB) —
gyengébb minőség, de kb. fele akkora RAM-lábnyom. A végső választás
ELSŐSORBAN a felhasználó tényleges hardverén (mennyi szabad RAM marad
a `qwen3-coder:30b` mellett) múlik — ezt csak a felhasználó tudja
megmondani, ezért marad emberi döntés.

**Kifejezetten NEM javasolt:** `qwen2.5vl:32b` (túl nagy RAM-igény a
mai chat-modell mellett), `llava` család (gyengébb OCR-eredmény),
`moondream` (rossz illeszkedés a feladatra, bár a legkisebb).

## Draft compose-módosítás (NEM alkalmazva — csak tervezet)

```yaml
# docker-compose.strong-pc.yml — DRAFT, jóváhagyásra vár, NEM aktív
services:
  api:
    environment:
      Ai__Vision__Enabled: "true"          # default false az alap docker-compose.yml-ben
      Ai__Vision__Model: "qwen2.5vl:7b"     # vagy "qwen2.5vl:3b" a konzervatívabb opcióhoz
  workers:
    environment:
      Ai__Vision__Enabled: "true"
      Ai__Vision__Model: "qwen2.5vl:7b"
```

A modellt magát a `scripts/pull-models.sh`-hoz hasonló, de KÜLÖN,
explicit opt-in scriptben kellene húzni (nem az alap telepítési
folyamat része, ahogy a `gpt-oss:20b` sem az — ADR-0006 mintája).

## Mit NEM csináltam (a felhasználó kifejezett kérésére)

- **Nem húztam le semmilyen vision-modellt** a helyi Ollama-példányra.
- **Nem futtattam élő eval-t** az `eval/scanned/` mintakészleten
  (jelenleg 2 minta: `szamla-01-scan.jpg`, `en-invoice-01-scan.jpg`) —
  ez a fenti disk/RAM-becslések, NEM mért OCR-pontosság alapján készült
  javaslat. **A tényleges elfogadás előtt egy élő eval-kör (OCR vs.
  vision vs. hibrid, a kártya saját elfogadási kritériuma szerint)
  még szükséges**, miután a modell kiválasztása megtörtént.
- **Nem módosítottam a `docker-compose.strong-pc.yml`-t** — a fenti
  YAML csak tervezet, nem lett alkalmazva.
- **Nem javítottam az `ExtractionResult`/`TesseractOcrExtractor`
  konfidencia-hiányt** (lásd fent) — ez a C4 tényleges implementációjának
  első lépése lesz, a modellválasztástól függetlenül.

## Következő lépés

Ha a felhasználó jóváhagyja az `qwen2.5vl:7b` (vagy `:3b`) választást:
1. `ExtractionResult` kiegészítése `Confidence` mezővel + a Tesseract-ág
   tényleges átadása (előfeltétel, lásd fent).
2. A választott modell lehúzása egy dedikált, opt-in scripttel.
3. Élő eval `eval/scanned/`-en: OCR-only vs. vision-only vs. hibrid,
   a kártya elfogadási kritériuma szerint ("gyűrött/kézírásos mintán a
   vision-ág mérhetően jobb kinyerést ad").
4. A fenti compose-draft alkalmazása, `Ai:Vision:Enabled` bekötése a
   `CompositeDocumentTextExtractor`-ba (konfidencia-küszöb-kapu).
