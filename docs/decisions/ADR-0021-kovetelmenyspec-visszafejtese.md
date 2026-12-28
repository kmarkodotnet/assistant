# ADR-0021 — Követelményspecifikáció visszafejtése meglévő dokumentumokból

- Státusz: Elfogadva
- Dátum: 2026-12-28
- Kapcsolódó: [`docs/requirements/family-os-mvp.md`](../requirements/family-os-mvp.md), Codex review 5. finding (MEDIUM)

## Kontextus

A `CLAUDE.md` szerint a gyár bemenete a `docs/requirements/*.md` jóváhagyott
követelményspecifikáció, de ilyen könyvtár nem létezett: a fejlesztés
közvetlenül a `docs/product-vision.md`, `docs/mvp-backlog.md`, a domain-modell
és az ADR-ek alapján folyt.

## Döntés

A követelményspecifikáció **visszafejtve** készült el a meglévő
tervdokumentumokból, az ADR-ekből és a megvalósult kódból (endpointok, E2E
specek); a jóváhagyásig **DRAFT** státuszban marad, és a gyártás addig is a
backlogot követi.

## Következmények

Minden új feature-nek **REQ-id-t** kell kapnia a specifikációban, mielőtt
BUILD fázisba kerül; a spec `DRAFT → Elfogadva` átállítása kizárólag emberi
döntés, agent nem módosíthatja.
