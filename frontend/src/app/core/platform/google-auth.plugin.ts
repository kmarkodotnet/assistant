import { registerPlugin } from '@capacitor/core';

/**
 * Android-port M2.2 (08-android-port-terv-full.md, M2 kártya) — TypeScript-oldali
 * szerződés a `GoogleAuthPlugin.kt` egyedi (npm-be nem publikált) Capacitor-pluginhoz,
 * a `NetworkDiscoveryPlugin.kt`/`network-discovery.plugin.ts` páros mintájára. A
 * plugint az Android-projekt `MainActivity`-je regisztrálja (`registerPlugin(...)` az
 * `onCreate()`-ben); ez a fájl csak a JS↔natív hívás típusos burkolata.
 *
 * Weben ez a plugin NINCS implementálva (nincs webes Credential Manager-egyenérték) — a
 * hívó oldal (`NativeGoogleAuthService`) `PlatformService.isNative()` mögé zárja, így
 * web-build-en ehhez a fájlhoz soha nem érkezik hívás, csak importálódik (nulla
 * web-regresszió).
 *
 * FONTOS (A4 kötöttség): a `serverClientId`-nak MINDIG a backend `Auth:GoogleClientId`
 * (web client ID) értékét kell kapnia — ezt a hívó fél a `GET /api/v1/auth/config`
 * végpontról kéri le futásidőben, SOHA nem égeti be. Az Android OAuth-kliens (a Google
 * Console-ban regisztrált, SHA-1-gyel párosított kliens, K2) csak a
 * csomagnév+aláírókulcs igazolásához kell — az ő client ID-ja sehol nem jelenik meg a
 * kódban.
 */
export interface GoogleSignInOptions {
  /** A backend `GET /api/v1/auth/config`-ból lekért WEB client ID — NEM az Android-kliensé. */
  serverClientId: string;
}

export interface GoogleSignInResult {
  /** A Credential Manager által visszaadott Google ID-token (`aud` = `serverClientId`). */
  idToken: string;
}

/**
 * A natív oldal `PluginCall.reject(message, code)`-dal bukik ezekkel a kódokkal (a
 * Capacitor natív híd a JS Promise elutasítását egy `code` mezővel ellátott hibaként
 * adja át — lásd `NativeGoogleAuthService.classifySignInError`):
 * - `cancelled`      — a felhasználó bezárta a fiókválasztót (csendes hiba, nem jelzünk).
 * - `no_credentials` — nincs Google-fiók az eszközön / a felhasználó elutasította.
 * - `unsupported`    — az eszköz nem támogatja a Credential Manager-t (pl. nincs Google
 *                       Play Services).
 * - `unknown`        — minden más natív hiba (váratlan `GetCredentialException`-altípus).
 */
export type GoogleSignInErrorCode = 'cancelled' | 'no_credentials' | 'unsupported' | 'unknown';

export interface GoogleAuthPlugin {
  /** Megnyitja a Credential Manager fiókválasztóját; sikeres kiválasztás esetén a Google
   * ID-tokennel resolve-ol. Hiba esetén `reject(message, code)` — lásd `GoogleSignInErrorCode`. */
  signIn(options: GoogleSignInOptions): Promise<GoogleSignInResult>;
  /** Törli a Credential Manager állapotát (`ClearCredentialStateRequest`) — a logout
   * folyamat hívja, hogy a következő bejelentkezéskor a fiókválasztó újra felajánlja a
   * fiókokat (ne auto-válasszon egyet csendben). Best-effort — a hívó oldal nem bukik el
   * emiatt a session-kiléptetés egyéb lépéseit. */
  signOut(): Promise<void>;
}

export const GoogleAuth = registerPlugin<GoogleAuthPlugin>('GoogleAuth');
