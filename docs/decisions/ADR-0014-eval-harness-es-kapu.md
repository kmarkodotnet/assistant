# ADR-0014 — Eval-harness és minőségi kapu az AI-pipeline-hoz

> Státusz: Elfogadva (2026-07-13, kmarko.net@gmail.com)

- Dátum: 2026-07-13
- Döntéshozó: kmarko.net@gmail.com — **elfogadva**. Az eval-harness, a mérési módszer és a
  jelen dokumentum tartalma hivatalos gyakorlattá vált.
- **Ami továbbra sem történt meg és külön jóváhagyást igényelne:** a küszöb-szabály
  `CLAUDE.md`-be emelése (azaz hogy egy jövőbeli AI-PR-hoz kötelezően kelljen friss
  eval-eredmény, és/vagy legyen tényleges bukó küszöb CI-ban). Ez a `CLAUDE.md` NEM lett
  módosítva ezzel az elfogadással — külön, explicit döntés kell hozzá.
- Kapcsolódó: [06-ai-minoseg-vegrehajtasi-terv.md](../fable_review_sonnet_implement/06-ai-minoseg-vegrehajtasi-terv.md)
  F2, [05-ai-minoseg-javitasok.md](../fable_review_sonnet_implement/05-ai-minoseg-javitasok.md) #10,
  ADR-0006

## Kontextus

`PipelineGoldenTests` stub-providerrel fut — determinisztikus, de nem méri a valódi
LLM-kimenet minőségét. ADR-0006 (a modellváltás dokumentuma) explicit megköveteli, hogy
"a golden-sample regressziós készletet a mindenkori default modellel kell futtatni;
modellváltásnál kötelező újrafuttatás" — ez a kötelezettség eddig nem volt betartható,
mert nem létezett valódi (nem-stub) eval-eszköz. Emiatt minden prompt-, modell- vagy
inference-paraméter-változtatás (F1, F4–F8) hatása eddig csak szubjektíven volt
megítélhető.

## Döntés

1. **Eval-készlet** (`eval/datasets/`, `eval/expected/`): szintetikus, magyar nyelvű adatok
   — 20 dokumentum (számla, biztosítás, orvosi, garancia, iskolai levél kategóriákban,
   vegyes dátumformátumokkal), 15 e-mail, 15 QA-pár, 20 intent-eset. **Valós családi adat
   TILOS benne** (security-privacy.md §12).
2. **Runner** (`tests/FamilyOs.Eval/`): önálló xUnit projekt, `[Trait("Category","Eval")]` —
   a `make test`/CI **kizárja**; futtatás kizárólag `make eval`-lel, valós, helyi Ollama
   ellen (`OLLAMA_BASE_URL`, alapértelmezett modell a compose-defaulttal egyezik).
   Reprodukálhatóság: `Seed=42` minden hívásban (F1 kontraktja).
3. **Mért metrikák** (7, a 06-os kártya táblázata szerint): ExtractDeadlines
   (precision/recall/F1, cím-hasonlóság Jaccard ≥ 0.8), Classify (facetType accuracy +
   confusion mátrix), ClassifyEmail (accuracy + High-recall), Summarize (kulcsszó-lefedés
   %), Q&A (groundedness + tényegyezés), IntentClassifier (accuracy — nem LLM-alapú,
   determinisztikus), Retrieval (recall@10).
4. **Kimenet:** `eval/results/<datum>-<git-sha>-<modell>.json`, commitolható trend-adatként.
5. **A jelen kártya (F2) MÉRÉST vezet be, nem KAPUT.** A runner teszt sosem bukik a metrikák
   értékétől — kizárólag attól, hogy lefutott-e és írt-e eredményfájlt. Ez szándékos:
   "Tilos: bukó küszöb beállítása; tesztek írása a számok javítására."

## ⛔ Emberi jóváhagyást igénylő rész — MÉG NYITOTT (ezt a döntéshozó dönti el, NEM az agent)

- **A küszöb-szabály `CLAUDE.md`-be emelése** — azaz hogy egy jövőbeli prompt/modell/
  embedding/inference-paraméter PR-hoz **kötelezően** friss eval-eredmény kelljen, és hogy
  legyen-e tényleges bukó küszöb (pl. "baseline − 5 pontnál nagyobb romlás → PR elutasítva").
  Ez policy-döntés, ami túlmutat egyetlen kártyán — a factory-gyár working szabályait
  módosítaná.

~~Ez az ADR elfogadása (DRAFT → Accepted)~~ — **megtörtént** (2026-07-13, kmarko.net@gmail.com).

Amíg a fenti pont nincs jóváhagyva: a metrikák **nem** válnak semmilyen automatikus kapuvá,
és a `CLAUDE.md` nem módosul — a `eval/` és `tests/FamilyOs.Eval/` továbbra is mérőeszköz,
nem gate.

## Indoklás

- A `qwen3-coder:30b` (compose default, ADR-0006 vitatott pontja) elleni valós F1-teszt
  (`docker-compose.rpi.yml`/`ai-pipeline.md` §8.1 mérése) már önmagában demonstrálta, hogy
  a `num_ctx` egyetlen paraméterének hatása mérés nélkül láthatatlan maradt volna
  (10/10 helyett 3/10 kinyert határidő) — ez indokolja az eval-harness elsőbbségét minden
  további finomhangolás (F4 prompt v2, F5 embedding, F6 modellváltás) előtt.
- A "measurement first" elv (bukó kapu nélkül) azért fontos, mert a jelenlegi baseline
  minőségéről még nincs emberi konszenzus arról, mi számít "elég jónak" — egy elhamarkodott
  küszöb vagy hamis biztonságérzetet adna, vagy szükségtelenül blokkolna jó PR-eket.

## Következmények

- `docs/ai-pipeline.md` §9 (Tesztelési stratégia) bővítendő az eval-harness leírásával —
  **ez a lépés F2-n kívül esik**, külön kártyaként vagy a jóváhagyás után végezhető el.
- F4 (Prompt v2), F5 (Embedding), F6 (Modell-stratégia) — mindegyik "KAPU: F2" — a
  MÉRÉS immár rendelkezésre áll, de a bukó-küszöb policy hiányában a "PR-ben rögzített
  eval-eredmény" egyelőre **dokumentációs elvárás**, nem CI-kényszer.
- A baseline eredményfájl (`eval/results/baseline-*.json`) az első valós mérési pont —
  innentől minden jövőbeli összevetés ehhez viszonyít.
