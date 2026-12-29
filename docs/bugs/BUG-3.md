# BUG-3 — Keresés üres állapot szövege eltér a specifikációtól/teszttől: "tartalmaidról" vs. "dokumentumaidról"

> Súlyosság: **Alacsony** (kozmetikai szövegeltérés, funkcionalitást nem érint,
> de determinisztikusan megbuktat 2 E2E tesztet minden futáskor)
> Terület: Frontend — `frontend/src/app/features/search/search.page.ts` (78. sor)
> Teszt: `frontend/e2e/search/search-flow.spec.ts` — **QA-S1-01**, **QA-S1-04**

## Lépések a reprodukcióhoz

1. Mock API-val bejelentkezett admin user (`mockAuth`), `GET /api/v1/search/saved**` üres tömböt ad vissza.
2. Navigálj a `/search` oldalra (üres keresési előzménnyel).
3. Az oldal üres állapotában megjelenő szöveg leolvasása.

Determinisztikusan reprodukálható:
```
cd frontend && npx playwright test e2e/search/search-flow.spec.ts --grep "QA-S1-01|QA-S1-04"
```

## Elvárt viselkedés

A teszt (`search-flow.spec.ts` 42. és 116. sor) — amely a QA-S1-01 acceptance
criteriont ("keresés oldal betölt, üres állapot szöveg látható") ellenőrzi —
azt várja, hogy az üres állapot szövege:
```
Kérdezz bármit a dokumentumaidról
```

## Kapott (tényleges) viselkedés

Az aktuális komponens (`search.page.ts` 78. sor) ezt rendereli:
```html
<p class="text-lg font-medium text-[var(--color-text-muted)]">Kérdezz bármit a tartalmaidról</p>
```
azaz **"tartalmaidról"** (a te "tartalmaidról" — általánosabb megfogalmazás),
nem **"dokumentumaidról"**. A `getByText('Kérdezz bármit a dokumentumaidról')`
emiatt egyetlen elemet sem talál (`Error: element(s) not found`), és mindkét
érintett teszt (QA-S1-01, QA-S1-04) timeoutol.

Git-history alapján a szöveg a `5627d4ed` commitban ("extended search fields",
2026-07-10) változott meg `dokumentumaidról` → `tartalmaidról`-ra — feltehetően
azért, mert a keresés időközben nem csak dokumentumokra, hanem jegyzetekre,
feladatokra, határidőkre, emlékeztetőkre és javaslatokra is kiterjed (ezt az
alatta lévő magyarázó sor is alátámasztja: "Keres dokumentumokban,
feljegyzésekben, feladatokban, határidőkben, emlékeztetőkben és
javaslatokban"). A tesztfájlt azonban ez a commit nem frissítette, így a
teszt és a termék szövege azóta szinkron- talanul fut.

Teljes ARIA-snapshot bizonyíték (Playwright error-context):
`frontend/test-results/search-search-flow-Keresés-d8e74-üres-állapot-szöveg-látható-chromium/error-context.md`
— ebben látszik, hogy a `<p>` ténylegesen "Kérdezz bármit a tartalmaidról"
szöveggel van jelen a DOM-ban, a keresőmező és a submit gomb egyébként
helyesen jelennek meg.

## Javasolt irány (nem implementálva)

Frissíteni kell a tesztet (`search-flow.spec.ts` 42. és 116. sor) az aktuális
"Kérdezz bármit a tartalmaidról" szövegre, VAGY — ha a "dokumentumaidról"
volt a szándékolt, spec szerinti szöveg — vissza kell állítani a komponens
szövegét. Mivel a kísérő magyarázó sor ("Keres dokumentumokban,
feljegyzésekben...") már explicit módon jelzi a kiterjesztett keresési kört,
valószínűbb, hogy a termékszöveg ("tartalmaidról") a szándékos, és a teszt
maradt el a frissítéstől.

## Érintett tesztek

- `frontend/e2e/search/search-flow.spec.ts` QA-S1-01 (39. sor) — piros
- `frontend/e2e/search/search-flow.spec.ts` QA-S1-04 (89. sor) — piros
  (a teszt maga sikeresen végrehajtja a keresést és a history-clear-t is,
  csak az utolsó, üres-állapot-visszatérést ellenőrző asszertáció bukik el
  115-116. sorban)
