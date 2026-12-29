---
name: postgres-db
description: PostgreSQL séma-, migráció- és teljesítményszabványok. Használd minden séma-módosításnál, migrációnál, indexelésnél, lassú query elemzésénél.
---
# PostgreSQL szabványok
- Nevezés: snake_case, tábla többes szám; PK: `id` (identity vagy uuid v7)
- Minden táblán: created_at/updated_at (timestamptz, UTC); soft delete csak ha a kontrakt kéri
- FK mindig indexszel; kereshető oszlopokra index a tényleges query-k alapján
- Migráció: forward-only, idempotens seed; destruktív lépéshez külön ADR + backup-terv
- Lekérdezés-elemzés: `EXPLAIN (ANALYZE, BUFFERS)`; seq scan nagy táblán = vizsgálandó
- Konkurencia: optimista lock (xmin vagy verzióoszlop) az EF Core-ban
- Lokálisan: docker-compose `postgres:16-alpine`, healthcheck-kel; K8s-ben StatefulSet vagy menedzselt DB
