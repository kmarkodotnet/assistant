# API tervezés — Family OS

> Státusz: DRAFT v0.1 · Dátum: 2026-06-26 · Nyelv: magyar (üzenet-szövegek), API: angol path-ek
> Kapcsolódó: [architecture.md](architecture.md), [domain-model.md](domain-model.md),
> [security-privacy.md](security-privacy.md), [frontend-structure.md](frontend-structure.md)

---

## 1. Konvenciók

### 1.1 Stílus

- **REST**, JSON, UTF-8.
- **Verziózás:** path-ban (`/api/v1/...`). Új major verzió kompatibilitást
  törhet; addig csak hozzáadunk (additive change).
- **Erőforrás-orientált path-ek**, többes számban, kisbetűsen,
  kebab-case (`/documents`, `/family-members`).
- **HTTP metódusok hagyományosan:**
  - `GET` — listázás / lekérés (idempotens, oldalsó hatás nélkül).
  - `POST` — létrehozás vagy „nem-CRUD" akció (`/.../approve`).
  - `PUT` — teljes csere (ritka MVP-ben).
  - `PATCH` — részleges módosítás (alapértelmezett MVP-ben).
  - `DELETE` — soft delete (vagy `?hard=true` admin-akció).

### 1.2 Státuszkódok

| Kód | Mikor |
|---|---|
| 200 | OK, GET / PATCH / akció |
| 201 | Created, POST új rekord |
| 202 | Accepted, hosszú futású munka elindítva (sync válasz a queue ID-vel) |
| 204 | No Content, sikeres DELETE |
| 400 | Validation error |
| 401 | Authentikáció hiányzik / lejárt |
| 403 | Tiltva (RBAC / row-level) |
| 404 | Nem található |
| 409 | Konfliktus (RowVersion ütközés, dedup hit) |
| 415 | Nem támogatott MIME |
| 422 | Szemantikai validáció (`due_date < today`) |
| 429 | Rate limit |
| 500 | Belső szerver hiba |
| 503 | AI provider nem elérhető |

### 1.3 Hibák — ProblemDetails (RFC 9457)

Minden hibás válasz `application/problem+json`:

```json
{
  "type":      "https://family-os/errors/validation",
  "title":     "Érvénytelen kérés",
  "status":    400,
  "detail":    "A dokumentum mérete meghaladja az 50 MB-os limitet.",
  "traceId":   "00-1d2c...-01",
  "fieldErrors": {
    "file": ["Túl nagy fájl (max 50 MB)."]
  }
}
```

- `type` URI **kategória** (a backend egységes katalógusa, nem dereferálható).
- `title` rövid kategória-cím (angolul).
- `detail` mindig **magyar** felhasználói üzenet.
- `traceId` minden válaszban (W3C TraceContext).
- `fieldErrors` opcionális, validációs hibákhoz.

### 1.4 Authentikáció és session

- **Cookie alapú**, HttpOnly + Secure + SameSite=Lax (`__Host-family-os-session`).
- Frontend a `GET /api/v1/auth/me`-re hivatkozik az inicializációkor.
- 401-et a frontend `authInterceptor`-ja kezeli (`/login` redirect).
- **Same-origin architektúra miatt CORS-konfiguráció szándékosan nincs** —
  a `web` konténer (nginx) reverse-proxyként szolgálja ki a frontendet ÉS
  az API-t ugyanazon originről (nincs `AddCors`/`UseCors` a kódban). Ha
  valaha külön originre kerül a frontend (pl. natív app, külön domain),
  explicit CORS-allowlist bevezetése kötelező lesz.

### 1.5 Fejlécek

| Header | Irány | Cél |
|---|---|---|
| `Idempotency-Key` | request | hosszú futású / kritikus POST-okra dedup-érvény |
| `traceparent` | request/response | W3C TraceContext |
| `X-Request-Id` | response | backend trace ID (= ProblemDetails `traceId`) |

**Optimista konkurencia — NEM header-alapú.** A tényleges implementáció a
`rowVersion` mezőt a PATCH request **body**-jában várja (pl.
`PatchDocumentRequest.RowVersion`, `PatchFamilyMemberRequest.RowVersion`),
nem `If-Match` header-ben; a válasz sem küld `ETag`-et. Az `If-Match`/`ETag`
header-es forma **nem tervezett** — ha valaha bevezetésre kerül, ez a
szakasz frissítendő.

**Listázás teljes találatszáma — NEM header.** Nincs `X-Total-Count`
response header; a teljes találatszám a body `totalCount` mezőjében utazik
(lásd 1.6 Pagination).

### 1.6 Pagination

Minden lista cursor + page hibrid:

```
GET /api/v1/documents?page=1&pageSize=50&sort=createdUtc:desc
```

Válasz:
```json
{
  "items":     [ ... ],
  "page":      1,
  "pageSize":  50,
  "totalCount": 138,
  "totalPages": 3
}
```

- `pageSize` max 100 (kivétel: audit-log export/lista max 200, lásd 19.1);
  ha túl nagyot kér, 400 + magyar üzenet.
- `sort` formátum `mező:asc|desc`. Több sort vesszővel.
- `cursor`-alapú pagination (a `nextCursor` mező) opcionális, a search
  válaszainál használt.

### 1.7 Szűrés

Egyszerű listázáshoz query-paraméterek (`?topicSlug=jarmu&isPaid=false`).
Komplex szűréshez `POST /api/v1/<resource>/search` testtel.

### 1.8 RBAC jelzése

Minden endpoint-specifikációban kiírjuk:

> **Policy:** `RequireAdmin` | `RequireAdult` | `RequireAuthenticated`
> **Row-level:** rekord-szintű ellenőrzés (`security-privacy.md` 4.3).

### 1.9 Idempotencia

A hosszú futású vagy nem-idempotens kritikus POST-okra (dokumentum-upload,
reprocess, sync — az endpoint-leírás jelzi) a kliens **kötelezően** küld
`Idempotency-Key`-t (GUID). A backend a `(user, key)` → response mappingot
**best-effort, memóriában** őrzi (célérték 24 óra; process-restart üríti —
MVP-vállalás, Postgres-tár v2); duplikált hívás ugyanazt a választ adja
vissza. A tartalmi dedup-ot ettől függetlenül a sha256 (7.1) védi.

### 1.10 OpenAPI

- A backend `/openapi/v1.json` végpontot szolgáltatja (Swashbuckle
  `MapSwagger`), **minden környezetben** (nem csak Development-ben) —
  **`RequireAdmin`**-hoz kötve. Nincs `/openapi/v1.yaml` (csak JSON).
- Az UI (`/swagger`) **Development-only** marad (`UseSwaggerUI`); a UI
  shell maga nem admin-gate-elt, de a JSON-t csak admin-munkamenetből tudja
  lekérni ugyanazon böngésző-cookie-val.
- A frontend `npm run gen:api` (`frontend/package.json`) ebből generálja a
  TS klienst — mivel a JSON admin-gate mögött van, ehhez a hívónak
  (`openapi-generator-cli`) admin-authentikált munkamenetre/cookie-ra van
  szüksége; anonim/CI-futtatás automatikusan nem fog menni külön hitelesítés
  nélkül.

---

## 2. Közös DTO minták

### 2.1 ID-k

UUIDv7 string formátumban (`"01910a0c-...-...."`).

### 2.2 Időbélyegek

ISO 8601 UTC: `"2026-06-26T14:30:00Z"`. Dátum-mezők dátum-csak: `"2026-06-26"`.

### 2.3 Soft-delete

Listák alapból csak nem-törölt rekordokat adnak vissza. `?includeDeleted=true`
admin-only, és ekkor a DTO `deletedUtc` mezőt is tartalmaz.

### 2.4 RowVersion

Minden szerkeszthető rekord DTO-ja tartalmaz `rowVersion: string` (base64).
PATCH-nél kötelezően a request **body** `rowVersion` mezőjében (lásd 1.5 —
nincs header-alapú `If-Match` forma).

### 2.5 Origin és Approval mezők

```json
{
  "origin": "Manual" | "AiSuggested" | "AiApproved" | "ImportedEmail" | "ImportedFile",
  "approvedByUserAccountId": "..." | null,
  "approvedUtc": "..." | null
}
```

---

## 3. Auth

### 3.1 `POST /api/v1/auth/login/google`
**Cél:** Google ID token validáció + session cookie
([ADR-0005](decisions/ADR-0005-auth-flow-id-token.md) — kliens-oldali
GIS flow; login-redirect-URI nincs).
- Body: `{ "idToken": "..." }`
- Válasz 200: `CurrentUserDto`. Set-Cookie: `__Host-family-os-session`.
- Hiba: 401 (érvénytelen token), 403 (email nincs az allowlist-en).
- **Policy:** anonim.

### 3.2 `POST /api/v1/auth/logout`
- Válasz 204. Cookie törlés + revoked session list-be jegyzés.
- **Policy:** `RequireAuthenticated`.

### 3.3 `GET /api/v1/auth/me`
- Válasz 200: `CurrentUserDto { userAccountId, familyMemberId, displayName,
  email, role, preferences }`.
- 401, ha nincs session.
- **Policy:** `RequireAuthenticated`.

---

## 4. System

### 4.1 `GET /api/v1/system/heartbeat`
**Cél:** frontend LAN-detect ping (lásd `frontend-structure.md` 12).
- Válasz 200: `{ "ok": true, "serverTimeUtc": "..." }`. Auth NEM kell.

### 4.2 `GET /api/v1/system/version`
- Válasz 200: `{ "version": "...", "commit": "..." | null }`. A `version` az
  `AssemblyInformationalVersionAttribute`-ból jön; a `commit` az abban a
  `+` jel utáni rész, ha van (különben `null`) — nincs külön `gitSha`/
  `builtUtc` mező.
- **Policy:** `RequireAuthenticated` (bejelentkezett felhasználó, bármely
  szerep — NEM anonim, admin-kapu sem kell).

### 4.3 `GET /healthz/live` és `/healthz/ready`
- Standard ASP.NET Core health endpointok (nem `/api/v1/` alatt).
- `live`: process up. `ready`: DB elérhető (az Ollama csak *degraded*
  jelzés a válaszban, nem buktatja a readiness-t).

---

## 5. Family Members

### 5.1 `GET /api/v1/family-members`
- Lista (lapozás nélkül — kicsi). `?relation=Spouse` szűrés.
- **Policy:** `RequireAuthenticated`. **Row-level:** Child csak a saját és a public rekordot látja (display name, relation), nem a notes / birthDate-et.

### 5.2 `GET /api/v1/family-members/{id}`
- 200 / 404. **Row-level:** mindenki.

### 5.3 `POST /api/v1/family-members`
- Body: `CreateFamilyMemberDto { displayName, fullName?, relation, birthDate? }`.
- 201 + `FamilyMemberDto`.
- **Policy:** `RequireAdmin`.

### 5.4 `PATCH /api/v1/family-members/{id}`
- Body `rowVersion` mező kötelező (lásd 2.4/1.5 — nem header).
- 200 / 409 (conflict).
- **Policy:** `RequireAdmin`.

### 5.5 `DELETE /api/v1/family-members/{id}`
- Soft delete. 204 / 409 (van élő `UserAccount` → előbb azt kell deaktiválni).
- **Policy:** `RequireAdmin`.

---

## 6. User Accounts (admin)

### 6.1 `GET /api/v1/users`
- Lista. `?role=Admin` szűrés.
- **Policy:** `RequireAdmin`.

### 6.2 `POST /api/v1/users/invite`
- Body: `{ "email": "...", "familyMemberId": "...", "role": "Adult" }`.
- A `email` allowlist-be kerül; az érintett személy a következő Google
  login-jakor automatikusan a megfelelő szerepet kapja.
- 201 + `InviteDto`. **Policy:** `RequireAdmin`.

### 6.3 `PATCH /api/v1/users/{id}`
- Csak `role` és `isActive` módosítható; minden más a UserAccount tulaja
  szerkesztheti a `/me`-n.
- **Policy:** `RequireAdmin`.

### 6.4 `DELETE /api/v1/users/{id}`
- Soft delete + revoked session list.
- **Policy:** `RequireAdmin`.

### 6.5 `PATCH /api/v1/auth/me/preferences`
- Body: `{ emailEnabled, quietHoursStart, quietHoursEnd, escalationOptOut }`.
- **Policy:** `RequireAuthenticated`.

---

## 7. Documents

### 7.1 `POST /api/v1/documents`
**Cél:** dokumentum feltöltés. `multipart/form-data`.
- Részek: `file` (kötelező), `title?`, `relatedFamilyMemberId?`,
  `isPrivate?`, `documentDate?`.
- `Idempotency-Key` kötelező.
- Válasz **201** + `DocumentDto` (`processingStatus = Pending`).
- 409 ha sha256 dedup: a body tartalmazza a meglévő rekord ID-t —
  **kivéve**, ha a meglévő rekord a current user számára nem látható
  (más user privát dokumentuma): ekkor generikus 409, ID nélkül
  (információ-szivárgás elkerülése).
- 415 nem támogatott MIME.
- **Policy:** `RequireAdult`.

### 7.2 `GET /api/v1/documents`
- Listázás + szűrés (query):
  `?topicSlug=`, `?tagId=`, `?relatedFamilyMemberId=`, `?from=`, `?to=`,
  `?sourceType=`, `?processingStatus=`.
- **Policy:** `RequireAuthenticated`. **Row-level:** szigorú szűrés.

### 7.3 Keresés dokumentumok között

Nincs dokumentum-specifikus per-modul keresési végpont — a keresés
kizárólag a globális `POST /api/v1/search` végponton történik (lásd 16.
szakasz és `search-strategy.md` 2–3), `entityTypes: ["documents"]`
szűréssel. A korábbi per-modul leírás (`DocumentSearchRequest`/
`DocumentSearchResponse`) sosem létezett a kódban; ez a szakaszszám
szándékosan megmarad üres jelölésként, hogy a 7.4–7.12 hivatkozások ne
csússzanak el.

### 7.4 `GET /api/v1/documents/{id}`
- 200 + `DocumentDto` (inkluzív: summary, tags, topics, facet, suggestions).
- 404 / 403.

### 7.5 `GET /api/v1/documents/{id}/content`
- Bináris fájl letöltés. `Content-Disposition: inline` alap, `?download=true`
  attachment.
- Audit log: `Action = FileAccess`.

### 7.6 `GET /api/v1/documents/{id}/text`
- 200 + `DocumentTextDto { content, extractionMethod, language, charCount }`.

### 7.7 `PATCH /api/v1/documents/{id}/text`
- Body: `{ content }`. Manual correction.
- A módosítás újragenerálási jobokat indít: **Embed + Summarize**
  (tudatos szűkítés — a Deadline/Task-kinyerés nem fut újra
  automatikusan, mert a már jóváhagyott javaslatokat duplikálná;
  igény esetén a 7.12 reprocess endpointtal kérhető).
- **Policy:** `RequireAdult` + row-level.

### 7.8 `PATCH /api/v1/documents/{id}`
- Body `rowVersion` mező (lásd 1.5 — nem header). Módosítható: `title`,
  `documentDate`, `relatedFamilyMemberId`, `isPrivate`.
- **Policy:** `RequireAdult` + row-level.

### 7.9 `DELETE /api/v1/documents/{id}`
- Soft delete. Hard: `?hard=true` admin-only.
- **Policy:** `RequireAdult` (saját), `RequireAdmin` (idegen).

### 7.10 Facet endpointok (Warranty / Medical / Financial)

`PATCH /api/v1/documents/{id}/warranty`
`PATCH /api/v1/documents/{id}/medical-record`
`PATCH /api/v1/documents/{id}/financial-record`

- **501 — v2-re halasztva.** Mindhárom végpont ma szándékos 501 stub
  (`DocumentsModule.cs`); a facet-adat kinyerése/tárolása még nem MVP-kész.
  Az alábbi body/policy leírás a **tervezett** (v2) viselkedést rögzíti.
- Body: a megfelelő `*Dto`. Idempotens upsert.
- **Policy:** `RequireAdult` + row-level (Medical: `MedicalRecord` szabályok).

### 7.11 Tag / Topic kapcsolás

`POST /api/v1/documents/{id}/tags` Body: `{ tagId }` (egyetlen tag) — 200.
`DELETE /api/v1/documents/{id}/tags/{tagId}` — **501 — v2-re halasztva**
(szándékos stub; a leírt viselkedés a tervezett v2-állapot).
`POST /api/v1/documents/{id}/topics` Body: `{ topicId }`
`DELETE /api/v1/documents/{id}/topics/{topicId}`

- **Implementáció (CR260710-07):** a `POST .../tags` a korábbi 501 stub
  (T-CBE-17) helyett az `AddDocumentTagCommand(DocumentId, TagId)`-t hívja,
  az `AddDocumentTopicCommand` mintájára (auth `CanWriteDocument`,
  tag-lét ellenőrzés `404`-gyel, dedup idempotensen, `DocumentTag
  { Origin = Manual, IsApproved = true }`). A `tagId` **létező** tag-re
  hivatkozik; nemlétező tag → `404`. Új tag létrehozása külön a `POST
  /api/v1/tags` (9.2) végponton.
- **Policy:** `RequireAdult` + row-level.

### 7.12 Re-process

`POST /api/v1/documents/{id}/reprocess`
- Body: `{ jobs: ["Summarize", "ExtractDeadlines", ...] }` — opcionálisan a
  kiválasztott AI lépéseket újrafuttatja.
- 202 + queued job ID-k.
- **Policy:** `RequireAdult` + row-level.

### 7.13 `POST /api/v1/documents/{id}/ask` (07-llm-melyebb-integracio A3)

Dokumentum-scope-olt Q&A a detail-oldalon — a retrieval KIZÁRÓLAG ennek az
egy dokumentumnak a chunkjaira szűkül, nincs globális keresés/RRF.

Request:
```json
{
  "question": "Mennyi az önrész?",
  "conversation": [
    { "question": "Milyen típusú a biztosítás?", "answerSummary": "CASCO.", "referencedIds": [] }
  ]
}
```
- `conversation` (opcionális, 07-llm-melyebb-integracio A1 mintája): az utolsó
  legfeljebb 6 fordulat a dokumentum-chatből — ugyanaz a kondenzálási
  heurisztika fut (rövid/névmással kezdődő follow-up esetén), mint a
  globális Q&A-nál.

Response:
```json
{
  "answer": "Az önrész 50 000 forint.",
  "answerSources": ["7f3e...-chunk-id"],
  "confidence": 0.9
}
```
- **RBAC:** `CanReadDocument` a kérés elején — idegen privát dokumentumnál
  `403`, nem létező `id`-nál `404`.
- Legfeljebb 20 chunk megy a QA-promptba; ha a dokumentumnak ennél több
  chunkja van, a kérdéshez legrelevánsabb 20-at választja ki koszinusz-
  hasonlóság alapján (ugyanaz az elv, mint a globális szemantikus
  keresésnél, csak erre az egy dokumentumra szűkítve).
- A `HallucinationGuard` ugyanúgy fut, mint a globális Q&A-nál — nem
  létező forrásra hivatkozó válasz elutasítva, fallback-szöveggel.
- **Rate limit:** ugyanaz az `ai` policy, mint a `/search` `qa` módnál.
- Nem streamelt (A2 SignalR-csatornáját ehhez a kártyához nem kötöttük
  be — lásd backlog.md, arányossági döntés).

---

## 8. Notes

### 8.1 `GET /api/v1/notes`, `GET /api/v1/notes/{id}`, `POST`, `PATCH`, `DELETE`
- Hasonló konvenció a dokumentumokhoz.
- `POST` body: `CreateNoteDto { title, body, relatedFamilyMemberId?, isPrivate?, tagIds?, topicIds? }`.
- A `POST` és `PATCH` után az embedding job aszinkron újrafut.

### 8.2 Keresés jegyzetek között

Ugyanaz vonatkozik rá, mint a 7.3-ra: nincs jegyzet-specifikus per-modul
keresési végpont, csak a globális `POST /api/v1/search` `entityTypes:
["notes"]` szűréssel (16. szakasz, `search-strategy.md`).

---

## 9. Tags

### 9.1 `GET /api/v1/tags`
- `?q=` autocomplete. `?sort=usageCount:desc`.

### 9.2 `POST /api/v1/tags`
- Body: `{ name, color? }`.
- 201 / 409 (név ütközés).

### 9.3 `PATCH /api/v1/tags/{id}`
- Nincs `rowVersion`/optimista konkurencia-ellenőrzés (`PatchTagRequest` a
  kódban csak `name`+`color`-t tartalmaz) — last-write-wins. Módosítható:
  `name`, `color`.

### 9.4 `DELETE /api/v1/tags/{id}`
- Soft delete; ha `usageCount > 0`, csak `?force=true`.
- **Policy:** `RequireAdult` (saját) / `RequireAdmin` (idegen).

---

## 10. Topics

### 10.1 `GET /api/v1/topics`
- Fa-struktúra: `?flat=true` lapos lista, default rekurzív tree.

### 10.2 `POST /api/v1/topics`, `PATCH`, `DELETE`
- Body: `{ name, slug, parentTopicId?, icon?, sortOrder? }`.
- **Policy:** `RequireAdmin` (a topic-fa kontroll alatt marad).

---

## 11. Tasks

### 11.1 `GET /api/v1/tasks`
- `?status=`, `?assignedToFamilyMemberId=`, `?priority=`, `?origin=AiSuggested`.

### 11.2 `POST /api/v1/tasks`
- Body: `CreateTaskDto`. `Origin = Manual` alapból.
- **Policy:** `RequireAdult`.

### 11.3 `PATCH /api/v1/tasks/{id}`
- Mezők: `title`, `description`, `priority`, `dueDate`, `assignedToFamilyMemberId`.
- Státusz külön endpointon (lásd 11.5).

### 11.4 `DELETE /api/v1/tasks/{id}`
- Soft delete. **Policy:** tulajdonos vagy admin.

### 11.5 Státusz átmenetek

| Akció | Endpoint |
|---|---|
| Jóváhagyás (Suggested → Open) | `POST /api/v1/tasks/{id}/approve` |
| Elvetés (Suggested → Cancelled, soft delete) | `POST /api/v1/tasks/{id}/reject` |
| Indítás (Open → InProgress) | `POST /api/v1/tasks/{id}/start` |
| Kész (… → Done) | `POST /api/v1/tasks/{id}/complete` |
| Mégse (… → Cancelled) | `POST /api/v1/tasks/{id}/cancel` |

Mindegyik 200 + frissített `TaskDto`. Audit log bejegyzés keletkezik.

---

## 12. Deadlines

### 12.1 `GET /api/v1/deadlines`
- `?from=`, `?to=`, `?category=`, `?status=`, `?responsibleFamilyMemberId=`.

### 12.2 `POST /api/v1/deadlines`, `PATCH`, `DELETE`
- Analóg.

### 12.3 Státusz akciók

`POST /api/v1/deadlines/{id}/approve` — Suggested → Upcoming + Origin=AiApproved
`POST /api/v1/deadlines/{id}/resolve` — `Status = Resolved`
`POST /api/v1/deadlines/{id}/dismiss` — `Status = Dismissed`

---

## 13. Reminders

### 13.1 `GET /api/v1/reminders`
- `?status=`, `?upcoming=true` (következő 30 nap).
- Csoportosított nézet a `frontend-structure.md` 8.6 szerint.

### 13.2 `POST /api/v1/reminders`
- Body: `CreateReminderDto { taskId?, deadlineId?, triggerUtc, recurrenceRule?, channel }`.
- XOR validáció (taskId / deadlineId pontosan az egyik).

### 13.3 `PATCH /api/v1/reminders/{id}`
- `triggerUtc`, `channel`, `recurrenceRule` módosítható.

### 13.4 Felhasználói akciók

| Akció | Endpoint |
|---|---|
| Nyugtázás | `POST /api/v1/reminders/{id}/acknowledge` |
| Halasztás | `POST /api/v1/reminders/{id}/snooze` Body: `{ minutes: 60 }` vagy `{ until: "..." }` |
| Mellőzés (kihagyom) | `POST /api/v1/reminders/{id}/skip` |
| Mégse | `DELETE /api/v1/reminders/{id}` — a reminder táblán nincs soft delete; a művelet `Status := Cancelled` |
| Delegálás | `POST /api/v1/reminders/{id}/delegate` Body: `{ familyMemberId }` |

---

## 14. Notifications

### 14.1 `GET /api/v1/notifications`
- A current user feed-je, lapozással.
- `?onlyUnread=true`.

### 14.2 `POST /api/v1/notifications/{id}/read`
- 204. Audit nem szükséges.

### 14.3 `POST /api/v1/notifications/read-all`
- 204.

### 14.4 `"WeeklyInsight"` feed-bejegyzés-típus (07-llm-melyebb-integracio C3)
Egy proaktív heti Hangfire-job (`FamilyOs.Workers.Services.WeeklyInsightsJob`, a dedikált "ai"
queue-n, lásd F7) legfeljebb 3, forrás-hivatkozott, magyar nyelvű észrevételt ír a §14.1 feed-be
felhasználónként, hetente egyszer — `Ai:Insights:Enabled` (default **false**) mögött, opt-in.
**Szigorúan jelzés, sosem cselekvés:** a job maga SOHA nem hív ITool-t/ír adatot; ha egy
észrevétel egy konkrét teendőt javasol, az `actionUrl` a MEGLÉVŐ Command-módú keresésre
mutat, EGY friss, kattintáskor generált javaslattal (nem egy előre aláírt, előre lejáró
tokennel — egy napok múlva olvasott értesítésnél egy ~10 perces token már régen lejárt volna):
```json
{
  "type": "WeeklyInsight",
  "title": "Heti észrevétel",
  "body": "A gázszámla határideje 3 nap múlva jár le, és még nincs hozzá emlékeztető.",
  "actionUrl": "/search?q=%C3%81ll%C3%ADts%20be%20eml%C3%A9keztet%C5%91t...&mode=Command"
}
```
- A kattintás a meglévő `/search` oldalra navigál, ami a `q`/`mode` query-paramokat olvasva
  automatikusan elindítja a Command-módú keresést — onnantól a §16.1/§16.3 megszokott
  javaslat/jóváhagyás folyamata fut, változtatás nélkül.
- Forrás-validálás (`WeeklyInsightsGuard`, a `HallucinationGuard` mintájára): egy olyan
  észrevétel, ami akár egyetlen, a hét tényleges adatai között nem szereplő ID-t is hivatkozna,
  TELJESEN eldobódik (nem részlegesen javítva) — minden megjelenő észrevétel forrás-ID-i
  garantáltan valós tételekre mutatnak.

---

## 15. Suggestions inbox

### 15.1 `GET /api/v1/suggestions`
- A current user-hez tartozó összes nyitott AI-javaslat aggregálva:
  ```json
  {
    "tasks":      [ ... ],
    "deadlines":  [ ... ],
    "tags":       [ ... ],   // dokumentumonként csoportosítva
    "topics":     [ ... ],
    "facets":     [ ... ]
  }
  ```

### 15.2 `POST /api/v1/suggestions/batch`
- Body:
  ```json
  {
    "approve": { "taskIds": [...], "deadlineIds": [...], "documentTags": [{docId, tagIds}], ... },
    "reject":  { ... }
  }
  ```
- 200 + aggregált eredmény (`{ approved: N, rejected: M, errors: [...] }`).

---

## 16. Search

### 16.1 `POST /api/v1/search`
**Cél:** univerzális keresés, Q&A és **természetes nyelvű parancsok**
(CR260710-07). Lásd `search-strategy.md` 2–4 és
[ai-pipeline.md §11](ai-pipeline.md).

Request:
```json
{
  "query": "Mikor jár le az autó kötelező biztosítása?",
  "mode":  "auto" | "filter" | "text" | "semantic" | "qa" | "command" | "agent",
  "filters": { ... },
  "page":  1, "pageSize": 20,
  "conversation": [
    { "question": "Mikor jár le a Toyota biztosítása?",
      "answerSummary": "2026-09-14-én jár le.",
      "referencedIds": ["chunk-1"] }
  ]
}
```

**`mode: "auto"` — kétlépcsős útvonal-tervezés (07-llm-melyebb-integracio B1):**
a heurisztikus `IntentClassifier` marad a gyorsút (nincs LLM-hívás); csak
0.5 alatti heurisztikus konfidenciánál fut le egy LLM-alapú `QueryPlanner`,
ami a szabad szöveget struktúrált `intent`/`filters`/`rewrittenQuery`
hármassá fordítja (ő maga NEM keres). A `filters` (topics/familyMember/
dateRange) a meglévő filter-keresésbe kerül feloldva (téma-név → slug,
családtag-név → ID — mindkettő "soha nem tippel" elven, sikertelen
feloldásnál csendben eldobva), a `rewrittenQuery` a szöveges/szemantikus/
Q&A ágba megy tovább. Az LLM-hívás sikertelensége (letiltva `Ai:QueryPlanner:
Enabled=false`-lal, provider elérhetetlen, parse-hiba) csendben, naplózva
visszaesik a heurisztika saját (alacsony konfidenciájú) eredményére — a
keresés emiatt soha nem bukhat el.

**`conversation`** (07-llm-melyebb-integracio A1, opcionális): az utolsó
legfeljebb 6 fordulat, régiről újra, kliens-oldalon tárolva — nincs
szerveroldali beszélgetés-perzisztencia, a kontextus a kérésben utazik.
Null/üres = a mai egyfordulós viselkedés, teljesen visszafele-kompatibilis.
Csak `qa` módban kerül felhasználásra: ha jelen van ÉS a `query` rövid
(<40 karakter) vagy névmással/kötőszóval kezdődik (pl. „És a Fordé?"), a
backend egy `condense-question.v1.txt` prompttal önálló kérdéssé alakítja
a `query`-t a meglévő retrieval-be adás ELŐTT — a keresési pipeline
(FTS+szemantikus+RRF) maga nem változik.

**`stream`/`connectionId`/`requestId`** (07-llm-melyebb-integracio A2,
opcionális, csak `qa` módban van hatása): ha `stream: true` és a kliens
csatlakozott a `/hubs/qa-stream` SignalR hubhoz, a backend a válasz
szövegét fokozatosan, a `qaStreamChunk`/`qaStreamDone` eseményeken
keresztül küldi a `connectionId`-nak megfelelő kapcsolatra — a
`POST /api/v1/search` maga rögtön visszatér, mihelyt a retrieval
elkészült (`hits`/`totalCount` kitöltve, `answer: null`). Hiányzó vagy
hamis `stream` esetén a válasz pontosan úgy viselkedik, mint eddig
(szinkron, teljes `answer`-rel) — teljesen visszafele-kompatibilis.
`requestId`-t a kliens generálja, és minden kapcsolódó SignalR-esemény
visszaadja, hogy egy kapcsolaton belül több egyidejű kérdés is
szétválasztható legyen.

**SignalR-események (`/hubs/qa-stream`, `[Authorize]`, cookie-alapú
munkamenet-hitelesítés — nincs külön token szükséges azonos eredetű
kapcsolatnál):**
```json
// qaStreamChunk — minden újonnan elkészült szövegdarabra
{ "requestId": "…", "text": "Augusztus 5-" }

// qaStreamDone — záró esemény, a strukturált mezőkkel
{
  "requestId": "…",
  "answer": "Augusztus 5-én jár le.",
  "citedSourceIds": ["chunk-1"],
  "confidence": 0.9,
  "fallback": false
}
```
- `fallback: true` esetén (a `HallucinationGuard` elutasította a választ,
  VAGY a záró JSON nem volt feldolgozható) a kliensnek EL KELL DOBNIA a
  `qaStreamChunk`-okból addig összeépített szöveget, és az `answer`
  mezőt kell megjelenítenie helyette — pontosan úgy, ahogy a nem-streamelt
  út is mindig a guard utáni végleges szöveget adja vissza.
- A guard maga NEM gyengült és NEM változott: a streamelt út is
  ugyanazt a `HallucinationGuard.Validate`-et hívja, csak a stream
  VÉGÉN, a teljes (már összerakott) válasz és a valódi `citedSourceIds`
  ismeretében — soha nem fut részleges/köztes szövegen.

Response (mode függő):
```json
{
  "mode":       "qa",
  "answer":     "Az autó kötelező biztosítása 2026-09-14-én jár le...",
  "citedSources": [ { "type": "Document", "id": "...", "title": "...", "url": "/documents/..." } ],
  "extractedSlots": { "dateRange": null, "familyMember": null, "category": "Insurance" },
  "hits":       [ ... ],            // a strukturált hits, ha van
  "confidence": 0.92,
  "tookMs":     1840
}
```

**Rate limit:** `qa`, `semantic` és `command` mode: 10 req/min/user.

**Command mód (természetes nyelvű parancsok):** a `mode: "command"` a query-t
utasításként értelmezi. A backend a `ToolCallPlanner`-en át egy whitelistelt
tool-hívási **javaslatot** ad vissza (végrehajtás nélkül). A `SearchResponse`
egy opcionális `toolCallProposal` mezővel bővül:

```json
{
  "mode": "command",
  "answer": null,
  "hits": [],
  "toolCallProposal": {
    "proposalToken": "eyJ2Ijox...<HMAC-aláírt boríték>",
    "toolName": "create_reminder",
    "summary": "Létrehozzak egy emlékeztetőt a mosógép garanciájának lejárta előtt 3 nappal?",
    "parameters": [
      { "label": "Termék",        "value": "Mosógép (Bosch WAT28)" },
      { "label": "Lejárat",       "value": "2027-03-01" },
      { "label": "Emlékeztető",   "value": "2027-02-26 09:00 (3 nappal előbb)" },
      { "label": "Csatorna",      "value": "Alkalmazáson belül" }
    ],
    "warnings": [],
    "expiresUtc": "2026-07-11T12:40:00Z"
  }
}
```

- Ha az LLM `action: "none"`-t ad (nem utasítás) vagy nem sikerül parse-olni,
  a `toolCallProposal` `null`, és a válasz visszaesik a Q&A/keresésre
  (`answer` kitöltve vagy `hits`). A backend soha nem hajt végre semmit ebben
  a lépésben.
- Ha a feloldás (`ResolveAsync`) `Ok=false` (nem egyértelmű dokumentum,
  hiányzó tag, stb.), a `toolCallProposal` `null`, de a `warnings` tömb a
  `answer` mezőben magyar magyarázatként megjelenik.
- A `proposalToken` állapotmentes, HMAC-aláírt, ~10 percig érvényes
  (ADR-0011 D1) — **nem** tartalmaz szerveroldali rekordot.

**Láncolt (batch) javaslat, legfeljebb 3 tétel (07-llm-melyebb-integracio
C2):** ha az utasítás TÖBB, egymással összefüggő tool-hívást ír le (pl.
"vegyél fel egy fogorvosi határidőt, és állíts be hozzá egy emlékeztetőt
is"), a `toolCallProposal` helyett egy `toolCallProposalBatch` mező
jelenik meg — a kettő SOSEM van együtt kitöltve:

```json
{
  "mode": "command",
  "answer": null,
  "hits": [],
  "toolCallProposalBatch": {
    "items": [
      { "proposalToken": "eyJ2Ijox...(1. tétel SAJÁT tokenje)",
        "toolName": "create_deadline",
        "summary": "Létrehozzak egy határidőt: fogorvos, 2027-03-01.",
        "parameters": [ "..." ], "warnings": [], "expiresUtc": "..." },
      { "proposalToken": "eyJ2Ijox...(2. tétel SAJÁT, KÜLÖN tokenje)",
        "toolName": "create_reminder",
        "summary": "Létrehozzak egy emlékeztetőt a fogorvosi határidő előtt 1 nappal?",
        "parameters": [ "..." ], "warnings": [], "expiresUtc": "..." }
    ]
  }
}
```

- **Nincs batch-szintű token:** minden tétel a MEGLÉVŐ, egytételes
  `toolCallProposal` alakot használja, saját HMAC-aláírt tokennel,
  saját replay-guard-érvényességgel (ADR-0011 D1) — a batch pusztán egy
  megjelenítési/jóváhagyási csoportosítás, a §16.3.1 confirm-mechanizmus
  változatlan minden egyes tételre.
- **Max 3 tétel.** Ha a modell ennél többet javasolna, a planner az
  első 3-ra vágja, illetve (parse-hiba esetén) a teljes válasz
  `ParseFailed`-re esik vissza.
- **Nincs batch-szintű clarify:** ha egy tétel feloldása (`ResolveAsync`)
  a batch-en belül `Ok=false`, a TELJES válasz a sima egytételes
  `ResolveFailed`-hez hasonló hiba-`answer`-re esik vissza (nincs félig
  kiadott javaslat-lista) — a B3 tisztázó-visszakérdezés a batch-ágon
  nem elérhető, csak az egytételes ágon.
- Végrehajtás: lásd §16.3.3 `POST /tool-calls/confirm-batch`.

**Tisztázó visszakérdezés (07-llm-melyebb-integracio B3):** ha a tool
`ResolveAsync`-ja egy név-feloldásnál (`RefMatcher`) TÖBB találatot ad
(pl. két azonos nevű családtag), a válasz — `toolCallProposal` helyett —
egy harmadik alakot ölt:

```json
{
  "mode": "command",
  "answer": null,
  "hits": [],
  "clarifyQuestion": "Több családtag is illeszkedik erre: \"Kata\". Melyikre gondol?",
  "clarifyOptions": [
    { "label": "a", "ref": "Kis Kata" },
    { "label": "b", "ref": "Nagy Kata" }
  ]
}
```

- **NEM műveletvégzés:** nincs `proposalToken`, a confirm-kapu (ADR-0011)
  egyáltalán nem érintett ezen az ágon.
- A kliens gombokat jelenít meg (`label`); a választott opció `ref`
  szövege (sima szöveg, NEM végrehajtható hivatkozás) megy a KÖVETKEZŐ
  kérés `query` mezőjébe, a `conversation` (07-llm-melyebb-integracio A1)
  utolsó fordulataként az EREDETI utasítást (`question`) és ezt a
  `clarifyQuestion`-t (`answerSummary`) tartalmazva — ez a kontextus teszi
  lehetővé, hogy a második kör a TELJES tool-hívást újra összeállítsa, ne
  csak a tisztázott mezőt.
- **Max 1 tisztázó kör kérdésenként:** ha a második kör (tehát amikor a
  kérésben már van `conversation`) is ambiguitásba fut, a válasz a
  megszokott hiba-`answer`-re esik vissza (nincs második clarify).

**`mode: "agent"` — read-only "kutató asszisztens" (07-llm-melyebb-integracio
C1):** explicit opt-in mód, SOHA nem `auto`-ból klasszifikálva (lásd
[ai-pipeline.md §11.4](ai-pipeline.md)). A backend egy natív Ollama
tool-calling agent-loopot futtat egy read-only tool-készleten
(dokumentumkeresés, dokumentum-összefoglaló, határidők/feladatok
listázása, pénzügyi összesítés) — legfeljebb `Ai:Agent:MaxToolRounds`
(alap 5) körig. A válasz ugyanazt az alakot ölti, mint a `qa` mód:

```json
{
  "mode": "agent",
  "answer": "Az autóval kapcsolatos kiadások összege idén 127 000 HUF.",
  "citedSources": ["<pénzügyi tétel ID>", "<pénzügyi tétel ID>"],
  "confidence": 0.8
}
```
- **NEM műveletvégzés:** a tool-készlet kizárólag olvas, sosem ír — nincs
  `toolCallProposal`, nincs confirm-kapu ezen az ágon.
- Minden köztes tool-hívás (siker és hiba egyaránt) `AuditAction.AiCall`
  bejegyzést kap.
- Ugyanaz az `ai` rate-limit policy vonatkozik rá, mint a `qa`/`command`
  módra. `Ai:Agent:Enabled=false` esetén (gyenge hardveren opcionálisan
  kikapcsolható) egy udvarias magyar üzenetet ad `toolCallProposal`/
  tool-hívás nélkül.

### 16.2 `GET /api/v1/search/saved`, `POST`, `DELETE`
- Mentett keresések kezelése a dashboard widgethez.

### 16.3 Tool-call megerősítés / elutasítás (CR260710-07)

A 16.1 Command mód `toolCallProposal`-ját a felhasználó a UI-n explicit
megerősíti vagy elveti. Minden végrehajtás auditált (ADR-0011 D4),
a mögöttes üzleti command(ok) `AuditBehavior`-a is naplóz.

#### 16.3.1 `POST /api/v1/tool-calls/confirm`
**Cél:** a javaslat végrehajtása. A path szándékosan **nem** `/{id}`-alapú,
mert a javaslat állapotmentes (a tokenben van).

- Body: `{ "proposalToken": "eyJ2Ijox..." }`.
- A backend: (1) HMAC-aláírás + `exp` (lejárat) + `uid` (== current user)
  ellenőrzés; (2) a token toolját feloldja az `IToolRegistry`-ből;
  (3) `ITool.ExecuteAsync` → a mögöttes MediatR command(ok) futnak.
- Válasz **200**:
  ```json
  {
    "executed": true,
    "resultType": "Reminder",
    "resultId": "01910a0c-...",
    "summary": "Emlékeztető létrehozva 2027-02-26 09:00-ra."
  }
  ```
- **401** lejárt/érvénytelen token; **403** ha a token nem a current
  user-é vagy a mögöttes command jogosultságot sért;
  **409** optimistic-concurrency (pl. `assign_document` közben módosult a
  dokumentum); **422** ha a feloldott entitás időközben megszűnt.
- Idempotencia: `Idempotency-Key` ajánlott (dupla-klikk védelem); ugyanaz a
  token + kulcs ugyanazt a választ adja.
- **Policy:** `RequireAdult` (a mögöttes command policy-je is érvényes,
  row-level ellenőrzéssel).

#### 16.3.2 `POST /api/v1/tool-calls/reject`
**Cél:** a javaslat elvetése — **semmilyen** adatváltozás nem történik.

- Body: `{ "proposalToken": "...", "reason?": "..." }`.
- A backend csak egy `AuditAction.Reject` nyomot ír (`entityType =
  "ToolCall:<toolName>"`), a §4.5 feedback-tanuláshoz (ai_features.md).
- Válasz **204**.
- **Policy:** `RequireAdult`. (A kliens akár hívás nélkül is eldobhatja a
  tokent; ez az endpoint a szándékos, naplózott elutasításhoz van.)

#### 16.3.3 `POST /api/v1/tool-calls/confirm-batch` (07-llm-melyebb-integracio C2)
**Cél:** a §16.1 `toolCallProposalBatch` MINDEN tételének végrehajtása
egyetlen jóváhagyással — de tételenként tokenizálva/auditálva, ahogy a
§16.3.1 leírja.

- Body: `{ "proposalTokens": ["eyJ2Ijox...", "eyJ2Ijox..."] }` (1–3 elem).
- A backend tételenként, EGYMÁS UTÁN futtatja a §16.3.1-gyel pontosan
  megegyező validálást/végrehajtást (token-ellenőrzés, replay-guard,
  `ITool.ExecuteAsync`, `Approve` audit) — **nincs batch-szintű token,
  nincs tranzakciós összevonás/rollback.** Egy tétel üzleti hibája (pl.
  a token időközben lejárt, vagy már fel lett használva) NEM állítja
  meg a KÖVETKEZŐ tételek végrehajtását, és NEM vonja vissza egy
  korábbi tétel már megtörtént írását.
- Válasz **200**, mindig, tételenkénti eredménnyel (soha nem "mind vagy
  semmi" — egy tétel sikertelensége nem tesz a válaszból hibát):
  ```json
  [
    { "proposalToken": "...", "executed": true,  "resultType": "Deadline", "resultId": "...", "summary": "Határidő létrehozva." },
    { "proposalToken": "...", "executed": false, "error": "A javaslat lejárt vagy érvénytelen. Kérje újra a parancsot." }
  ]
  ```
- **400** ha a `proposalTokens` mérete 0 vagy > 3 — ez a KÉRÉS maga
  érvénytelen, egyetlen tétel sem fut le.
- **Policy:** `RequireAdult`, ugyanaz az `ai` rate-limit partíció, mint
  a §16.3.1/§16.3.2 végpontoknál.
- A batch elutasítását (dismiss) a kliens a MEGLÉVŐ §16.3.2
  `/tool-calls/reject` végponton át intézi, tételenként — nincs külön
  `/reject-batch` végpont, mert minden tétel önmagában is egy teljesen
  érvényes egytételes token.

---

## 17. Sources (Gmail, manuális)

### 17.1 `GET /api/v1/sources`
- **Policy:** `RequireAdmin`.

### 17.2 `POST /api/v1/sources/gmail/connect`
- Indítja a Google OAuth flow-t a `gmail.readonly` scope-pal.
- Válasz: redirect URL.
- **Policy:** `RequireAdmin`.

### 17.3 `DELETE /api/v1/sources/{id}`
- Soft delete + Google token revoke.
- **Policy:** `RequireAdmin`.

### 17.4 `POST /api/v1/sources/{id}/sync`
- Trigger explicit szinkron (egyébként az `EmailIngestionPoller` 5 percenként).
- 202 + sync job ID.
- **Policy:** `RequireAdmin`.

---

## 18. AI processing (admin)

### 18.1 `GET /api/v1/ai-jobs`
- Lista. `?status=Failed`, `?jobType=Embed`.
- **Policy:** `RequireAdmin`.

### 18.2 `POST /api/v1/ai-jobs/{id}/retry`
- 202.

### 18.3 `POST /api/v1/ai-jobs/{id}/cancel`
- 204.

### 18.4 `GET /api/v1/ai-jobs/queue-stats`
- Live counters per `JobType` × `Status`. UI dashboard widget.

### 18.5 `GET /api/v1/ai-providers`
- Konfigurált providerek (`name`, `enabled`, `lastHealth`).
- **Policy:** `RequireAdmin`.

### 18.6 `PATCH /api/v1/ai-providers/{name}`
- Body: `{ enabled, model, ... }`. **A `PrivacyMode` itt NEM módosítható**
  (kódba égetett kapu — lásd `security-privacy.md` 8.1). A `Settings` oldal
  külön endpoint-on (lásd 21.1) kéri, de szigorú validációval.

---

## 19. Audit log (admin)

### 19.1 `GET /api/v1/audit-log`
- Lista. Szűrés:
  `?from=`, `?to=`, `?userAccountId=`, `?action=`, `?entityType=`,
  `?entityId=`.
- Pagination kötelező (max 200/oldal).
- **Policy:** `RequireAdmin`.

### 19.2 `GET /api/v1/audit-log/security-events`
- Pre-szűrt nézet: `Login`, `LoginFailed`, `PermissionChange`,
  `ExternalApiCall`.

### 19.3 `GET /api/v1/audit-log/export?from=&to=&format=csv|json`
- Streaming nagy datasetre. Audit a hozzáférés is.

---

## 20. Dashboard

### 20.1 `GET /api/v1/dashboard`
- Aggregált válasz a dashboard widget-ekhez:
  ```json
  {
    "upcomingDeadlines": [...],
    "pendingSuggestions": { "tasks": N, "deadlines": N, "facets": N },
    "recentDocuments": [...],
    "overdueReminders": [...],
    "savedSearches": [...]
  }
  ```
- Egyetlen hívás, hogy a dashboard < 200 ms-en betöltsön.

---

## 21. Settings

### 21.1 `GET /api/v1/settings/system`
- AI provider mód, retention, csendes órák, SMTP konfig (titkok nélkül).
- **Policy:** `RequireAdmin`.

### 21.2 `PATCH /api/v1/settings/system`
- Korlátozott mezők. `PrivacyMode` itt is *kötelezően* `LocalOnly` —
  ha egyébre próbálna állítani, **422** + magyar üzenet, hogy ez a kapu
  kódba van égetve a védelem érdekében (`HybridAllowed` v2-ben fog
  megjelenni; addig nem konfigurálható).
  > Megjegyzés: a `security-privacy.md` 8.2 leírja a `HybridAllowed` /
  > `AnyProvider` szándékot — az MVP-ben ezeket az API blokkolja.
- **MVP: a hívás jelenleg NEM perzisztál semmit** (`Smtp`/
  `AuditRetentionDays` env-változóból/`appsettings.json`-ból él). Válasz
  200 + `{ "applied": false, "note": "restart szükséges — a beállítás
  env-változóból él" }` — a régi „204 No Content, mintha sikerült volna"
  válasz megtévesztő volt (code-review-teendok C-A10). A tényleges
  DB-alapú perzisztencia a 09-es telepítő-terv D3 first-run wizardjával
  érkezik majd; onnantól `applied: true`.

### 21.3 Felhasználói preferenciák és integrációk — nincs külön settings-végpont

Nincs `GET /api/v1/settings/preferences` végpont a kódban. A current user
preferenciái a 6.5 szakasz `PATCH /api/v1/auth/me/preferences` végpontján
(és a `GET /api/v1/auth/me` válaszában) érhetők el, nem itt.

Az „Integrations" beállítás-oldal (Gmail-kapcsolat) a FE-n a
`/settings/integrations` útvonal alatt fut, de a backend-végpontok a 17.
szakasz (`Sources`) alatt vannak (`/api/v1/sources/...`) — nincs külön
`settings/integrations` backend-útvonal.

---

## 22. SignalR hubok

A `frontend-structure.md` 6 szakaszában már részletes — itt a hub-ok és
események összegezve:

### 22.1 `/hubs/notifications`
- Server → client események:
  - `notificationCreated(NotificationDto)`
  - `reminderFired(ReminderDto)` (sticky toast)
  - `aiSuggestionReady(SuggestionSummaryDto)` (új batch-jóváhagyásra
    vár valami).

### 22.2 `/hubs/documents`
- Server → client események:
  - `documentProcessingProgress({ documentId, stage, percent })`
  - `documentProcessed(DocumentDto)`
  - `documentFailed({ documentId, error })`

A hubokra ugyanaz a cookie-alapú auth alkalmazódik.

> **MVP-korlát ([ADR-0008](decisions/ADR-0008-workers-realtime-jelzes.md)):**
> a hubokat az Api process hosztolja; a Workers-ben keletkező események
> (feldolgozási progress, reminder-tüzelés) MVP-ben **nem** érkeznek
> valós időben — a kliens polling/refresh útján frissül. Az olvasatlan
> értesítés-számláló a `GET /api/v1/notifications?onlyUnread=true`
> feed-ből számolódik (nincs külön unread-count endpoint).

---

## 23. Példa: dokumentum upload pillanatfelvétel

```http
POST /api/v1/documents HTTP/1.1
Host: family-os.lan
Content-Type: multipart/form-data; boundary=----X
Idempotency-Key: 7b9b3f1c-...

------X
Content-Disposition: form-data; name="title"

AXA kötelező biztosítás 2025-2026
------X
Content-Disposition: form-data; name="relatedFamilyMemberId"

01910a0c-...-...
------X
Content-Disposition: form-data; name="file"; filename="AXA-kotveny.pdf"
Content-Type: application/pdf

<binary>
------X--
```

```http
HTTP/1.1 201 Created
Location: /api/v1/documents/01910a0c-...
ETag: "vAB1QQ=="
Content-Type: application/json

{
  "id": "01910a0c-...",
  "title": "AXA kötelező biztosítás 2025-2026",
  "originalFileName": "AXA-kotveny.pdf",
  "mimeType": "application/pdf",
  "sizeBytes": 384921,
  "language": null,
  "documentDate": null,
  "relatedFamilyMemberId": "01910a0c-...",
  "isPrivate": false,
  "processingStatus": "Pending",
  "origin": "Manual",
  "createdByUserAccountId": "01910a0c-...",
  "createdUtc": "2026-06-26T14:30:00Z",
  "rowVersion": "AAAAAAAAAB0=",
  "_links": {
    "self":    "/api/v1/documents/01910a0c-...",
    "content": "/api/v1/documents/01910a0c-.../content",
    "text":    "/api/v1/documents/01910a0c-.../text"
  }
}
```

---

## 24. Példa: hiba payload

```http
HTTP/1.1 415 Unsupported Media Type
Content-Type: application/problem+json

{
  "type":   "https://family-os/errors/unsupported-mime",
  "title":  "Unsupported MIME type",
  "status": 415,
  "detail": "A '.exe' kiterjesztésű fájlokat nem támogatjuk.",
  "traceId": "00-1d2c...-01",
  "supportedMimeTypes": [
    "application/pdf", "image/jpeg", "image/png",
    "image/heic", "text/plain",
    "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
  ]
}
```

---

## 25. Korlátok és későbbi bővítések

- **GraphQL felület** — nem cél MVP-ben; ha a Q&A inbound miatt később
  pótkérdések jönnek, REST + dedikált aggregátor endpointok elégségesek.
- **Webhook kifelé** — nincs; a Family OS nem küld push-t harmadik félnek.
- **Bulk import endpoint** — egyszerű loop a frontendből; bulk REST API
  csak akkor, ha mérési alapon kell.
- **Public API kulcs** — single-tenant + LAN-only → értelmetlen MVP-ben.
- **Streaming válasz a Q&A-ban** — SSE, v2.
- **Tool-calling bővítés** — a whitelist szűk marad (create_reminder,
  assign_document, add_tag); új tool csak architect-review + ADR után.
  Natív provider tool-use (Claude/OpenAI) v2 opció (ai-pipeline.md §8).
