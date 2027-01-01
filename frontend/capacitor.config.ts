import type { CapacitorConfig } from '@capacitor/cli';

/**
 * Android-port M1 (scaffold + build-pipeline) — 08-android-port-terv-full.md, M1 kártya.
 *
 * - `appId`/`appName`/`androidScheme`: zárt döntés (2. szakasz + M1.1).
 * - `webDir`: az Angular "application" builder a böngésző-bundle-t a
 *   `dist/family-os/browser` alá teszi (nem a `dist/family-os` gyökérbe) — ellenőrizve
 *   `npm run build:prod` futtatásával.
 * - `server.androidScheme: 'https'`: a WebView `https://localhost` originről szolgálja a
 *   csomagolt asset-eket, hogy a `__Host-family-os-session` cookie (Secure, SameSite=Lax,
 *   A3 kötöttség) és a natív HTTPS-hívások ne ütközzenek kevert-tartalom/insecure-origin
 *   szabályokba.
 *
 * A tényleges API-alap-URL NEM itt van beégetve — azt a `PlatformService.getApiBaseUrl()`
 * adja futásidőben (M1.2/M1.3), mert a szerver LAN-címe csak felderítés/kézi
 * megadás/QR útján ismert (M3), build-időben nem.
 *
 * `plugins.CapacitorHttp.enabled` (M2.4, ADR-0016 "A opció"): a `CapacitorHttp` natívon
 * átirányítja az Angular `HttpClient` hívásait a natív Android HTTP-rétegre, amely a
 * WebView-tól FÜGGETLEN, perzisztens cookie-jart tart — ez a session-stratégia alapja (a
 * `__Host-family-os-session` cookie így a WebView újraindítása/navigációja között is
 * megmarad, ugyanúgy, mint egy böngészőben). A `withCredentialsInterceptor` +
 * `baseUrlInterceptor` lánc ezzel együtt is működik: a natív réteg a saját jarját
 * használja a cookie-khoz; a `withCredentials: true` jelzőt nem kell/nem szabad
 * kikapcsolni (lásd docs/android/README.md "M2.4" szakasza a qa-stream SignalR
 * LongPolling-gal való együttműködés kockázatairól).
 */
const config: CapacitorConfig = {
  appId: 'hu.familyos.app',
  appName: 'Family OS',
  webDir: 'dist/family-os/browser',
  server: {
    androidScheme: 'https',
    // Explicit (a Capacitor-alapértelmezés is false): tiltott a sima HTTP-forgalom a
    // WebView natív rétegén — a belső CA HTTPS-t ad, cleartextre nincs szükség/indok.
    cleartext: false,
  },
  android: {
    // minSdk 29 / targetSdk 35 / compileSdk 35 — lásd android/variables.gradle (M1.1, 4. szakasz).
  },
  plugins: {
    CapacitorHttp: {
      // M2.4 zárt döntés: natív cookie-jar a session-cookie-hoz (ADR-0016 "A opció").
      // Weben ez a kulcs nincs figyelembe véve — a `CapacitorHttp` webes implementációja
      // a sima `fetch`-re épül, same-origin cookie-kezeléssel (nulla web-regresszió).
      enabled: true,
    },
  },
};

export default config;
