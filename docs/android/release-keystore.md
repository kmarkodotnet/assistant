# K3/K4 — Release-keystore kezelése és a CI-secretek

> Emberi kapuk: **K3** (release-keystore létrehozása + CI-secretbe töltése) és **K4**
> (a release SHA-1 regisztrálása a Google Cloud Console-ban, UGYANABBAN az Android
> OAuth-kliensben, mint a K2-nél — lásd [K2-google-console.md](K2-google-console.md)).
> Kapcsolódó: [08-android-port-terv-full.md](../fable_review_sonnet_implement/08-android-port-terv-full.md)
> §3 (emberi kapuk) és M8 kártya.

## Miért nem elég a debug-keystore

A CI (`.github/workflows/android.yml`, `android-debug-apk` job) egy **stabil
debug-kulccsal** írja alá a letölthető APK-t (K2 kapu) — ez fejlesztésre/belső tesztre
jó, de **Android a debug- és release-kulcsot mindig elkülöníti**: egy debug-aláírt APK
nem adható családtagoknak "végleges" telepítésként (a debug-kulcs nem titkosított
szabvány szerint kezelt, és minden debug-build ugyanazzal a — köztudottan publikus
jelszavú — kulccsal íródik alá). A családnak szánt, véglegesnek szánt APK-t egy
**csak általunk ismert release-kulccsal** kell aláírni.

## Hol él a release-keystore

1. **A felhasználó (te) gépén, egyetlen helyi másolatban** — pl.
   `C:\Users\<téged>\.android\family-os-release.keystore` (a debug-kulcs
   `family-os-debug.keystore`-jának mintájára, de **NE ugyanoda/ugyanazzal a névvel** —
   a kettőt könnyű összekeverni).
2. **GitHub repository secretben**, base64-kódolva, hogy a CI (`android-release-apk`
   job) vissza tudja állítani — **ez az EGYETLEN hely a repón kívül**, ahol a kulcs
   (titkosított formában) létezik.

**Titok a repóba SOHA** — sem a `.keystore`/`.jks` fájl, sem a jelszavak nem kerülhetnek
commitba, `.env`-fájlba a repóban, log-kimenetbe, vagy akár egy ideiglenes branch-be.
A `.gitignore`-nak véd ez ellen (`*.keystore`, `*.jks` mintákkal) — ellenőrizd helyben is.

## 1. Keystore létrehozása

```bash
keytool -genkeypair -v \
  -keystore family-os-release.keystore \
  -alias familyos-release \
  -keyalg RSA -keysize 2048 \
  -validity 10000
```

- `-validity 10000` (~27 év) — szándékosan hosszú: egy lejárt aláírókulcs miatt a
  családnak **sosem szabad** egy jövőbeli frissítést ne tudni telepíteni (Android nem
  enged "upgrade"-et eltérő aláírókulccsal, csak teljes eltávolítás + újratelepítés, ami
  a helyi adatokat — pl. offline feltöltési sor — elveszítené).
- A `keytool` interaktívan kér egy **keystore-jelszót** és (ha választasz külön
  kulcs-jelszót) egy **kulcs-jelszót** — mindkettő erős, véletlenszerű, jelszókezelőben
  tárolt legyen. Az `-alias` értékét (itt `familyos-release`) is jegyezd meg — ez kell a
  `ANDROID_RELEASE_KEY_ALIAS` secrethez.
- A kért egyéb mezők (név, szervezet, ország) bármi lehet — nem kerülnek a publikált
  APK-ba érdemi formában, csak a tanúsítvány metaadatai.

## 2. SHA-1 kinyerése (K4-hez)

```bash
keytool -list -v -keystore family-os-release.keystore -alias familyos-release
```

A kimenet `SHA1:` sorát (pl. `AB:CD:EF:...`) kell felvenni a Google Cloud Console Android
OAuth-kliensébe **második ujjlenyomatként** (*Add fingerprint*) — lásd
[K2-google-console.md](K2-google-console.md#később-k4-kiadáskor). **Enélkül a
release-APK-n a Google-bejelentkezés rejtélyesen bukik, miközben a debug-APK-n
működik** (a Console csak a nála regisztrált SHA-1 + csomagnév párosítást fogadja el).

## 3. GitHub secretbe töltés (K3)

Négy repository secret (**Settings → Secrets and variables → Actions → New repository
secret**) kell a `android-release-apk` CI-jobhoz (`.github/workflows/android.yml`):

| Secret | Érték |
|---|---|
| `ANDROID_RELEASE_KEYSTORE_B64` | `base64 -w0 family-os-release.keystore` kimenete |
| `ANDROID_RELEASE_KEYSTORE_PASSWORD` | a keystore-jelszó |
| `ANDROID_RELEASE_KEY_ALIAS` | az alias (pl. `familyos-release`) |
| `ANDROID_RELEASE_KEY_PASSWORD` | a kulcs-jelszó (ha nem külön választottad a keystore-jelszótól, ugyanaz) |

```bash
base64 -w0 family-os-release.keystore > family-os-release.keystore.b64
# (Windows/Git Bash-en: base64 -w0 helyett: base64 | tr -d '\n')
```

Másold a `.b64` fájl TELJES tartalmát a `ANDROID_RELEASE_KEYSTORE_B64` secret értékeként.
**A `.b64` fájlt NE commitold, töröld helyi lemezről a feltöltés után** (vagy tartsd egy
a repón kívüli, jelszóval védett helyen, a keystore-hoz hasonlóan).

Amíg mind a négy secret nincs beállítva, a `android-release-apk` CI-job minden lépése
**SKIP** (lásd a job `HAS_RELEASE_KEYSTORE` feltételét) — a job zöld marad, csak a
build-lépések maradnak el, és a futás summary-jában megjelenik egy "K3 hiányzik"
figyelmeztetés.

## 4. Helyi (gradle) build a release-kulccsal

`frontend/android/app/build.gradle` a `signingConfigs.release`-t **kizárólag** akkor
hozza létre, ha mind a négy env változó be van állítva — helyi release-buildhez:

```bash
export FAMILYOS_RELEASE_KEYSTORE=/path/to/family-os-release.keystore
export FAMILYOS_RELEASE_KEYSTORE_PASSWORD='...'
export FAMILYOS_RELEASE_KEY_ALIAS='familyos-release'
export FAMILYOS_RELEASE_KEY_PASSWORD='...'
cd frontend/android && ./gradlew assembleRelease
```

Eredmény: `frontend/android/app/build/outputs/apk/release/app-release.apk`. Enélkül a
négy env nélkül a `release` build-típus **aláíratlan** APK-t ad (gradle nem bukik el,
de az APK nem telepíthető közvetlenül — `apksigner sign` kellene utólag).

`versionCode`/`versionName`: a `frontend/package.json` `version` mezőjéből generálódik
(gradle olvassa be, lásd `app/build.gradle`) — `FAMILYOS_VERSION_NAME`/
`FAMILYOS_VERSION_CODE` env-ekkel felülbírálható, ha a kettőt szándékosan el kell
választani a frontend-verziótól.

## 5. A CI-ból kikerült APK publikálása

A release-job (`android-release-apk`) a kész APK-t `app-release` néven CI-artifactként
tölti fel. A `/downloads/` nginx-útvonalra (M8.2, [README.md](README.md) M8 szakasz)
a `make android-publish APK=<letöltött-app-release.apk-útvonal>` paranccsal kerül —
lásd a gyökér `Makefile`-t.

## Rotáció

Ha a release-kulcs elveszik/kompromittálódik:

1. Új keystore a fenti 1–2. lépés szerint.
2. Az ÚJ SHA-1-et **ugyanabba** a Google OAuth-kliensbe vedd fel (a régi ujjlenyomatot
   eltávolíthatod, de amíg bárkinél a RÉGI kulccsal aláírt APK fut, ne töröld — az
   bukna a loginnál).
3. A négy GitHub secret felülírása az új értékekkel.
4. **Android-korlát:** egy már telepített appot a felhasználóknak **el kell
   távolítaniuk és újra kell telepíteniük** az új kulccsal aláírt APK-val (Android nem
   enged in-place frissítést eltérő aláírókulccsal) — ezért a rotáció csak végső esetben
   ajánlott, és a DELIVERY.md-ben dokumentálandó incidensként kezelendő.
