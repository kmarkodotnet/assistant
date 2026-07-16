# BUG-4 — Túl általános `getByText()` szelektorok strict-mode ütközést okoznak a Határidők és Feladatok teszteknél

> Súlyosság: **Közepes** (nem funkcionális termékhiba, hanem tesztkód-
> defektus: a szelektorok több, egymást átfedő szövegű DOM-elemre illeszkednek,
> emiatt 6 teszt determinisztikusan, minden futáskor elbukik)
> Terület: Tesztek — `frontend/e2e/deadlines/deadlines-flow.spec.ts`,
> `frontend/e2e/tasks/tasks-flow.spec.ts`
> Kapcsolódó oldalak: `frontend/src/app/features/deadlines/deadlines.page.ts`,
> `frontend/src/app/features/tasks/tasks.page.ts`
> Playwright szabvány (`.claude/skills/playwright-qa/SKILL.md`): "szelektor:
> getByTestId / getByRole — CSS-szelektor tilos" — az itt vétett hiba ennek
> rokona: sima `getByText()` string-illesztés helyett `getByTestId`/
> `getByRole(..., {exact:true})`/pontos scope kellett volna.

## Közös gyökérok

A `page.getByText(string)` Playwright-ban **alapértelmezetten kis-nagybetű
érzéketlen, substring-illesztést** végez, és **minden** egyező szövegű DOM
node-ra illeszkedik. Mindkét érintett oldalon (Határidők, Feladatok) ugyanaz
a minta ismétlődik:
1. Egy `<h2>` szekció-fejléc (pl. "Közelgő", "Javasolt"),
2. Egy `<option>` szűrő-legördülőben ugyanazzal a szöveggel (Határidőknél),
3. Egy üres-állapot `<p>` szöveg, ami TARTALMAZZA a fejléc szavát
   (pl. "Nincs közelgő határidő", "Nincs javasolt feladat"),
4. Egy oldalcím/sidebar-link, ami szintén tartalmazza a keresett szót
   (pl. `<h1>Határidők</h1>` + `<a data-testid="sidebar-deadlines">Határidők</a>`
   + "Nincsenek határidők" üres-állapot szöveg).

Emiatt a `getByText('Közelgő')`, `getByText('Új határidő')`,
`getByText('Határidők')`, `getByText('Javasolt')`, `getByText('Új feladat')`,
`getByText('Feladatok')` hívások mindegyike **2-3 elemre** illeszkednek, és
Playwright strict-mode-ban `Error: strict mode violation` hibával elbuknak
— NEM azért, mert az elem hiányzik, hanem mert **túl sok** egyezés van.

Git-blame szerint mind a szűrő-`<select>`, mind a szekció-`<h2>` ugyanabban a
commitban (`0a98013c`, 2026-07-09, "feat: gmail sync, e2e tests, data-testid
fixes") került be — ugyanabban a commitban, mint maga a teszt —, tehát ez
minden jel szerint **sosem futott zölden**, nem mostani regresszió.

## Érintett tesztek és pontos hibaüzenetek

### `deadlines-flow.spec.ts` QA-D1-01 (33. sor) — piros
```
Locator: getByText('Közelgő')
strict mode violation: getByText('Közelgő') resolved to 3 elements:
  1) <option value="upcoming">Közelgő</option> aka getByTestId('deadlines-filter-status')
  2) <h2 ...>…</h2> aka getByRole('heading', { name: 'Közelgő' })
  3) <p ...>Nincs közelgő határidő</p> aka getByText('Nincs közelgő határidő')
```
Reprodukció: `npx playwright test e2e/deadlines/deadlines-flow.spec.ts --grep QA-D1-01`
Evidencia: `frontend/test-results/deadlines-deadlines-flow-H-4e46f-al-betölt-szekciók-láthatók-chromium/error-context.md`

### `deadlines-flow.spec.ts` QA-D1-02 (45. sor) — piros
```
Locator: getByText('Új határidő')
strict mode violation: getByText('Új határidő') resolved to 3 elements:
  1) <button data-testid="deadline-create-btn">+ Új határidő</button>
  2) <p>Kattints az "+ Új határidő" gombra az első határi…</p>
  3) <h3>Új határidő</h3> (a dialog címe)
```
Evidencia: `frontend/test-results/deadlines-deadlines-flow-H-5b62a-nyitja-a-létrehozó-dialogot-chromium/error-context.md`

### `deadlines-flow.spec.ts` QA-D1-03 (59. sor) — piros
```
Locator: getByText('Határidők')
strict mode violation: getByText('Határidők') resolved to 3 elements:
  1) <a data-testid="sidebar-deadlines">Határidők</a>
  2) <h1>Határidők</h1>
  3) <p>Nincsenek határidők</p>
```
Evidencia: `frontend/test-results/deadlines-deadlines-flow-H-88999-g-bezárható-a-Mégse-gombbal-chromium/error-context.md`

### `tasks-flow.spec.ts` QA-T1-01 (33. sor) — piros
```
Locator: getByText('Javasolt')
strict mode violation: getByText('Javasolt') resolved to 2 elements:
  1) <h2>…</h2> aka getByRole('heading', { name: 'Javasolt' })
  2) <p>Nincs javasolt feladat</p>
```
Evidencia: `frontend/test-results/tasks-tasks-flow-Feladatok-3b804-lt-kanban-oszlopok-láthatók-chromium/error-context.md`

### `tasks-flow.spec.ts` QA-T1-02 (46. sor) — piros
```
Locator: getByText('Új feladat')
strict mode violation: getByText('Új feladat') resolved to 3 elements:
  1) <button data-testid="task-create-btn">+ Új feladat</button>
  2) <p>Kattints az "+ Új feladat" gombra az első feladat…</p>
  3) <h3>Új feladat</h3>
```
Evidencia: `frontend/test-results/tasks-tasks-flow-Feladatok-3b43e-nyitja-a-létrehozó-dialogot-chromium/error-context.md`

### `tasks-flow.spec.ts` QA-T1-04 (92. sor) — piros
```
Locator: getByText('Feladatok')
strict mode violation: getByText('Feladatok') resolved to 3 elements:
  1) <a data-testid="sidebar-tasks">Feladatok</a>
  2) <h1>Feladatok</h1>
  3) <p>Nincsenek feladatok</p>
```
Evidencia: `frontend/test-results/tasks-tasks-flow-Feladatok-76c7a-k-cancel-bezárja-a-dialogot-chromium/error-context.md`

## Elvárt viselkedés

A hivatkozott acceptance criteria (szekciófejlécek/dialógcímek/oldalcím
láthatósága) ténylegesen teljesül a UI-ban — csak a teszt-asszertáció
szelektora nem elég specifikus ahhoz, hogy egyértelműen kiválassza a
szándékolt elemet.

## Kapott (tényleges) viselkedés

Mind a 6 teszt `strict mode violation`-nal elbukik, holott a mögöttes UI
helyesen működik (ezt az is alátámasztja, hogy a szomszédos, `data-testid`-
alapú tesztek — pl. QA-D1-04..08, QA-T1-03, QA-T1-05..07 — mind zöldek).

## Javasolt irány (nem implementálva — teszt-karbantartónak)

Cseréljük a kétértelmű `getByText(...)` hívásokat pontos, egyedi
lokátorokra, a projekt saját szabványa szerint (`getByTestId` /
`getByRole(..., { exact: true })` / scope-olt `.locator()`), pl.:
- `getByText('Közelgő')` → `getByRole('heading', { name: 'Közelgő', exact: true })`
- `getByText('Új határidő')` → `getByRole('heading', { name: 'Új határidő', exact: true })`
  (dialógra scope-olva, pl. `dialog.getByRole('heading', ...)`)
- `getByText('Határidők')` (maradás-ellenőrzés) → `getByRole('heading', { level: 1, name: 'Határidők' })`
  vagy egyszerűen a `data-testid="deadline-form-title"` hiányának ellenőrzése
  elegendő, a `page.getByText('Határidők')` sor törölhető is lenne.
Ugyanez a minta alkalmazandó a `tasks-flow.spec.ts`-ben.

## Megjegyzés

Ez a hiba **független** a docker-stack állapotától/staleness-től — a
`frontend/e2e/` csomag teljesen mockolt, a `npm run start` Angular dev
szerveren fut, valós backendet nem érint. A hiba a jelenlegi forráskódban
(`main`-ből `code-review-fix`-be már belekerült állapotban) konzisztensen,
minden futtatáskor reprodukálódik.
