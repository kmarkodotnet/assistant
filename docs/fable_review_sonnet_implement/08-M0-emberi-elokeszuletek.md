# M0 — Emberi előkészületek checklist (amit NEKED kell megtenned)

> Státusz: OPERATÍV CHECKLIST · Dátum: 2026-07-18
> Cél: az [`08-android-port-terv-full.md`](08-android-port-terv-full.md) **M0** mérföldköve
> csak akkor futtatható (spike PASS-kritériumokkal), ha az alábbi emberi/fizikai
> előfeltételek megvannak. Egy subagent ezeket **nem tudja elvégezni** — hardvert,
> hálózati konfigot és külső fiók-regisztrációt igényelnek.

A ✅ = elvégezhető most (M1 folyamatban); ⏳ = az M1 debug-buildje UTÁN (kell a `signingReport`).

---

## 1. Hálózat — statikus szerver-IP és névfeloldás ✅

Az M0.1 névfeloldása a `family-os.local` + fix LAN-IP kombináción áll.

- [ ] **Adj a szervernek statikus vagy DHCP-foglalt LAN-IP-t** (pl. `192.168.1.50`).
      A router admin-felületén foglald le a szerver MAC-címéhez. **Ez kötelező** — DHCP-nél
      változó IP mellett a cert SAN elavulna (lásd M3-b).
- [ ] Jegyezd fel az IP-t: `SZERVER_IP = __________________`
- [ ] (Opcionális, de ajánlott) a router DNS-ében vegyél fel egy `family-os.local`
      A-rekordot a `SZERVER_IP`-re, ha a routered támogatja — így a névfeloldás
      mDNS nélkül is stabil.

---

## 2. TLS-tanúsítvány — SAN bővítése ✅

A jelenlegi `scripts/init-tls-ca.sh` a cert SAN-jába csak `127.0.0.1`-et tesz. Az M0-hoz és
M3-hoz a SAN-nak tartalmaznia kell a hosztnevet ÉS a LAN-IP-t.

- [ ] Nézd meg a `scripts/init-tls-ca.sh`-t, és a szerver-cert SAN-ját állítsd erre:
      ```
      DNS:family-os.local, DNS:localhost, IP:127.0.0.1, IP:<SZERVER_IP>
      ```
      (Ez az egyetlen script-módosítás, amit érdemes már most megtenni; a full-terv 2. táblája
      szerinti kanonikus hosztnév `family-os.local`, NEM `.lan`.)
- [ ] Generáld újra a CA-t + szerver-certet a módosított scripttel.
- [ ] Indítsd újra az nginx-et az új certtel; ellenőrizd böngészőből:
      `https://family-os.local` (vagy `https://<SZERVER_IP>`) → érvényes TLS a CA telepítése után.

> Megjegyzés: a **beégetett CA elhagyva** (D2-döntés) — a terjesztett APK csak a
> user-telepített CA-t használja. Neked a saját CA-dat kell a telefonra telepítened (3. pont).

---

## 3. Fizikai teszt-eszköz + CA-telepítés ✅

Az M0.2/M0.3 fizikai eszközön (vagy Google Play Services emulátoron) fut.

- [ ] **Fizikai Android-eszköz** (Android 10+), VAGY egy **Google Play Services** system
      image-es emulátor (AOSP image NEM jó a Credential Manager loginhoz).
- [ ] **Telepítsd a CA-t a készülékre** (user-cert út — ez a termék-út is):
      - másold a `family-os-ca.crt`-t az eszközre (letöltés/USB),
      - Beállítások → Biztonság → Titkosítás → **Tanúsítvány telepítése → CA-tanúsítvány**.
      - (Emulátoron: `adb push family-os-ca.crt /sdcard/Download/`, majd ugyanez a menü.)
- [ ] Ellenőrizd: az eszköz böngészőjéből `https://<SZERVER_IP>/healthz/ready` → 200, TLS-hiba nélkül.

---

## 4. Google Cloud Console — Android OAuth-kliens (K2 kapu) ⏳

Ez az M0.3 (natív Google Sign-In) előfeltétele. **Csak az M1 debug-buildje után teljes**,
mert kell hozzá a debug-keystore SHA-1-je.

- [ ] Nyisd meg a projektet a Google Cloud Console-ban (ugyanaz, ahol a **web client ID**
      él — `Auth:GoogleClientId`).
- [ ] **Web client ID:** hagyd változatlanul. A natív modul ezt fogja `serverClientId`-ként
      használni (így lesz az idToken `aud`-ja a meglévő web client ID — a backend NEM változik).
- [ ] **Új Android OAuth-kliens** létrehozása:
      - Csomagnév: `hu.familyos.app`
      - **SHA-1 ujjlenyomat:** az M1 után futtasd a projektben:
        `cd frontend/android && ./gradlew signingReport` → másold ki a **debug** variant SHA-1-jét.
      - `DEBUG_SHA1 = __________________________________`
- [ ] **Consent screen:** ha „Testing" státuszú (családi appnál valószínű), add hozzá a
      teszt-userek e-mail-címeit az **allowlisthez** (minden családtag, aki tesztel), különben
      a login még az app előtt elhasal.

> A **release** SHA-1 (K4 kapu) csak az M8 keystore-létrehozás után jön — azt akkor
> regisztráld ugyanebben az Android-kliensben, különben a release-APK loginja bukik.

---

## 5. Mit NEM kell most megtenned

- ❌ Keystore-létrehozás (K3) — csak M8-ban.
- ❌ Release SHA-1 regisztráció (K4) — csak M8 után.
- ❌ ADR-0016 megírása — ezt a subagent készíti DRAFT-ként az M0.5-ben; neked csak
      **elfogadnod** kell (K1 kapu), miután a spike-eredmények megvannak.
- ❌ avahi/mDNS beállítása — az M3.2 (és a 09-terv) foglalja, nem M0.

---

## Összefoglaló — a legrövidebb út az M0-hoz

1. Statikus IP a szervernek (1. pont).
2. `init-tls-ca.sh` SAN-bővítés + CA/cert újragenerálás (2. pont).
3. CA telepítése egy teszt-eszközre + `healthz` ellenőrzés (3. pont).
4. **Megvárod az M1 debug-buildjét** → `./gradlew signingReport` → debug SHA-1.
5. Google Cloud Console: Android-kliens (`hu.familyos.app` + debug SHA-1) + teszt-user allowlist (4. pont).

Ha ez az 5 megvan, az M0 spike-ok (M0.1–M0.5) egy Sonnet-subagenttel végigvihetők, és az
ADR-0016 DRAFT a te K1-elfogadásodra vár.
</content>
