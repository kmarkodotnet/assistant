# K2 — Google Cloud Console: Android OAuth-kliens regisztrálása

> Emberi kapu (K2). Enélkül a mobilos Google-bejelentkezés (M2) nem működhet.
> Becsült idő: 10 perc. Előfeltétel: ugyanaz a Google-fiók, amelyikben a webes
> Family OS OAuth-kliense (a `GOOGLE_CLIENT_ID`-hez tartozó projekt) él.

## Amit regisztrálni kell

| Mező | Érték |
|---|---|
| Alkalmazás típusa | **Android** |
| Csomagnév (package name) | `hu.familyos.app` |
| SHA-1 ujjlenyomat (debug) | `12:33:DA:F4:23:EB:99:9E:58:EF:89:FF:C8:FF:30:67:94:2C:24:50` |

Ez a SHA-1 a **Family OS stabil debug-aláírókulcsáé**, amellyel a CI
(`.github/workflows/android.yml`) a letölthető `app-debug.apk`-t aláírja. A kulcs
GitHub secretben van (`ANDROID_DEBUG_KEYSTORE_B64`), helyi másolata:
`C:\Users\Krisz\.android\family-os-debug.keystore` (jelszó: `android`, alias:
`androiddebugkey`). Ha ez a kulcs elvész vagy lecserélődik, a SHA-1-et újra kell
regisztrálni.

SHA-256 (ha a Console kérné): `EB:15:D9:71:E5:20:88:E3:7D:A3:79:B7:F4:78:48:83:A1:41:6F:F4:1B:B8:7A:6C:29:C1:EB:54:B7:82:3D:97`

## Miért kell ez, és mit NEM kell beállítani

- A natív bejelentkezésnél az Android a **csomagnév + aláírókulcs** párossal
  igazolja a Google felé, hogy tényleg a Family OS app kér tokent. Ehhez kell az
  Android-kliens a SHA-1-gyel.
- A kapott `id_token` közönsége (`aud`) viszont továbbra is a **webes kliens ID**
  lesz, mert az app a natív modulnak a webes kliens ID-t adja át
  (`setServerClientId`). Ezért a backend `GoogleTokenValidator`-a **változatlan**
  marad. Az Android-kliens ID-ját sehova nem kell beírni a kódba.
- A webes kliens ID-t az app futásidőben a `GET /api/v1/auth/config` végpontról
  kéri le, nem égetjük be.

## Lépések a Console-ban

1. Nyisd meg: <https://console.cloud.google.com/apis/credentials> — fent válaszd
   ki **ugyanazt a projektet**, amelyben a webes Family OS OAuth-kliens van.
2. **+ Create credentials → OAuth client ID.**
3. *Application type:* **Android**. *Name:* `Family OS Android (debug)`.
4. *Package name:* `hu.familyos.app`.
5. *SHA-1 certificate fingerprint:* illeszd be a fenti debug SHA-1-et.
6. **Create.** A megjelenő Android client ID-t nem kell lemásolni (nem használjuk).
7. Ha az OAuth consent screen még **Testing** állapotú: *OAuth consent screen → Test
   users → + Add users* — vedd fel azoknak az e-mail címét, akik a telefonon be
   fognak jelentkezni (különben "access blocked" hibát kapnak). Ugyanezek az
   e-mailek a Family OS `ALLOWED_EMAILS` listájában is legyenek benne.
8. Kész. A változás pár percen belül él.

## Később (K4, kiadáskor)

A release-aláírókulcs (M8.1) SHA-1-ét **ugyanebbe** az Android-kliensbe kell
felvenni második ujjlenyomatként (*Add fingerprint*), különben a release-APK
bejelentkezése rejtélyesen bukik, miközben a debug működik.

## Ellenőrzés

Az M0.3 spike (lásd `eszkozos-proba.md`): a telefonon a Google-bejelentkezés
végigfut, és a `GET /api/v1/auth/me` 200-at ad. Ha `InvalidJwtException` /
"audience" hibát látsz a szerver logjában, az app rossz kliens ID-t adott át
(nem Console-hiba, nem backend-hiba).
