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
};

export default config;
