---
name: playwright-qa
description: Playwright E2E tesztelési szabványok. Használd minden E2E teszt írásakor, futtatásakor és bug-riport készítésekor.
---
# Playwright szabványok
- Tesztek a követelményből indulnak: 1 acceptance criterion = legalább 1 teszt
- Page Object Model: e2e/pages/*.page.ts; szelektor: getByTestId / getByRole — CSS-szelektor tilos
- Fixture-ök: bejelentkezett user, seedelt adat API-n keresztül (UI-n keresztüli setup tilos)
- `await expect(...)` web-first assertionök; fix sleep tilos
- Futtatás: docker-compose stack ellen, `PW_BASE_URL` env-ből; CI-ben headless, 2 retry, trace on-first-retry
- Bug-riport sablon (docs/bugs/BUG-<n>.md): lépések, elvárt, kapott, trace/screenshot útvonal, súlyosság
- Smoke suite (@smoke tag): a 3-5 legfontosabb flow, minden merge-nél fut
