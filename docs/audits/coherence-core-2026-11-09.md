# Dokumentum–ticket koherencia: alapok, domain, biztonság

Dátum: 2026-11-09. Kizárólag dokumentum-audit; a kódot, futási állapotot és teszteredményeket nem ellenőriztem. A forrásdokumentumok implementációra vonatkozó állításait dokumentált döntésként, nem bizonyított kódállapotként kezeltem. A hivatkozások repo-relatív `fájl:sor` helyek.

## Beolvasott kör és lefedettség

A hat forrásdokumentum teljes szövegét UTF-8-ként, kezelhető adagokban olvastam. Az A/B/C/I/J/M epicek mind a 11 nem-review devtask fájlját teljesen összevetettem velük; a kapcsolódó mvp-backlog story-kat és az ADR-0003/0005/0007/0008/0010/0018/0019 döntéseket is ellenőriztem. Más epicek részletes auditja külön munkarész.

| Dokumentum | Dokumentált lefedettség a vizsgált ticketekben | Eredmény |
|---|---|---|
| `docs/product-vision.md` | C1–C5 / T-CBE-01..19 és T-CFE-01..16: feltöltés, kereshető konténer, facet, manuális korrekció; B1–B3: család és szerepkör; T-JBE-10, T-JFE-08: LocalOnly; T-MOP-01..12: helyi telepítés. UC-02/04/05/06/08 E/L/H/F/K epicekhez tartozik, ezért itt nem minősül lefedetlennek. | Fő scope lefedett; Child navigáció elavult, CORE-05. |
| `docs/architecture.md` | T-ABE-01..21: rétegek, portok, DB, auth, hibakezelés, health; T-CBE-03/07: storage és atomikus job-írás; T-AFE-01..19: shell; T-MOP-01..12: Compose és üzemeltetés. | Explicit Domain-függőségi eltérés és elavult worker-progress AC: CORE-01/06. |
| `docs/domain-model.md` | T-ABE-07, T-BBE-01..09: identitások; T-CBE-01/02/18: Document/Text/facet; T-IBE-01..08: Tag/Topic; T-JBE-01: AuditLog. NotificationFeed/PendingInvite stb. normatív sémahivatkozásait tényleges lefedettségként vettem figyelembe. | CORE-02/03/07/09; a más epicekben kezelt entitások hiánya itt nem finding. |
| `docs/database-schema.md` | A2 teljes séma-hivatkozás (`docs/mvp-backlog.md:49`), T-ABE-04..08, T-CBE-01/02, T-IBE-01..07, T-JBE-01 és kapcsolódó migrációk. | Preferencia- és invite-tárolás elavult alternatívái: CORE-02/03. Az indexek/constraint-ek minden ticketben való megismétlése nem szükséges. |
| `docs/security-privacy.md` | T-ABE-12..17; T-BBE-01..11; T-CBE-03/04/09/11/15/18; T-JBE-01..12; T-MOP-03/06..11. | Naplózási kivétel és C4 nyers audit-tartalom: CORE-09/10; Topic-policy konfliktus: CORE-08. A hivatkozott teljes biztonsági fejezeteket nem tekintem hiányzó AC-nak pusztán az ismétlés hiánya miatt. |
| `docs/coding-standards.md` | Minden BE epic baseline FULL hivatkozása; T-ABE-02/09..11/19/21, T-AFE-02/05/17..19; frontend ticketek §9/10; T-MOP-02/10/11. | A kötelező Respawn AC ellentmond a későbbi dokumentált izolációnak, CORE-04. |

Súlyosság: **magas** = biztonsági/adatvédelmi kötelezettséget feloldó ticket; **közepes** = eltérő megvalósítási szerződés vagy felhasználói viselkedés; **alacsony** = elavult eljárás/tervezési alternatíva. A findingek nem állítanak implementációs hibát.

## Konkrét eltérések és szükséges javítás

### CORE-01 — Közepes: a Domain tiltott csomagfüggőségére külön AC ad engedélyt

- **Ticket:** T-ABE-01, A1.
- **Dokumentum:** `docs/architecture.md:15` szerint a Domain „semmilyen külső csomagot” nem importál; `docs/architecture.md:41` ugyanezt zero-dependency projektként írja le.
- **Ticket-bizonyíték:** `docs/devtasks/epic-A-foundation-backend.md:43` kifejezetten engedi a `Microsoft.Extensions.Logging.Abstractions` importját, miközben a 41. sor zero-dep gráfot kér.
- **Hatás:** ugyanazon kártya két AC-ja és az architektúra nem teljesíthető ugyanazzal a csomagszabállyal. Ez explicit tiltás–engedély konfliktus, nem általános vita a tiszta segédkönyvtárakról.
- **Javítás:** a 43–44. sor kivételét törölni; a logging absztrakciót az engedélyezett Application/Infrastructure határon tartani. Domain-kivételhez külön architekturális döntés kellene.

### CORE-02 — Közepes, elavult ticket: a preferenciák sémája és alapértékei eltérnek

- **Ticket:** T-ABE-18, T-BBE-07, B3.
- **Dokumentum:** `docs/database-schema.md:36` rögzíti a user_account oszlopokat és az EscalationOptOut v2 státuszát; `docs/database-schema.md:245` email_enabled=true, a 246–247. sor NULL csendes órákat definiál. `docs/domain-model.md:23` ugyanerre mutat. B3 már kifejezett döntésként követi: `docs/mvp-backlog.md:177`.
- **Ticket-bizonyíték:** `docs/devtasks/epic-A-foundation-backend.md:249` külön entity vagy JSONB alternatívát kínál. `docs/devtasks/epic-B-users-backend.md:112` külön `user_preferences` táblát követel; a 119–121. sor EscalationOptOut-ot és eltérő defaultokat kér (email=false, 22:00–07:00).
- **Hatás:** két tárolási modell, eltérő új-felhasználói értesítési viselkedés, indokolatlan v2 funkció.
- **Javítás:** mindkét ticketet a séma v0.3 szerinti user_account oszlopokra és az ottani defaultokra igazítani; EscalationOptOut-ot post-MVP tételként jelölni. A defaultok tudatos újragondolása külön döntés, nem a régi ticket automatikus elsőbbsége.

### CORE-03 — Alacsony, elavult ticket: a meghívó tárolási döntése újra nyitottként szerepel

- **Ticket:** T-BBE-04, B2.
- **Dokumentum:** `docs/database-schema.md:935` konkrét pending_invite táblát definiál; `docs/security-privacy.md:84` erre építi a runtime allowlistet. `docs/mvp-backlog.md:159` explicit „döntés: pending_invite tábla”.
- **Ticket-bizonyíték:** `docs/devtasks/epic-B-users-backend.md:75` UserAccountInvite vagy előre létrehozott inaktív UserAccount közti architect-döntést kér, és a 80. sor feltételessé teszi a migrációt.
- **Hatás:** egy lezárt döntés újranyitása szükségtelen, egymástól eltérő adatmodellt eredményezhet.
- **Javítás:** az alternatívákat pending_invite implementációs hivatkozásra cserélni; a migrációt a meglévő séma aktuális állapotának megfelelően kezelni.

### CORE-04 — Közepes, elavult ticket: kötelező Respawn versus dokumentált közös fixture

- **Ticket:** T-ABE-21.
- **Dokumentum:** `docs/coding-standards.md:381` a tényleges izolációs stratégiát normatívan részletezi: egy közös konténer; `docs/coding-standards.md:389` nincs tesztek közötti tisztítás; a 400–402. sor Respawnt későbbi, flaky esetben választható opciónak hagyja.
- **Ticket-bizonyíték:** `docs/devtasks/epic-A-foundation-backend.md:288` checkboxos AC: „Respawn adatbázis tisztítás minden teszt előtt.”
- **Hatás:** a fixture-készítés elfogadási feltétele kizárja a dokumentált izolációt; nem opcionális mintakódról van szó.
- **Javítás:** az AC-t közös fixture + egyedi tesztadatok + teljes-tábla-függő assertionök kerülése szabályra cserélni. Respawn külön, feltételes fejlesztési döntés maradjon.

### CORE-05 — Közepes, ADR-rel elavult ticket: Child navigációból hiányzik a Documents és Notes

- **Ticket:** T-BFE-08.
- **Dokumentum:** `docs/product-vision.md:69` körüli szerepkörmátrix ADR-0007-re utal; az explicit UI-döntés `docs/decisions/ADR-0007-child-szerepkor-rbac.md:33`: Dashboard / Documents(read-only) / Notes(read-only) / Reminders / Search / saját Settings.
- **Ticket-bizonyíték:** `docs/devtasks/epic-B-users-frontend.md:104` a Child menüjét „csak Dashboard, Reminders, Search, Settings” listára korlátozza; a 105. sor a Documents és Notes elemet Adult-tól engedi.
- **Hatás:** a hozzá kötött tartalmak támogatott olvasási felülete nem érhető el a tervezett navigációból.
- **Javítás:** az ADR szerinti két read-only menüpontot felvenni, szerkesztő és Suggestions akciókat továbbra is elrejteni. A korábbi AC elavult; nem új jogosultságbővítési igény.

### CORE-06 — Közepes, ADR-rel elavult ticket: worker-feldolgozási állapot SignalR-követelménye

- **Ticket:** T-CFE-02, T-CFE-08, T-CFE-15 és C epic DoD.
- **Dokumentum:** `docs/architecture.md:552` worker push helyett polling/refresh; `docs/decisions/ADR-0008-workers-realtime-jelzes.md:25` a document processing progress nem valós idejű, időzített frissítéskor látható. Az Api-oldali push külön továbbra is érvényes (ADR 29–30. sor).
- **Ticket-bizonyíték:** `docs/devtasks/epic-C-documents-frontend.md:47` progress eventet kér; 114. sor SignalR refresh; 177–184. sor külön worker-progress/processed/failed eseményekre épülő task; 214. sor real-time státusz a DoD-ban.
- **Hatás:** a kártya olyan worker-esemény kézbesítését várja el MVP-ben, amelyet az elfogadott ADR kifejezetten elhagy.
- **Javítás:** worker státuszok polling/refresh AC-ja és arra illesztett UI-teszt; SignalR maradhat Api-oldali eseményekhez. A cross-process push post-MVP, nem hiányzó MVP implementáció.

### CORE-07 — Közepes: a több facetet engedő domainhez egyetlen facetet megjelenítő UI tartozik

- **Ticket:** T-CFE-09, C3.
- **Dokumentum:** `docs/domain-model.md:735` indoklása explicit: ugyanaz a dokumentum egyszerre számla és garancia is lehet, külön 1:1 táblákkal; `docs/mvp-backlog.md:231` aggregált részletes válasz minden adatot ad.
- **Ticket-bizonyíték:** `docs/devtasks/epic-C-documents-frontend.md:125`: „Facet form: a Document típusától függően egyik renderelt.”
- **Hatás:** számla+garancia dokumentum egyik facetje nem jeleníthető meg a ticket szó szerinti elfogadásával; a domain nem vezet be kizárólagos Document típust e célra.
- **Javítás:** valamennyi létező/hozzáférhető facet külön blokkban vagy tabon legyen elérhető; AC és komponens-teszt a kettős facet esetre.

### CORE-08 — Közepes: Topic írási jogosultság eltér a normatív RBAC-mátrixtól

- **Ticket:** T-IBE-04 (és a hozzá igazodó T-IFE-05/06), I2.
- **Dokumentum:** `docs/security-privacy.md:125` saját mátrixát normatívnak jelöli; `docs/security-privacy.md:140` Tag/Topic módosítást Adultnak is engedélyez.
- **Ticket-bizonyíték:** `docs/devtasks/epic-I-tags-topics-backend.md:57` CRUD admin-only (`RequireAdmin`). A magasabb szintű I2 is admin szerkesztést említ (`docs/mvp-backlog.md:817`, 822), de nem mondja ki az Adult kizárását.
- **Hatás:** közvetlen policy-konfliktus; a devtask szigorúbb az explicit normatív jogosultságnál.
- **Javítás:** az Adult írási engedélyt követni a ticketben, vagy az admin-only termékdöntést külön rögzíteni és a normatív mátrixot is módosítani. Ezt nem szabad pusztán frontend-elrejtéssel eldönteni.

### CORE-09 — Magas: érzékeny command teljes audit-kihagyására ad engedélyt a ticket

- **Ticket:** T-JBE-03, J1.
- **Dokumentum:** `docs/domain-model.md:531` minden írási művelet naplózását kéri. `docs/security-privacy.md:224` létrehozás/módosítás/törlés auditját írja elő, a 234–239. sor csak érzékeny tartalom logolását tiltja. `docs/mvp-backlog.md:837` minden domain/security event naplózandó.
- **Ticket-bizonyíték:** `docs/devtasks/epic-J-audit-admin-backend.md:53`: „Sensitive command kihagyható ([NoAudit] attribute).”
- **Hatás:** a tartalom-redakció helyett maga az érzékeny üzleti/biztonsági esemény tűnhet el a naplóból.
- **Javítás:** az AC ne engedjen teljes audit-kihagyást érzékenység miatt; az esemény minimális metaadatai megmaradjanak, a payload redakciója/allowlistje kövesse a security 5.3-at. Esetleges duplikált automatikus audit-kihagyás csak igazolt, külön domain-audit mellett engedhető, ezt explicitté kell tenni.

### CORE-10 — Magas, elavult story-alternatíva: nyers OCR szöveg audit logba menthető

- **Ticket/story:** C4; kapcsolódó végrehajtó ticket T-CBE-13.
- **Dokumentum:** `docs/security-privacy.md:238` tiltja a teljes rekordtartalom audit details mezőbe kerülését; `docs/coding-standards.md:313` ugyanezt a prompt/dokumentumtartalomra részletezi. A választott tárolás `docs/database-schema.md:19` és 367: original_content.
- **Ticket-bizonyíték:** `docs/mvp-backlog.md:250` az OriginalContent mellett továbbra is megengedi az „vagy audit logban” alternatívát. A részletes `docs/devtasks/epic-C-documents-backend.md:184` már helyesen original_content-be ment.
- **Hatás:** a magasabb szintű story visszavezethet egy tiltott, érzékeny tartalmat duplikáló megoldást; a részletes ticket követése ezt elkerüli.
- **Javítás:** a C4 story audit-log alternatíváját törölni; eredeti szöveg kizárólag OriginalContent-ben, auditban metaadat/diff a tartalom nélkül. A részletes ticketet nem kell emiatt újratervezni.

### CORE-11 — Alacsony, ADR-rel elavult story: login redirect-URI infrastruktúra

- **Ticket/story:** A3; kapcsolódó T-ABE-12/15, T-AFE-08.
- **Dokumentum:** `docs/security-privacy.md:74` id_token POST login; `docs/decisions/ADR-0005-auth-flow-id-token.md:42` loginhoz csak Authorized JavaScript origins kell, redirect URI csak Gmail-connecthez.
- **Ticket-bizonyíték:** `docs/mvp-backlog.md:81` Google authentication handler setupot, a 85–86. sor auth story alatt dev/staging/prod redirect URI-kat kér. Ezzel szemben a részletes `docs/devtasks/epic-A-foundation-frontend.md:112` már a helyes id_token callback → POST folyamatot követi.
- **Hatás:** elavult infrastruktúra-utasítás; a részletes A taskokkal nem konzisztens.
- **Javítás:** A3 infrastruktúra-feladatát JavaScript origin beállításra cserélni; authorization-code callbacket kizárólag K1 Gmail integrációra hivatkozva megemlíteni.

## Ellenőrzött, nem eltérésként kezelt pontok

- A teljes séma A2-beli hivatkozása és a feature-specifikus migrációk együtt lefedettséget jelentenek; az A epicben nem felsorolt későbbi táblákból önmagában nem következik hiány.
- A LocalOnly admin read-only állapot konzisztens: `docs/security-privacy.md:367`, T-JBE-10 (`docs/devtasks/epic-J-audit-admin-backend.md:121`), T-JFE-08 (`docs/devtasks/epic-J-audit-admin-frontend.md:91`).
- A health readiness AI nélkül is 200: `docs/architecture.md:590` és T-ABE-20 (`docs/devtasks/epic-A-foundation-backend.md:276`) összhangban vannak.
- A Compose-szállítás és a Helm hiánya az elfogadott ADR-0010 szerint szándékos termékkivétel, nem hiányzó M-ticket (`docs/decisions/ADR-0010-compose-first-helm-kivetel.md:20`).
- A backup titkosítását nem minősítettem hiánynak azért, mert T-MOP-07 csak retention/manifest AC-kat ismétel: teljes security baseline-ja van, K3 explicit age-követelményt tartalmaz (`docs/mvp-backlog.md:923`), és a task másik epic scripts ticketjére is hivatkozik.
- T-JBE-09 kézi retry Queued állapota nem az automatikus Failed-retry scheduler szemantikája; ezért az `architecture.md:363` és a kézi retry AC közti különbségből nem állítottam ellentmondást.
- ADR-0018 DRAFT, és más tesztrétegre hivatkozik; az A epic mock OAuth tesztjeit emiatt nem minősítettem elavultnak. ADR-0019 fotózott dokumentum C4 kártyája nem azonos az MVP-backlog C4 manuális szövegkorrekció story-val.

Összesen: 11 bizonyított dokumentum–ticket/story eltérés (2 magas, 7 közepes, 2 alacsony). A javítási irány a dokumentumok és ticketek összhangba hozása; nem következik belőle automatikusan kód-, DB- vagy jogosultságmódosítás.

## Függelék A — Telepítési dokumentumok és K/M kártyák

Kiegészítő scope: teljes `docs/DELIVERY.md` (792 sor), teljes `docs/deploy-raspberry-pi.md` (391 sor), teljes `docs/devtasks/epic-K-integrations-backend.md` és a fent olvasott M-epic. A runbook-parancsokat nem futtattam; az eltérések kizárólag szöveges szerződések összevetéséből származnak.

| Dokumentum | Lefedettség | Eredmény |
|---|---|---|
| `docs/DELIVERY.md` | T-MOP-01/03/06..12; T-KBE-02/07/10..12. Telepítés, CA telepítése négy kliensrendszerre, login, backup, logolás és incidensfejezet mind jelen van. | CORE-A01/A02: restore és titkosítás eltérő vállalása. A login troubleshooting az ADR-0005 előtti flowt őrzi: CORE-11 kiterjesztés. |
| `docs/deploy-raspberry-pi.md` | M1/M2/M3/M4 általános telepítési témák; ADR-0010:21 explicit RPi változat. A dokumentum a TLS/OAuth/backup részeket DELIVERY-re delegálja, ez lefedettség. A cross-build és osztott topológia nincs külön nevesítve a régi M taskokban; ezt önmagában nem tekintem hiánynak. | CORE-A03: a verzió-/platformvállalás nincs szinkronban a ticket baseline-jával. |

### CORE-A01 — Magas: a kötelező staging restore drill helyett hash-ellenőrzést ad a runbook

- **Ticket:** T-MOP-09, T-KBE-12, K3/M4.
- **Ticket-bizonyíték:** `docs/devtasks/epic-M-deploy-ops.md:121`: havi rutin, staging restore; `docs/devtasks/epic-K-integrations-backend.md:141`: backup → restore staging-be → adat egyezik. A forráskövetelmény `docs/security-privacy.md:518` külön DB-re történő tényleges visszaállítást kér.
- **Dokumentum-bizonyíték:** `docs/DELIVERY.md:307` havi restore drill fejezetében a 312–315. sor csak `--verify-only` hash-ellenőrzést mutat. A másik, „Restore staging környezetre” című rész (`docs/DELIVERY.md:534`) a 539–546. sorban a normál stack leállítását és `family-os_pgdata` törlését írja, külön staging projekt/volume nélkül.
- **Hatás:** az eljárás szövege nem bizonyít visszaállíthatóságot, illetve a stagingként címkézett másik út a normál adatvolume eltávolítását kéri. Ez runbook–AC eltérés, nem a restore script kódjának minősítése.
- **Javítás:** izolált Compose projekt/DB/volume használatával tényleges staging restore és adatellenőrzés; a verify-only csak előellenőrzés legyen. A staging példában az éles volume törlését ki kell venni.

### CORE-A02 — Közepes: a backup titkosítás kötelező AC-ból opcionális setup lett

- **Ticket:** T-KBE-10/11, K3; kapcsolódó T-MOP-07/09.
- **Ticket-bizonyíték:** `docs/devtasks/epic-K-integrations-backend.md:125` explicit `pg_dump -Fc | age -r <pubkey>` titkosított kimenet, 134. sor decrypt → restore. `docs/security-privacy.md:292` ugyancsak titkosított backupot ír elő.
- **Dokumentum-bizonyíték:** `docs/DELIVERY.md:47` age opcionális; 85–86. sor a titkosítást későbbre hagyja üres BACKUP_AGE_PUBKEY mellett, 281. sor alap példája plaintext dump.
- **Hatás:** a telepítési szerződés szerint a titkosítás elhagyható, a kártya szerint a backup eleve titkosított. Ebből nem állítom, hogy a script ténylegesen melyiket teszi.
- **Javítás:** az éles backuphoz kötelező kulcsbeállítás és titkosított restore-minta a runbookban; ha a titkosítatlan mód tudatos kivétel, azt külön döntés és a security/K3 AC összehangolása rögzítse.

### CORE-A03 — Közepes, elavult runbook: .NET 8 platformbizonyíték a .NET 10 baseline mellett

- **Ticket:** T-ABE-01/A1 és T-MOP-01/M1 (mindkettő coding-standards FULL baseline: `docs/devtasks/epic-A-foundation-backend.md:4`, `docs/devtasks/epic-M-deploy-ops.md:4`).
- **Irányadó dokumentum:** `docs/coding-standards.md:41`, `docs/architecture.md:137`: .NET 10 LTS / net10.0.
- **Eltérő dokumentum:** `docs/deploy-raspberry-pi.md:40` és 41. sor kizárólag .NET SDK/ASP.NET 8.0 image-ek 2026-07-02-i platformellenőrzésére épít; a 48–50. sor ezt használja a jelenlegi api/workers 32 bites futtathatóságának indokaként.
- **Hatás:** a ticket baseline-ja és a szállítási dokumentum kompatibilitási bizonyítéka más runtime-verzióról szól. Nem állítom, hogy a .NET 10 ARM/v7 támogatott vagy nem támogatott; ebben az auditban nem történt image/web/kódellenőrzés.
- **Javítás:** a platformmátrixot az alkalmazandó .NET 10 image-ekre validálni, és a 32 bites támogatási vállalást ennek megfelelően frissíteni; a régi 8.0 mérés maradhat dátumozott történeti adat.

**CORE-11 kiterjesztés:** T-MOP-09 runbook AC-ja (`docs/devtasks/epic-M-deploy-ops.md:119`) mellett `docs/DELIVERY.md:692` még `/api/v1/auth/google/callback` login troubleshootingot kér. Ez az ADR-0005-tel és a már helyes T-AFE-08 id_token POST utasításával ütközik. Ugyanaz az elavult auth-flow, ezért nem külön finding; a runbook hibaelhárítását is origin/id_token alapúra kell igazítani, Gmail callbacket elkülönítve.

## Függelék B — Fable review források és Sonnet implementációs kártyák

Teljesen beolvasva: `docs/fable_review/01-code-review-teendok.md`, `02-doksik-vs-kod.md`, és `docs/fable_review_sonnet_implement/` azonos nevű két fájlja, továbbá a globális `00-README-sonnet-utasitasok.md`. A 03-as csomag D2/D3 kereszthivatkozását célzottan ellenőriztem. A review-dokumentumok kódról tett állításait itt nem ellenőriztem újra; ez követelmény → végrehajtókártya audit.

| Forrásdokumentum / tételek | Végrehajtókártya | Lefedettség |
|---|---|---|
| review 01 §1.1, 1.2, 1.3, 1.4 | implement 01 T2, T1, T3, T4 | Middleware-sorrend, csak 2xx cache, TTL, bukó tesztek javítása, Production tiltás, allowlist, admin-role tiltás, DRAFT ADR, DP perzisztencia/titkosítás és legacy stratégia szerepel. |
| review 01 §2.1..2.5 | implement 01 T5..T9 | Role/timezone, rate limit, audit JSON, kötelező secret, opcionális revoked cache lefedett; a cache opcionális marad. T6 számlálókulcs-eltérés CORE-B01. |
| review 02 S1..S4, A1, A11 | implement 02 WP-B táblázat → implement 01 T4/T6/T2 | A kereszthivatkozás tényleges lefedés, nem hiányzó kártya. |
| review 02 S5/S6 | B-S5 / C-S6 | Insert-only DB-védelem és seed kivétel; retention post-MVP döntés. A forrás által engedett két út egyikének választása nem ellentmondás. |
| review 02 A2/A4/A5/A6/A7/A9/D1 | A-DOC | Doksiigazítás és archiválás explicit. |
| review 02 A3/A8/A10/R1 | C-A3/C-A8/C-A10/C-R1 | Version endpoint, stabil admin OpenAPI, nem perzisztáló settings őszinte válasza, catch-up opció. C-A10 UI-szövege CORE-B02. |
| review 02 D2/D3 | implement 03 TD5 + implement 01 T3 | A 02-es fájl 265–266. sora továbbdelegál; `docs/fable_review_sonnet_implement/03-doksik-vs-tesztek.md:220` explicit D2/D3 lezárás, 241. sor ADR-0018 hivatkozás. Nem hiány. |

### CORE-B01 — Közepes: a login IP-tiltást e-mail+IP számlálóra szűkíti a kártya

- **Ticket:** implement 01 / T6; review 01 §2.2 és review 02 S2.
- **Forrás:** `docs/fable_review/01-code-review-teendok.md:101` a security 3.4 szerinti failed-login throttlingot kéri; `docs/fable_review/02-doksik-vs-kod.md:31` 5 hiba/10 perc → 15 perc tiltás. Az irányadó pontos kulcs `docs/security-privacy.md:113`: auditból számolt hibák után IP-tiltás.
- **Ticket-bizonyíték:** `docs/fable_review_sonnet_implement/01-code-review-teendok.md:256`–259 e-mail+IP kulcsú memóriabeli számlálót ír elő, miközben a 244. sor a forrás számának beváltását ígéri.
- **Hatás:** ugyanarról az IP-ről váltogatott e-mailcímekre a két leírás eltérő tiltási viselkedést ad; a per-IP összesítés nincs előírva a kártyában.
- **Javítás:** az IP-szintű aggregált tiltás legyen megőrizve, opcionálisan mellette e-mail+IP finomabb védelem; vagy az eltérő throttling-szemantikát külön biztonsági döntésben rögzíteni. A tároló memóriára cserélése is explicit dokumentálható, de ez a finding elsődlegesen a tiltás hatóköréről szól.

### CORE-B02 — Közepes: a no-op settings javítókártya újraindítás utáni alkalmazást ígér mentés nélkül

- **Ticket:** implement 02 / C-A10; review 02 A10.
- **Forrás:** `docs/fable_review/02-doksik-vs-kod.md:59` a no-op sikerjelzést jelöli hibának, döntést kér tényleges perzisztencia vagy a tényleges korlátok jelzésére.
- **Ticket-bizonyíték:** `docs/fable_review_sonnet_implement/02-doksik-vs-kod.md:204`–206 kizárja a perzisztenciát, 214–217 `applied:false`-t ír elő; a 219–220. sor UI-szövege mégis „A módosítás újraindítás után érvényesül”, miközben 228. sor tiltja az env-olvasás átírását is.
- **Hatás:** a user a beküldött módosítás restart utáni életbe lépését várhatja, pedig a kártya semmilyen mentést nem enged. Ez szövegileg nem teljesíti saját „nem állít hamis sikert” AC-ját (227. sor).
- **Javítás:** egyértelmű UI/DTO szöveg: a kérés nem mentett semmit; a kívánt env-változókat az adminnak külön kell átállítania, majd újraindítani. A runtime mentés továbbra is későbbi kártya.

A függelékek 5 új findinget adnak (1 magas, 4 közepes). A teljes fájl így **16 egyedi eltérést** tartalmaz: **3 magas, 11 közepes, 2 alacsony**; CORE-11 runbook-kiterjesztése nincs kétszer számolva.
