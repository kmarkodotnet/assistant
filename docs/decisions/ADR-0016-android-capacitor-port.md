# ADR-0016 — Android-port: Capacitor, session-stratégia, hálózat/TLS

- Státusz: **ELFOGADVA** — K1 kapu teljesítve: jóváhagyta a termékgazda
  (kmarko.net@gmail.com), 2026-12-29. Hatókör: Capacitor, csak Android, sideload
  (QR), poll-alapú értesítés, LAN-only. A fizikai eszközös spike-ok (M0.1–M0.4)
  jegyzőkönyve ettől függetlenül kitöltendő; eredményük az ADR-t pontosíthatja
  (pl. qa-stream transport), de a technológiai döntést nem nyitja újra.
  (Kapuk: [08-android-port-terv-full.md §3](../fable_review_sonnet_implement/08-android-port-terv-full.md#3-emberi-kapuk-négy-kapu))
- Dátum: 2026-12-29
- Döntéshozó (javaslattevő): frontend-dev agent (M0/M1 kártya,
  `feature/android-m1-scaffold`) — **az elfogadás kmarko.net@gmail.com dolga**
- Kapcsolódó: ADR-0003 (mobil csak LAN — VÁLTOZATLAN), ADR-0008 (workers
  realtime), [08-android-port-terv-full.md](../fable_review_sonnet_implement/08-android-port-terv-full.md)

## Kontextus

A Family OS webes Angular-kliense mellé natív Android-csomagot kell adni,
hogy a családtagok mobilon is (kamera-feltöltés, értesítés, offline-jelzés)
használhassák az appot. A döntés előtt tisztázni kellett: natív
újraírás vs. hibrid héj; hogyan tartja a natív kliens a backend
session-cookie-ját; mi a kanonikus hosztnév és a TLS-tanúsítvány SAN-tartalma;
hogyan viselkedik a streamelt Q&A (SignalR) WebView alatt; és hogyan jut be a
belső CA a natív kliensbe anélkül, hogy a disztribúció hamis biztonságérzetet
adna.

Ez az ADR a **08-android-port-terv-full.md 2. szakaszában** (zárt döntések)
rögzített választásokat dokumentálja formálisan, az M0 spike-eredményekkel
együtt. **A spike-ok (M0.1–M0.4) fizikai Android-eszközön, emberi
közreműködéssel futtatandók** — ez a DRAFT a döntéseket és azok indoklását
rögzíti előre, hogy a spike-ok futtatói pontosan tudják, mit kell igazolniuk.
Az ADR-t a termékgazda 2026-12-29-én a spike-ok előtt fogadta el (K1), azzal,
hogy a spike-jegyzőkönyvek utólag kerülnek be, és csak a részleteket (transport,
névfeloldás) pontosíthatják.

## Döntés

### 1. Technológia: Capacitor

**Capacitor** (nem natív Kotlin/Jetpack Compose újraírás, nem React
Native/Flutter). Indok: ~95% kódújrafelhasználás a meglévő Angular-klienssel;
a natív Google Sign-In (Credential Manager) és a Camera/Network/App pluginok
hivatalos Capacitor-csomagként elérhetők; a belső CA a `networkSecurityConfig`
XML-lel kezelhető natív módosítás nélkül.

### 2. Session-stratégia: A opció — `@capacitor/http` natív cookie-jar

A natív HTTP-réteg a **`@capacitor/http`** (CapacitorHttp) pluginra épül,
amely saját, perzisztens cookie-jart tart a WebView-tól függetlenül. Ez
**nulla backend-változást** igényel: a `__Host-family-os-session` (Secure,
HttpOnly, SameSite=Lax, 30 napos sliding) cookie-t a jar ugyanúgy tartja, mint
egy böngésző. Elvetett alternatíva: egyedi token-alapú (Bearer) session a
natív kliensen — elvetve, mert az a backend auth-rétegének módosítását
igényelné (ADR-0016 ütközne a "nulla-backend-változás" elvvel, lásd
08-terv A3/A4).

### 3. Kanonikus hosztnév és TLS SAN

A **kanonikus hosztnév `family-os.local`** marad az egész stackre nézve
(mDNS-kompatibilis névtér, szemben a `.lan`-nal) — ugyanakkor a
`scripts/init-tls-ca.sh` SAN-generálása **kompatibilitásból** mindkét nevet
(`family-os.local` ÉS `family-os.lan`) felveszi, plusz `localhost`,
`127.0.0.1`, és egy opcionális, env-ből (`LAN_IP`) átadott statikus LAN-IP-t.
Indok: a meglévő hívók (pl. a CI `playwright-fullstack` jobja
`./scripts/init-tls-ca.sh localhost`-tal) ne törjenek, miközben az új,
Android-kompatibilis névfeloldás is elérhető legyen. A statikus/DHCP-foglalt
LAN-IP-t a SAN-ba az üzemeltető adja meg — az NsdManager (M3, mDNS-felderítés)
IP-címet ad vissza, és ha az app IP-re csatlakozik, a SAN-nak tartalmaznia
kell azt.

### 4. Beégetett CA elhagyva

A terjesztett APK **nem tartalmaz beégetett (`@raw`) CA-tanúsítványt.** A
`network_security_config.xml` kizárólag `src="user"` és `src="system"`
trust-anchort enged — ezt a `<base-config>` írja elő, tehát MINDEN
kapcsolatra érvényes, nem csak a `family-os.local` (és aldomain) domainre:
a fő útvonal a feloldott LAN-IP-re kötő kapcsolat (mDNS→IP, kézi IP,
QR-flow), amire domain-config önmagában nem vonatkozna, a felhasználó által
telepített CA mégis érvényes kell legyen. Indok:
egyetlen CI-ból épülő APK nem tartalmazhatná minden háztartás saját,
`init-tls-ca.sh`-sal generált CA-ját — egy beégetett, közös CA hamis
biztonságérzetet adna (bármelyik APK-példány bármelyik család szerverét
"megbízhatónak" látná). A család a saját CA-ját egyszer, user-cert útként
telepíti az eszközre (Beállítások → Biztonság → Tanúsítvány telepítése).

### 5. SignalR a natív úton: LongPolling/SSE + REST-fallback, best-effort

A `/hubs/qa-stream` (az egyetlen ma fogyasztott hub) natív kapcsolata
**LongPolling/SSE** transportot használ (nem WebSocket) — a WebView alatti
SignalR-JS kliens a WS-handshake-en nem enged egyéni cookie-fejlécet, így a
session-cookie-t csak a sima HTTP-fejlécen vivő transport jöhet szóba, amit a
CapacitorHttp jar visz. Ha ez a transport sem áll össze fizikai eszközön
(M0.4 spike), a `QaStreamService` **már ma is REST-fallbackre esik** hiba
esetén — ezt a meglévő fallbacket fogadjuk el natív végállapotnak, nem építjük
újra. A streamelt Q&A ezért **best-effort**: a nem-streamelt REST-válasz az
elfogadási minimum, a stream hiánya natívon nem számít hibának.

### 6. Értesítés-mechanizmus: előtér-poll-loop

Mivel a `NotificationsHub`-ot a frontend ma egyáltalán nem fogyasztja (csak a
qa-stream hubot), az Android-kliens értesítése **nem** új hub-integrációval,
hanem egy **előtér-poll-loop**-pal (`getUnreadCount`, 60 mp-enként,
háttérben leáll) készül. FCM/push szolgáltatás **tilos** (privacy-elv, ADR-0003
"csak LAN" szellemében — külső push-relay publikus internetkapcsolatot
igényelne).

### 7. Terjesztés: sideload APK

Play Store **nem cél** (családi kör, ADR-0003 LAN-only elv). A debug-APK a
CI-ból artifactként tölthető le (M1.4); a release-APK a szerver
`/downloads/` végpontjáról, QR-kóddal telepíthető (09-terv birtokolja az
útvonalat).

## Spike-eredmények (kitöltendő — a döntés ELŐFELTÉTELE az Elfogadáshoz)

> **Ezt a szakaszt fizikai Android-eszközön futtatott spike után, EMBER tölti
> ki.** Az ADR csak ezután léphet DRAFT → Elfogadva állapotba (K1).

### Spike-jegyzőkönyv sablon

```markdown
#### M0.1 — Névfeloldás + CA fizikai eszközre
- Dátum / eszköz (gyártó, modell, Android-verzió):
- Szerver statikus/DHCP-foglalt LAN-IP:
- `./scripts/init-tls-ca.sh` hívás (hostname + LAN_IP env):
- CA telepítve user-cert úton? (igen/nem, hiba esetén részletek):
- PASS/FAIL: `GET https://<ip>/healthz/ready` 200, TLS-hiba nélkül?
- Megjegyzés:

#### M0.2 — Capacitor hello-world
- Dátum / eszköz:
- PASS/FAIL: dokumentumlista-oldal betölt az appban (session nélkül, csak elérés)?
- Megjegyzés:

#### M0.3 — Natív Google Sign-In
- Dátum / eszköz:
- Android OAuth-kliens SHA-1 regisztrálva (debug-keystore)? (K2 — lásd 08-terv M0-b)
- `serverClientId` = web client ID (A4)? Ellenőrizve `GET /api/v1/auth/config`-ból?
- PASS/FAIL: Credential Manager → idToken → `POST /api/v1/auth/login/google` →
  session-cookie a jarban → `GET /auth/me` 200?
- Hiba esetén: `aud` ellenőrizve (NEM a backendet gyanúsítva, A4 szerint)?
- Megjegyzés:

#### M0.4 — qa-stream SignalR spike
- Dátum / eszköz:
- Transport: LongPolling/SSE, skipNegotiation:false
- PASS/FAIL: streamelt Q&A-token megérkezik?
- FAIL esetén: REST-fallback aktiválódott? (ez NEM blokkoló — lásd 5. döntés)
- Megjegyzés:

#### Döntési fa eredménye
- M0.3 login: OK / NEM OK (ha NEM OK → emberi döntés szükséges, ÁLLJ MEG)
- M0.4 qa-stream: OK (LongPolling/SSE teljes) / REST-fallback (nem blokkoló)
- Végső irány: A opció [teljes / REST-fallbackkel] — rögzítve ebben az ADR-ben.
```

## Alternatívák

- **React Native / Flutter újraírás:** elvetve — nulla kódújrafelhasználás a
  meglévő Angular-kliensből, hónapokkal hosszabb átfutás.
- **B opció (session): remote/custom token-alapú auth:** elvetve — backend
  auth-réteg módosítását igényelné, sérülne a nulla-backend-változás elv.
- **WebSocket + egyéni header-injektálás a natív rétegen:** elvetve (D1,
  08-terv 5. szakasz) — napos kísérletezést igényelne kétes sikerrel; a
  meglévő REST-fallback ugyanazt az üzleti célt olcsóbban eléri.
- **Beégetett, közös CA a disztribúcióba:** elvetve (D2) — hamis
  biztonságérzet, lásd 4. döntés indoklása.
- **FCM/push értesítés:** elvetve — ADR-0003 privacy/LAN-only elvével
  ütközik (külső relay-szerver kellene).

## Következmények

- `scripts/init-tls-ca.sh` SAN-generálása bővült (lásd M0.1) — visszafelé
  kompatibilis, a meglévő hívók (CI) változatlanul működnek.
- A natív Android-projekt (`frontend/android/`) és a `PlatformService`
  mögötti platform-elágazás (M1) erre az ADR-re épül; a base-URL abszolutizálás
  helye (interceptor-lánc vége) az 5. döntésből következő X5-feloldás.
- A streamelt Q&A natívon best-effort — a terméktámogatás ezt kommunikálja a
  DELIVERY.md-ben (nem hiba, ha a stream helyett REST-válasz érkezik).
- Amíg ez az ADR DRAFT, az M1 kódszintű munka folytatható (nem blokkolt), de
  **fizikai eszközön való igazolás, Google OAuth-kliens regisztráció (K2) és
  a release-folyamat (M2+) nem indulhat** az elfogadás előtt.
- Ha a spike-ok bármelyike a döntési fa "NEM OK" ágára fut (pl. az M0.3
  login audience-probléma), ez az ADR-t újra kell nyitni, és a döntést a
  felhasználóval kell egyeztetni — nem a subagent dönt helyette.
