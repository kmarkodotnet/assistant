# ADR-0021 — Követelményspecifikáció visszafejtése meglévő dokumentumokból

- Státusz: Elfogadva
- Dátum: 2026-12-28
- Kapcsolódó: [`docs/requirements/family-os-mvp.md`](../requirements/family-os-mvp.md),
  [`docs/requirements/spec-valtozasnaplo.md`](../requirements/spec-valtozasnaplo.md),
  Codex review 5. finding (MEDIUM)

## Kontextus

A `CLAUDE.md` szerint a gyár bemenete a `docs/requirements/*.md` jóváhagyott
követelményspecifikáció, de ilyen könyvtár nem létezett: a fejlesztés
közvetlenül a `docs/product-vision.md`, `docs/mvp-backlog.md`, a domain-modell
és az ADR-ek alapján folyt.

## Döntés

A követelményspecifikáció **visszafejtve** készült el a meglévő
tervdokumentumokból, az ADR-ekből és a megvalósult kódból (endpointok, E2E
specek); a jóváhagyásig **DRAFT** státuszban maradt, és a gyártás addig is a
backlogot követte.

**2026-12-28: a spec v1.0 ELFOGADVA a termékgazda által; a gyártás innentől a
specet követi, a backlog ehhez igazodik.** A jóváhagyó a
`spec-valtozasnaplo.md` „Jóváhagyást igénylő pontok” szakaszának mind a 8
pontját elfogadta; a következmények (NG-07 pontosítása, öt új követelmény, a
REQ-REM-01 horgony-szabályának javítása, két új NFR, mind a 10 OQ lezárása) a
spec v1.0-ban vannak átvezetve.

## Következmények

Minden új feature-nek **REQ-id-t** kell kapnia a specifikációban, mielőtt
BUILD fázisba kerül; a spec státuszának módosítása és a hatókör-bővítés
kizárólag emberi döntés, agent nem módosíthatja.
