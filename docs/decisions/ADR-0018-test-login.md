# ADR-0018 — `test-login` végpont: cél, elérhetőség, korlátok

> Státusz: Elfogadva

- Dátum: 2026-07-13
- Döntéshozó: backend-dev agent (code-review remediation, T3 kártya)
- Kapcsolódó: [01-code-review-teendok.md](../fable_review_sonnet_implement/01-code-review-teendok.md) T3,
  `docs/qa/ui-test-scenarios.md` §2

## Kontextus

A `POST /api/v1/auth/test-login` végpont a `full_tests/` Playwright e2e réteg
számára ad valódi, cookie-alapú munkamenetet anélkül, hogy a Google OAuth
folyamatot végig kellene futtatni. A code review (`docs/fable_review/01-code-
review-teendok.md`) három hibát talált:

1. A végpont `Auth:AllowTestLogin == "true"` esetén **Production**-ben is élt.
2. Tetszőleges, allowlisten kívüli e-maillel is fiókot hozott létre.
3. A hívó tetszőleges role-t (akár `Admin`-t) kérhetett.

## Döntés

### Cél és elérhetőség

A végpont kizárólag **fejlesztői/teszt célra** létezik: a `full_tests/`
Playwright-réteg ezzel szerez munkamenetet valódi böngésző-cookie-val, Google
OAuth nélkül. Nem admin-eszköz, nem support-eszköz.

- **Production-ben feltétel nélkül 404** — `IHostEnvironment.IsProduction()`
  esetén a végpont azonnal 404-et ad, ezt semmilyen konfiguráció (pl. a korábbi
  `Auth:AllowTestLogin`) nem írhatja felül. A `Auth:AllowTestLogin` kulcs ezzel
  megszűnt; a `docker-compose.yml`-ből törölve.
- Nem-Production környezetben is **ugyanaz az allowlist-ellenőrzés** fut, mint
  a valódi Google-loginnál (`IAllowlistService.IsEmailAllowed`) — a végpont nem
  lehet korlátlan fiók-létrehozó backdoor megosztott (staging/demo) környezetben.
- A hívó **sosem kérhet `Admin` role-t közvetlenül** — ilyen kérésre 400
  ProblemDetails a válasz. Admin fiók test-login-nal csak úgy jön létre, ha az
  e-mail megegyezik a konfigurált `Auth:BootstrapAdmin` értékkel (ugyanaz a
  mechanizmus, mint a valódi Google-bejelentkezésnél) — a szerver dönt, nem a
  hívó.
- Meglévő fiók bejelentkezésekor a kérésben szereplő `role` figyelmen kívül
  marad; a fiók már tárolt role-ja érvényes (ez már korábban is így volt).

### Hatás a `full_tests/` e2e rétegre

Mivel `docker-compose.yml` korábban `ASPNETCORE_ENVIRONMENT: Production`-t
hardcode-olt (az egyetlen "kapu" a `Auth__AllowTestLogin` volt), a fenti
feltétel-nélküli 404 ezt a beállítást használhatatlanná tenné e2e-hez. Ezért:

- `docker-compose.yml`: `ASPNETCORE_ENVIRONMENT` most `${ASPNETCORE_ENVIRONMENT:-Production}`
  — alapértelmezésben továbbra is Production (biztonságos), de e2e-futtatáshoz
  a `.env`-ben felülírható (pl. `ASPNETCORE_ENVIRONMENT=Development`).
- `full_tests/global-setup.ts`: az admin-fixture immár `role: 'Adult'`-ot kér
  a szerver felé; az `Admin` role-t a `BOOTSTRAP_ADMIN_EMAIL=e2e-admin@test.local`
  konfiguráció adja meg (l. fent).
- **Manuális ellenőrzés szükséges** (nem tudtam automatikusan ellenőrizni — a
  `.env`/`.env.example` a helyi permission-szabályok miatt nem olvasható ebben
  a munkamenetben): az e2e-t futtató környezetben `BOOTSTRAP_ADMIN_EMAIL` legyen
  `e2e-admin@test.local`, és `ALLOWED_EMAILS` tartalmazza mind
  `e2e-admin@test.local`-t, mind `e2e-adult@test.local`-t.

### 2026-12-28 kiegészítés — CRITICAL review-finding javítása

A code review (Codex) CRITICAL findingja: a fenti szabályok mellett is elég volt
ismerni egy **meglévő** admin fiók e-mail címét ahhoz, hogy a test-login
végponton keresztül bejelentkezzen vele bárki, nem-Production környezetben —
az "Admin role nem kérhető közvetlenül" szabály csak az ÚJ fiók létrehozásakor
érvényesült, meglévő fiókra nem volt role-ellenőrzés. Ezt a következő
kiegészítő kapuk zárják:

- **A végpont csak akkor él egyáltalán**, ha MIND teljesül:
  - `IWebHostEnvironment.IsDevelopment()` igaz (nem csak `!IsProduction()` —
    pl. egy Staging környezet is 404-et kap, hiába nem Production);
  - `Auth:TestLogin:Enabled` konfiguráció `true` (env: `Auth__TestLogin__Enabled`,
    `.env`: `TEST_LOGIN_ENABLED`, alapértelmezett `false`);
  - `Auth:TestLogin:Secret` konfigurálva van és legalább 32 karakter
    (env: `Auth__TestLogin__Secret`, `.env`: `TEST_LOGIN_SECRET`);
  - a kérés `X-Test-Login-Secret` fejléce konstans idejű összehasonlítással
    (`CryptographicOperations.FixedTimeEquals`) egyezik a konfigurált secret-tel.
  - Bármelyik feltétel hiányzik → **404**, ugyanaz a válasz, mint a nem létező
    végpontra — nem áruljuk el, hogy a végpont létezik, csak rosszul van
    konfigurálva.
- **Meglévő fiók, amelynek tárolt role-ja Admin**: bejelentkezés a test-login
  végponton csak akkor sikerül, ha a kért e-mail megegyezik a konfigurált
  `Auth:BootstrapAdmin` értékkel. Minden más meglévő Admin fiókra **403**
  (`ForbiddenException`), mielőtt bármilyen munkamenet/cookie létrejönne. Ez
  ugyanaz a hiba-szemantika, mint az allowlist-gate-nél.
- Az allowlist-gate és "Admin role közvetlenül nem kérhető (új fióknál)"
  szabály változatlanul érvényes, ezekre épül rá a fenti két új kapu.
- `docker-compose.yml` api service: két új sor,
  `Auth__TestLogin__Enabled: ${TEST_LOGIN_ENABLED:-false}` és
  `Auth__TestLogin__Secret: ${TEST_LOGIN_SECRET:-}` — alapértelmezésben a
  végpont marad letiltva még Development-ben is, amíg valaki explicit nem
  kapcsolja be egy saját, elég hosszú secret-tel.
- `full_tests/global-setup.ts` a `TEST_LOGIN_SECRET` környezeti változóból
  küldi az `X-Test-Login-Secret` fejlécet; hiányzó érték esetén érthető hibával
  áll le induláskor, nem küld titkosítatlan/üres fejlécet.

## Alternatívák

- **A végpont teljes törlése:** eldobva — a `full_tests/` e2e réteg jelenleg
  erre épül; törlése külön, nagyobb scope-ú feladat (Playwright OAuth-mock).
- **Külön `Auth:AllowTestLogin` kapu megtartása Production mellett is:**
  eldobva — pontosan ez volt az eredeti biztonsági hiba (config felülírhatta
  a környezet-ellenőrzést).
- **Admin role engedélyezése tetszőleges e-mailnek test-login-on át:** eldobva
  — allowlist + bootstrap-egyezés nélkül ez ugyanaz a jogosultság-eszkalációs
  rés lenne, amit a review jelzett.

## Következmények

- `docs/qa/ui-test-scenarios.md` §2 (ha ellentmond a fentieknek) frissítendő —
  ⛔ nem része ennek a kártyának, külön ellenőrzés javasolt.
- Ha valaha staging/demo környezetben is kell test-login, ott is be kell
  állítani `ALLOWED_EMAILS`-t és `ASPNETCORE_ENVIRONMENT`-et nem-Production
  értékre — ez a döntés nem vezet be új staging-specifikus kaput.
