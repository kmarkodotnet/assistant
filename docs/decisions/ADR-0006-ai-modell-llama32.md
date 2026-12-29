# ADR-0006 — Alapértelmezett lokális AI-modell: llama3.2:3b (MVP) / qwen3-coder:30b (erős gép)

> Státusz: Elfogadva (v2, 2026-07-14, kmarko.net@gmail.com) — a v2
> kiegészítés (lásd lent) a 06-ai-minoseg-vegrehajtasi-terv F6
> kártyájának eval-alapú vizsgálatát és a felhasználó jóváhagyását
> rögzíti: a `qwen3-coder:30b` marad az erős gép defaultja, a
> megvizsgált jelöltek (`gpt-oss:20b`, `qwen3.6:latest`) nem kerülnek
> bevezetésre.

- Státusz: Elfogadva (a megvalósult kód rögzítése) — az eredeti (v1) tartalom
- Dátum: 2026-07-02
- Döntéshozó: kmarko.net@gmail.com (dokumentum-audit nyomán rögzítve)

## Kontextus

A tervező dokumentumok (product-vision, architecture, ai-pipeline,
implementation-plan) végig `gpt-oss:20b`-t rögzítettek alapértelmezett
lokális modellként. A megvalósítás (`OllamaOptions.DefaultModel`) viszont
`llama3.2:3b`-re váltott. A 20b modell ~13–16 GB RAM-ot igényel, ami az
átlagos otthoni PC-n (és a Raspberry Pi célhardveren) nem áll
rendelkezésre; a 3b modell ~3–4 GB-ból elfut.

## Döntés

- **MVP default: `llama3.2:3b`** (Ollama), embedding: `nomic-embed-text`
  (768 dim, változatlan).
- A modell **konfigurálható** (`Ai:Providers:ollama:Model` /
  `Ollama__DefaultModel` env): erős hardveren (16+ GB RAM, GPU) a
  `gpt-oss:20b` ajánlott a jobb magyar minőségért.
- A golden-sample regressziós készletet (ai-pipeline.md 9.1) a mindenkori
  default modellel kell futtatni; modellváltásnál kötelező újrafuttatás.

## Indoklás

- A 4–8 GB RAM-os célhardver (DELIVERY.md előfeltételek, Raspberry Pi
  opció) a 20b modellel nem működne — a telepítési élmény megtörne.
- A 3b modell magyar összefoglaló/kinyerés minősége gyengébb, de a
  strukturált JSON-feladatokra (classify, deadline-extract) elfogadható;
  a Q&A minőségi célt (8/10) erős hardveren a 20b hozza.
- A provider-absztrakció miatt a váltás konfiguráció, nem kód.

## Következmények

- `product-vision.md`, `architecture.md` 5.2, `ai-pipeline.md` 8.,
  `implementation-plan.md`, `DELIVERY.md`, `deploy-raspberry-pi.md`
  egységesen: default `llama3.2:3b`, opció `gpt-oss:20b`.
- A `scripts/pull-models.sh` / DELIVERY-útmutató a default modellt húzza;
  a 20b csak explicit felhasználói döntésre.
- A sikermetrika (Q&A 8/10) kiértékelésekor jelezni kell, melyik
  modellel mérünk; a 3b-vel mért gyengébb eredmény nem bukás, hanem a
  hardver-trade-off dokumentált következménye.

---

## v2 kiegészítés (2026-07-14) — erős gép defaultja: `qwen3-coder:30b` marad

**Kontextus / feltárt drift:** a fejlesztés során a `docker-compose.yml`
(`api` + `workers` service) ténylegesen `qwen3-coder:30b`-t állít be
`Ai__Ollama__DefaultModel`-ként erős gépen — NEM a fenti (v1) `gpt-oss:20b`
ajánlást követi. A `qwen3-coder:30b` egy kifejezetten **kódírásra**
optimalizált modell, amit itt általános célra (dokumentum-összefoglalás,
e-mail-fontosság, szabad szöveges Q&A) is használunk. Ezt a driftet a
06-ai-minoseg-vegrehajtasi-terv F6 kártyája tárta fel, és írta elő a
kötelező eval-alapú felülvizsgálatot cserénél.

**Megvizsgált jelöltek (mindkettő a helyi Ollama-példányon elérhető):**

1. **`gpt-oss:20b`** (ez maga a v1 ADR saját javaslata erős gépre) —
   teljes eval-kör: `eval/results/f6-candidate-gpt-oss-20b-2026-07-14.json`.
   A jelenlegi default eval-eredményéhez (`eval/results/
   f5-task-prefixes-2026-07-14.json`) képest: `classify.accuracy`
   változatlan (0.9); `classifyEmail.accuracy` **0.933 → 0.733**
   (romlás); `summarize.keywordCoverage` 0.75 → 0.692 (enyhe romlás);
   `qa.factCoverage` **0.767 → 0.367** (nagy romlás, de kézi
   utóvizsgálat szerint ennek egy része mérési műtermék: a gpt-oss ISO-
   dátumformátumban válaszol ("2026-08-05"), a jelenlegi modell szöveges
   hónapnévvel ("2026. augusztus 5.") — az eval szigorú szó-egyezése az
   előbbit tévesen "hibás"-nak számolja, bár tényszerűen helyes). A
   sebessége is ~34%-kal lassabb volt (4:52 vs 3:38 a teljes 20-
   dokumentumos eval-készleten). Egy kiegészítő, nem-strukturált teszt
   (mindhárom jelölttel ugyanazt a kreatív írási feladatot — 10 soros
   magyar gyerekmese — elvégeztetve) sem mutatott egyértelmű minőségi
   előnyt a gpt-oss javára: mindkét modell (gpt-oss és a jelenlegi
   qwen3-coder) tartalmazott valódi magyar nyelvtani hibákat (rossz
   esetragozás, hibás igealak), csak más helyeken — egyik sem volt
   nyilvánvalóan jobb.
2. **`qwen3.6:latest`** (a jelenlegi modellel azonos Qwen-családú, de
   NEM kód-specifikus, 36B MoE, "thinking" reasoning modell) — **egyetlen
   teljes eval-kör sem futott le kb. 1 óra 45 perc alatt sem** (a
   jelenlegi default 3:38, a gpt-oss:20b 4:52 alatt végzett) — a futást
   emiatt megszakítottuk. A sebesség önmagában, minőségi mérés nélkül is
   kizáró ok egy háttérben futó dokumentum-feldolgozó rendszernél.

**Döntés:** a `qwen3-coder:30b` marad az erős gép (16+ GB RAM) defaultja.
Egyik megvizsgált alternatíva sem bizonyult mérhetően jobbnak — a
`gpt-oss:20b` a mért task-specifikus feladatokon (e-mail-osztályozás,
összefoglalás) gyengébbnek és lassabbnak bizonyult, a `qwen3.6` pedig
használhatatlanul lassú volt. **A kód-modell általános célú használata
tehát tudatosan megtartott, nem hiba** — az eredeti (v1) ajánlás
(`gpt-oss:20b` erős gépre) ezzel felülíródik: a gyakorlatban jobb
eredményt adó, már éles konfiguráció marad érvényben.

**Következmények (v2):**
- A `docker-compose.yml` NEM változik (a jelenlegi `qwen3-coder:30b`
  beállítás megerősítést kapott, nem kellett módosítani).
- `docs/ai-pipeline.md` §8 (Provider képességmátrix) fejléce frissül:
  a "erős hardveren gpt-oss:20b ajánlott" mondat elavult, lecserélve a
  tényleges default (`qwen3-coder:30b`) megjelölésére.
- A `gpt-oss:20b` és a `qwen3.6:latest` NEM kerül törlésre a helyi
  Ollama-példányról — jövőbeli, más paraméterezésű (pl. `think: false`,
  kisebb NumCtx) újramérésnél még releváns candidate maradhat.
- Az F6-os per-task modell-feloldás (`OllamaInferenceOptions.Model`,
  lásd a kódban) attól függetlenül hasznos marad, hogy a compose-default
  nem változott — egy jövőbeli, csak EGY konkrét feladatra (pl.
  `extract-deadlines`) szánt modellváltás így külön ADR/emberi jóváhagyás
  nélkül, pusztán configból kipróbálható marad, amíg a compose-default
  eval-bizonyíték nélkül nem változik.
