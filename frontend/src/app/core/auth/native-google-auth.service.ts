import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { GoogleAuth, type GoogleSignInErrorCode } from '../platform/google-auth.plugin';

/** A natív bejelentkezés kimenete — vagy a Google ID-token, vagy egy strukturált hibakód
 * (lásd `GoogleSignInErrorCode` a `google-auth.plugin.ts`-ben). */
export type NativeSignInResult =
  | { ok: true; idToken: string }
  | { ok: false; code: GoogleSignInErrorCode };

/**
 * Android-port M2.2/M2.3 (08-android-port-terv-full.md, M2 kártya) — a `GoogleAuthPlugin`
 * (Credential Manager) és a backend `GET /api/v1/auth/config` köré épülő, tesztelhető
 * burkolat. A `login.page.ts` ezen keresztül éri el a natív bejelentkezést — a tényleges
 * `POST /api/v1/auth/login/google` hívást (a kapott idTokennel) VÁLTOZATLANUL az
 * `AuthService.loginWithGoogleToken()` végzi, mindkét platformon ugyanazzal a logikával
 * (M2.3 elfogadási kritérium).
 */
@Injectable({ providedIn: 'root' })
export class NativeGoogleAuthService {
  private http = inject(HttpClient);

  /**
   * A backend által konfigurált WEB client ID lekérése futásidőben (A4 kötöttség: a
   * natív Credential Manager `serverClientId`-ja ez kell legyen, SOHA nem beégetett
   * build-konstans). Üres stringgel tér vissza, ha a config végpont nem ad értéket —
   * a hívó ezt "nincs beállítva" hibaként kezeli.
   */
  async fetchWebClientId(): Promise<string> {
    const config = await firstValueFrom(
      this.http.get<{ googleClientId: string }>('/api/v1/auth/config')
    );
    return config.googleClientId ?? '';
  }

  /**
   * Megnyitja a natív Credential Manager fiókválasztót a megadott (web) client ID-val.
   * Soha nem dob — a natív plugin hibáit strukturált kóddá alakítja (lásd
   * `classifySignInError`), hogy a hívó (login-oldal) dönthessen a felhasználói
   * üzenetről (a `cancelled` csendes, a többi hibaüzenetet kap).
   */
  async signIn(serverClientId: string): Promise<NativeSignInResult> {
    try {
      const result = await GoogleAuth.signIn({ serverClientId });
      return { ok: true, idToken: result.idToken };
    } catch (err) {
      return { ok: false, code: this.classifySignInError(err) };
    }
  }

  /**
   * Törli a natív Credential Manager állapotát — a logout-folyamat hívja (M2.4). A hívás
   * best-effort: a logout a cookie-jar ürítését és a szerver-oldali session-megszüntetést
   * semmiképp nem blokkolhatja egy natív Credential Manager-hiba miatt.
   */
  async signOut(): Promise<void> {
    try {
      await GoogleAuth.signOut();
    } catch {
      // Best-effort — lásd a metódus doc-komment.
    }
  }

  private classifySignInError(err: unknown): GoogleSignInErrorCode {
    const code = (err as { code?: unknown } | null)?.code;
    if (code === 'cancelled' || code === 'no_credentials' || code === 'unsupported') {
      return code;
    }
    return 'unknown';
  }
}
