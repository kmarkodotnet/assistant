---
name: angular-frontend
description: Angular (latest) frontend szabványok a factoryban. Mindig használd Angular komponens, service, routing, form vagy teszt írásakor/módosításakor.
---
# Angular szabványok
- Standalone komponensek, NgModule tilos új kódban
- Állapot: signals (+ computed/effect); RxJS csak streamekhez (HTTP, websocket)
- ChangeDetectionStrategy.OnPush mindenhol
- Routing: lazy `loadComponent`/`loadChildren`, feature-mappánként
- API-kliens: az openapi.yaml-ból generálva (openapi-generator typescript-angular)
  vagy típusos service — kézi `any` tilos
- Formok: typed reactive forms; hibaüzenetek központi komponensből
- Struktúra: src/app/features/<feature>/ (components, services, models), src/app/shared/
- E2E-barát: minden interaktív elemre `data-testid="<feature>-<elem>"`
- Stílus: SCSS, design tokenek változókban; komponens-scoped stílus
## Tesztek
Komponenslogika + service unit tesztek; HttpTestingController a HTTP-hez.
## Kész-definíció
`ng build` zöld warning nélkül, unit tesztek zöldek, lint zöld.
