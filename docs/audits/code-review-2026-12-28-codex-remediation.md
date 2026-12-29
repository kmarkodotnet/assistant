# Code review — Codex-review (2026-07-19) remediáció

**Dátum:** 2026-12-28 · **Ág:** `code-review-fix` · **Hatókör:** a munkafa nem commitolt
változásai (`git diff HEAD` + untracked) · **Reviewer:** code-reviewer agent ·
**Körök:** 1. kör REJECT (2 blokkoló) → 2. kör újraellenőrzés

## Döntés: **APPROVE WITH FIXES** (2. kör)

Az 1. kör mindkét blokkolója és mind az öt MAGAS/KÖZEPES findingja érdemben javítva,
`helm lint` + `helm template` továbbra is zöld. **Merge-feltétel:** a
`dotnet test`/integrációs futtatásnak zölden kell zárnia (a 2 új test-login teszt futása a
review idején még folyamatban volt) — ez a CLAUDE.md minőségi kapuja, nem átugorható.
A lenti 3 maradék finding nem blokkoló, külön commitban is rendezhető.

## 1. kör findingjai — státusz

- **B1 (blokkoló) — JAVÍTVA.** `.github/workflows/ci.yml:215-218`: a readiness-URL
  `https://localhost/healthz/ready`, ami az nginx `location /healthz/` blokkján át az API
  valódi `/healthz/ready` végpontjára megy (`Program.cs:168`) → a kapu ténylegesen zöldülhet.
- **B2 (blokkoló) — JAVÍTVA.** `docker/workers.Dockerfile:27-31`: `procps` felvéve a runtime
  stage apt-listájába, kommenttel a chart exec-probe-jára hivatkozva → `pgrep` elérhető, a
  workers-pod nem kerül CrashLoopBackOff-ba.
- **M1 — JAVÍTVA.** `values.yaml:19,31-32`: `api.replicaCount: 1`,
  `autoscaling.enabled: false` → konzisztens a `ReadWriteOnce` PVC-kkel; a render `replicas: 1`,
  HPA nem jön létre.
- **M2 — ELFOGADVA (dokumentált korlát).** `docs/deploy-kubernetes.md:146-154`: új "Ismert
  korlát — migráció több API-replikánál" szakasz a kézi skálázási eljárással; a pre-upgrade
  hook Job tudatosan nem készült el, explicit kockázatként rögzítve.
- **M3 — JAVÍTVA.** `.github/workflows/ci.yml:185-192`: `::add-mask::` mindhárom generált
  titokra, még a `$GITHUB_ENV`-be írás előtt → a failure-ágon dumpolt api/workers logokban sem
  jelenhetnek meg.
- **M4 — JAVÍTVA.** `.github/workflows/ci.yml:66-74`: `rc=$?` eltárolva és nem-nulla kódnál
  `::error::` + `exit 1` → a sérülékenység-kapu már parancs-hiba esetén sem fail-open.
- **M5 — JAVÍTVA.** `TestLoginHardeningTests.cs:170-212`:
  `TestLogin_ConfiguredSecretShorterThan32Chars_Returns404` (a helyes rövid secretet küldve is
  404 — gyenge secret nem fogadható el; `FamilyOsTestFixture.cs:135-145` új
  `CreateClientWithTestLoginSecret` helperrel) és
  `TestLogin_ExistingBootstrapAdmin_ReturnsOk_WithAdminRole` (valódi Google-loginnal létrehozott
  meglévő Admin fiók → 200, és a válasz `role == "Admin"`, tehát a tárolt szerepet megtartja).
- **Alacsony findingok — JAVÍTVA.** `Respawn` teljesen kivezetve (`Directory.Packages.props` +
  csproj, nulla maradék hivatkozás); `serviceaccount.yaml:53`
  `automountServiceAccountToken: false` (helm lint zöld); `make build-images` → `docker compose
  build`; `GOOGLE_CLIENT_SECRET` említése törölve a values.yaml-ból és a deploy-doksiból;
  a codex-review fejléc egy sorba szedve. A `make ci`-helm-lint és az `npm audit --omit=dev`
  tudatos nem-javításként elfogadva (indoklás rögzítve).

## Maradék, nem blokkoló findingok (2. kör)

- **A1 (KÖZEPES) — `deploy/chart/family-os/values.yaml:36-38` + api PDB.** Az M1-javítás
  mellékhatása: `api.replicaCount: 1` mellett az `api.podDisruptionBudget.enabled: true` /
  `minAvailable: 1` azt jelenti, hogy az engedélyezett zavarok száma **0** — egy
  `kubectl drain` / node-karbantartás határozatlan ideig blokkolódik az API podon. *Javítás:*
  alapból `maxUnavailable: 1` a `minAvailable: 1` helyett, vagy a PDB-sablon feltétele
  `replicas > 1`, vagy `api.podDisruptionBudget.enabled: false` alapértelmezés.
- **A2 (ALACSONY) — `docs/deploy-kubernetes.md:77` és `:90-91` elavult.** A values-tábla még
  "API HPA CPU 70%-ra, alapból 2–6 replika"-t ír, a 4. szakasz pedig "az alapértelmezett HPA
  ezt engedi"-t — az új alapértelmezés 1 replika, HPA kikapcsolva.
- **A3 (ALACSONY, változatlan) — `Chart.yaml:9` `home: https://github.com/`** placeholder; a
  `helm lint` `icon is recommended` INFO-ja is nyitott.

## Ellenőrzött, rendben talált pontok

1. **Test-login kapu (CRITICAL) zárt** — `AuthModule.cs:99-107`: `IsDevelopment()` (Staging is 404), `Enabled`, `Secret.Length >= 32`, `X-Test-Login-Secret` fejléc `FixedTimeEquals`-szal (`:226-237`); hiányzó/üres/rossz fejléc és hibás konfiguráció egyaránt **ugyanaz a 404** (nincs létezés-szivárgás). Meglévő, nem bootstrap Admin → 403 még cookie kiállítása előtt (`:153-157` → `ExceptionToProblemDetailsMiddleware.cs:97`, ProblemDetails). Bootstrap-admin létrehozási ág változatlan (`:165`). A secret sehol nem kerül logba/válaszba; `appsettings.json`-ban nincs `TestLogin` kulcs → alapból zárva.
2. **Kontrakt-egyezés** — `TEST_LOGIN_ENABLED`/`TEST_LOGIN_SECRET` → `Auth__TestLogin__Enabled`/`__Secret` (`docker-compose.yml:40-41`, chart ConfigMap+api-deployment), fejlécnév kód ↔ `global-setup.ts:35-40` ↔ CI env azonos; a CI `.env` `BOOTSTRAP_ADMIN_EMAIL`/`ALLOWED_EMAILS` fedi a `global-setup.ts` két e-mailjét; a chart env-nevei egyeznek a compose api-blokkjával (`ConnectionStrings__`, `Auth__`, `Ai__`, `RateLimiting__`, `Storage__BasePath`); nginx `/api/` és `/hubs/` proxy k8s-ben és compose-ban azonos szemantikájú.
3. **Titok a chartban** — nulla titok a values-ban, kizárólag `secretKeyRef` + `secrets.existingSecretName`, opcionálisak `optional: true`-val; `$(VAR)` behelyettesítés sorrendhelyes; Ingress TLS `required`-del kéri a meglévő Secret nevét, certet nem generál.
4. **securityContext** — pod- és konténerszinten `runAsNonRoot`, nem-nulla uid/gid, `fsGroup`, `allowPrivilegeEscalation: false`, `capabilities: drop: ["ALL"]`, non-root nginx 8080-on, emptyDir `/tmp`, `/var/cache/nginx`, `/var/run`.
5. **`helm lint` + `helm template` zöld** alap értékekkel és `persistence.*=false` / `postgres.external` / `ingress.tls` variánsokkal is (csak `icon is recommended` INFO); HPA/PDB a `*-service.yaml`-ekben renderelődik.
6. **`JsonElement.Parse` szemantika-semleges** — net10.0 TFM (`Directory.Build.props`), `.Clone()` megmarad, a sémaszövegek bájtra azonosak, a `JsonDocument` élettartam-függése szűnik meg (8 tool + tesztek).
7. **Csomag-pinek feloldhatók** — SSH.NET 2026.0.1, System.Configuration.ConfigurationManager 8.0.1 mind a helyi NuGet cache-ben; a pin minden FluentAssertions/Testcontainers-fogyasztó tesztprojektbe bekerült; `NuGetAuditMode=direct` eltávolítva; a Respawn a 2. körben teljesen kivezetve (nem volt használva).
8. **E2E-tagelés helyes** — csak a `01-*` és `07-*` spec használ `waitForDocumentProcessed`-et, pontosan ezek kapták a `@ai` taget; a maradék 8 spec Ollama-mentes UI/API-flow.
9. **Egyéb** — `make restore FILE=` kötelező paraméter és a doksi egyezik (`DELIVERY.md:281,545`); Hangfire-dashboard szöveg a valósághoz igazítva; Inter font lokális (`@fontsource/inter` 6.0.1, a `400/500/600/700.css` létezik), a Google Fonts `<link>` törlése egyúttal a CSP `style-src` sértését is megszünteti; requirements-spec DRAFT + ADR-0021 tiszteletben tartja az emberi kaput; nincs új N+1 (test-login: egy `Include`+`FirstOrDefaultAsync`); titok nem került a repóba.
