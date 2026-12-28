# Codex code review — dokumentáció-megfelelés

**Dátum:** 2026-07-19  
**Ág:** `code-review-fix`  
**Összehasonlítás:** `main...HEAD`  
**Státusz:** **REJECT**

## Vezetői összefoglaló

A megoldás jelentős mennyiségű implementációt és tesztet tartalmaz, a .NET build és a frontend unit tesztek helyben zöldek. A repository azonban jelen állapotában nem felel meg az `AGENTS.md` kötelező minőségi kapuinak és deployolhatósági szerződésének. A release-t blokkolja egy kritikus test-login megszemélyesítési lehetőség, a Helm/Kubernetes deliverable teljes hiánya, valamint a valódi full-stack Playwright kapu hiánya a CI-ből.

A `docs/requirements/*.md` jóváhagyott követelményspecifikáció nem létezik, ezért teljes acceptance-criterion traceability objektíven nem igazolható. A review emiatt az `AGENTS.md`, az architekturális/üzemeltetési dokumentumok, ADR-ek, backlog és a kód közötti konzisztenciát vizsgálta.

## Findingok

### 1. CRITICAL — test-login segítségével meglévő admin fiók megszemélyesíthető

**Bizonyíték:** `src/FamilyOs.Api/Endpoints/AuthModule.cs:74-170`, `docs/decisions/ADR-0018-test-login.md:25-42`.

Az endpoint csak Production környezetben tiltott (`IsProduction()`), ezért Staging, Development és bármely hibásan elnevezett környezetben aktív. Az allowlist csak az e-mailt ellenőrzi. Meglévő account esetén a kérésben küldött role figyelmen kívül marad, majd a tárolt — akár Admin — role kerül a hitelesítési cookie-ba. Így a bootstrap admin e-mail címének ismerete elegendő lehet admin session megszerzéséhez; az `Admin` role közvetlen kérésének tiltása ezt nem akadályozza meg.

Ez ellentmond az ADR fejlesztői/teszt céljának, és megosztott nem-production környezetben hitelesítési backdoor. Javasolt kapu: kizárólag `IsDevelopment()`, külön explicit opt-in és teszt-secret, továbbá meglévő privilegizált account test-loginjának tiltása. Az ADR jelenleg ráadásul DRAFT.

### 2. HIGH — hiányzik a kötelező Helm/Kubernetes deliverable

**Bizonyíték:** nincs tracked `Chart.yaml`, `values.yaml` vagy `deploy/chart/`; `.github/workflows/ci.yml:1-138`; `Makefile:1-65`.

Az `AGENTS.md` és a `k8s-deploy` szabvány Helm chartot, `helm lint` és `helm template` kaput ír elő. Nincs chart, nincs Helm CI job, és nincs `make deploy` target. A dokumentált termék ezért nem tekinthető a kötelező stack szerint deployolhatónak.

### 3. HIGH — a fő user-flow-k valódi Playwright E2E kapuja nincs CI-ben

**Bizonyíték:** `.github/workflows/ci.yml:103-130`.

A CI csak a frontend által mockolt `@smoke` suite-ot futtatja. A workflow saját kommentje szerint a `full_tests/` réteg nincs bekötve. Így a valódi API, PostgreSQL, cookie-auth, migrációk és worker-integráció regressziói merge-elhetők. Ez közvetlenül sérti az `AGENTS.md` „Playwright E2E zöld a fő user-flow-kra” kapuját.

### 4. HIGH — dependency security ellenőrzések fail-open módúak

**Bizonyíték:** `.github/workflows/ci.yml:64-65`, `.github/workflows/ci.yml:100-101`.

A `dotnet list package --vulnerable ... || true` és az `npm audit --audit-level=high || true` sérülékenység esetén is sikeres lépést eredményez. A fő ship pipeline ezért nem blokkol ismert magas súlyosságú függőségi hibánál.

### 5. MEDIUM — nincs jóváhagyott requirements-forrás és traceability

**Bizonyíték:** nincs `docs/requirements/` könyvtár; `README.md:6-20`; `AGENTS.md` SPEC workflow.

A factory szerződése szerint a gyártás forrása a `docs/requirements/*.md` jóváhagyott specifikáció. Ennek hiányában nem köthetők megbízhatóan acceptance criterionök implementációhoz és E2E tesztekhez. A backlog és a sok tervdokumentum nem helyettesíti az ember által jóváhagyott specifikációt.

### 6. MEDIUM — a DELIVERY nem létező Hangfire dashboardot ígér

**Bizonyíték:** `docs/DELIVERY.md:595-602`; `src/FamilyOs.Api/Program.cs:117-220`.

A DELIVERY szerint `/hangfire` alatt admin dashboard érhető el, de az API nem regisztrál és nem mapel Hangfire dashboardot. Az üzemeltetési leírás szerinti URL várhatóan 404-et ad.

### 7. MEDIUM — a dokumentált restore parancs hibás Make interfészt használ

**Bizonyíték:** `docs/DELIVERY.md:277-284`; `Makefile:55-58`.

A `make restore /data/...dump` második argumentumát a Make új targetként is értelmezi; catch-all szabály hiányában a folyamat hibával zárhat. Stabil interfész például `make restore FILE=/data/...dump`, kötelező `FILE`-validációval.

### 8. MEDIUM — az Angular production build külső Google Fonts elérését igényli

**Bizonyíték:** a sandboxolt `npm run build` `Inlining of fonts failed` / `fonts.googleapis.com` hálózati hibával leállt; hálózati engedéllyel ugyanaz a build sikerült.

Ez reprodukálhatósági és supply-chain kockázat: offline vagy szigorúan korlátozott CI/build környezetben a build nem működik. A fontot célszerű verziózva, lokális assetként szállítani, vagy a build-time inlining hálózati függését megszüntetni.

### 9. LOW — dokumentációs és diff-higiéniai eltérések

- Két külön `ADR-0011-*` fájl létezik, ami megszünteti az ADR-azonosítók egyértelműségét.
- `docs/decisions/ADR-0018-test-login.md:3` státusza DRAFT, miközben az endpoint implementált.
- `git diff --check main...HEAD` trailing whitespace hibát jelez: `docs/fable_review_sonnet_implement/08-android-port-terv-hianyossagok.md:460` és `docs/search-strategy.md:433`.

## Verifikáció

| Ellenőrzés | Eredmény |
|---|---|
| `git diff --check main...HEAD` | FAIL — 2 trailing whitespace hiba |
| `dotnet build FamilyOs.sln --no-restore -warnaserror` | PASS — 0 warning, 0 error |
| `npm test -- --watch=false` | PASS — 12 fájl, 200 teszt |
| `npm run build` hálózat nélkül | FAIL — Google Fonts build-time elérés |
| `npm run build` engedélyezett hálózattal | PASS |
| `dotnet test FamilyOs.sln --no-build --no-restore` | NEM IGAZOLT — Docker/Testcontainers nem elérhető; a nem konténeres suite-ok futottak, az integrációs tesztek infrastruktúrahiány miatt buktak |
| Full-stack Playwright | NEM FUTOTT — a szükséges stack/Docker nem állt rendelkezésre; CI-ben sincs kapuként bekötve |
| `helm lint` / `helm template` | NEM FUTTATHATÓ — chart hiányzik |

## Távoli Codex-vezérlés

A „távolról kontrollálni” több külön használati módot jelent. A legjobb választás attól függ, hogy ugyanazt a helyi gépet akarod irányítani, vagy a munkát felhőben akarod futtatni.

1. **Codex Remote Control — helyi session távoli kezelése (experimental).** A Codexet futtató gépen `codex remote-control start`, majd `codex remote-control pair`; a rövid életű párosítási kóddal csatlakozik a támogatott kliens. Leállítás: `codex remote-control stop`. Ez a legközvetlenebb megoldás a helyi környezet távoli kezelésére. [Hivatalos CLI referencia](https://learn.chatgpt.com/docs/developer-commands?surface=cli#cli-codex-remote-control)

2. **SSH — stabil, általános távoli terminálos megoldás.** VPN-en/Tailscale-en vagy más biztonságos hálózaton SSH-val belépsz a gépre, majd `codex`, `codex resume` vagy `codex exec` parancsot indítasz. Ne publikáld közvetlenül az SSH-t vagy a Codex portját az internetre; használj kulcsos authot, MFA-t ahol elérhető, és szűk jogosultságú OS usert.

3. **`codex exec` — automatizálásból, CI-ből, cronból (stable).** Nem interaktív futtatás, stdout/JSONL kimenettel; alkalmas például a repository által említett `/operate` jellegű időzített feladatokra. Jó alapelv: `workspace-write` sandbox, minimális secret-scope, védett branch, és veszélyes műveleteknél emberi approval. [Non-interactive mode](https://learn.chatgpt.com/docs/non-interactive-mode) · [CLI referencia](https://learn.chatgpt.com/docs/developer-commands?surface=cli#cli-codex-exec)

4. **Codex Cloud — felhőben futó, GitHubhoz kapcsolt feladatok.** A cloud izolált konténerbe checkoutolja a kiválasztott branchet/commitot, futtatja a setupot, majd diffet ad, amelyből PR nyitható. Ez nem a helyi gépet vezérli, hanem offloadolja a munkát. [Codex Cloud](https://learn.chatgpt.com/docs/cloud)

5. **GitHub integráció — PR review és issue/PR-alapú trigger.** GitHub-hozzáféréssel `@Codex` vagy automatikus review indítható; ez jó repo-központú távoli munkához, de nem általános gépvezérlés. [Codex GitHub integráció](https://learn.chatgpt.com/docs/third-party/github)

6. **App-server/WebSocket — saját klienshez (experimental, fejlesztői interfész).** `codex app-server --listen ws://IP:PORT`, a kliens pedig `codex --remote wss://host:port` módon kapcsolódhat. Kötelező TLS termináció és tokenes hitelesítés (`capability-token` vagy signed bearer token); auth nélküli nem-local listen veszélyes. Ez protokollintegrációhoz való, nem a Remote Control helyettesítője. [App-server CLI referencia](https://learn.chatgpt.com/docs/developer-commands?surface=cli#cli-codex-app-server)

**Ajánlott sorrend ehhez a factoryhoz:** emberi interaktív használatra Remote Control vagy VPN+SSH; automatizált `/operate`/review feladatokra `codex exec` egy szűk jogosultságú runneren; PR-folyamathoz GitHub integráció; párhuzamos, izolált munkához Codex Cloud. `danger-full-access` + approval nélküli publikus trigger nem ajánlott.

## Döntés

**REJECT** — merge/release előtt legalább a CRITICAL auth findingot, a Helm deliverable-t és kaput, valamint a valódi full-stack E2E CI kaput rendezni kell. Ezután az összes kötelező quality gate-et Dockerrel rendelkező környezetben újra kell futtatni.
