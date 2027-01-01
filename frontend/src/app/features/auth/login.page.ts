import { Component, ChangeDetectionStrategy, OnInit, inject, PLATFORM_ID, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { TranslateModule } from '@ngx-translate/core';
import { AuthService } from '../../core/auth/auth.service';
import { NativeGoogleAuthService } from '../../core/auth/native-google-auth.service';
import { NotificationService } from '../../core/notifications/notification.service';
import { PlatformService } from '../../core/platform/platform.service';
import type { AppError } from '../../core/api/app-error.model';
import type { GoogleSignInErrorCode } from '../../core/platform/google-auth.plugin';

declare const google: {
  accounts: {
    id: {
      initialize(config: { client_id: string; callback: (r: { credential: string }) => void }): void;
      renderButton(el: HTMLElement, config: object): void;
    };
  };
};

/**
 * Android-port M2.3 (08-android-port-terv-full.md, M2 kártya) — a login-oldal
 * platform-elágazása KIZÁRÓLAG a `PlatformService` mögött történik (M1 kötöttség):
 * - Weben a GIS-gomb (`google.accounts.id`) VÁLTOZATLAN — a natív ág importjai/hívásai
 *   csak natívon futnak le, a webes kódút egyetlen sora sem változott.
 * - Natívon egy saját gomb a `NativeGoogleAuthService`-en (Credential Manager bridge)
 *   keresztül kéri el az idTokent, majd UGYANAZT az `AuthService.loginWithGoogleToken()`-t
 *   hívja, mint a web — a backend `POST /api/v1/auth/login/google` és a session-logika
 *   platformfüggetlen (A4 kötöttség: nulla backend-hatás, amíg a `serverClientId` a web
 *   client ID marad).
 */
@Component({
  selector: 'app-login-page',
  standalone: true,
  imports: [TranslateModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-screen flex items-center justify-center bg-[var(--color-bg)]">
      <div class="bg-[var(--color-surface)] rounded-2xl shadow-lg p-10 max-w-sm w-full text-center">
        <h1 class="text-2xl font-bold text-primary-600 mb-2">Family OS</h1>
        <p class="text-sm text-[var(--color-text-muted)] mb-6">{{ 'login.subtitle' | translate }}</p>

        @if (isNative) {
          <button
            type="button"
            data-testid="login-google-native-btn"
            class="w-full rounded-lg border border-[var(--color-border)] px-4 py-2.5 text-sm font-medium hover:bg-[var(--color-surface-hover)] disabled:opacity-60"
            [disabled]="signingIn()"
            (click)="signInNative()"
          >
            {{ (signingIn() ? 'login.googleNativeInProgress' : 'login.googleNative') | translate }}
          </button>
        } @else {
          <div id="google-signin-btn" data-testid="login-google-btn" class="flex justify-center"></div>
        }

        <p class="text-xs text-[var(--color-text-muted)] mt-6">{{ 'login.privacy' | translate }}</p>
      </div>
    </div>
  `,
})
export class LoginPage implements OnInit {
  private auth = inject(AuthService);
  private notify = inject(NotificationService);
  private http = inject(HttpClient);
  private platformId = inject(PLATFORM_ID);
  private platform = inject(PlatformService);
  private nativeAuth = inject(NativeGoogleAuthService);

  readonly isNative = this.platform.isNative();
  readonly signingIn = signal(false);

  ngOnInit(): void {
    if (!isPlatformBrowser(this.platformId)) return;
    if (this.isNative) {
      // Natívon nincs GIS-script/gomb — a felhasználó a saját "Bejelentkezés
      // Google-fiókkal" gombunkat nyomja meg (signInNative()).
      return;
    }
    this.loadConfig();
  }

  /**
   * A natív "Bejelentkezés Google-fiókkal" gomb kezelője. Három hibaforrást különböztet
   * meg (lásd 08-android-port-terv-full.md M2 kártya "Hibaüzenetek magyarul"):
   * 1. natív Credential Manager-hiba (megszakítás/nincs fiók/nem támogatott eszköz),
   * 2. backend allowlist-elutasítás (403),
   * 3. backend audience-hiba (401 — A4 szerint ez a Google Console web kliens-ID
   *    konfigurációs hibája, NEM backend-hiba, NEM natív hiba).
   */
  async signInNative(): Promise<void> {
    if (this.signingIn()) return;
    this.signingIn.set(true);
    try {
      const serverClientId = await this.nativeAuth.fetchWebClientId();
      if (!serverClientId) {
        this.notify.error('Google Client ID nincs beállítva. Ellenőrizd a GOOGLE_CLIENT_ID env változót.');
        return;
      }

      const signInResult = await this.nativeAuth.signIn(serverClientId);
      if (!signInResult.ok) {
        this.handleNativeSignInError(signInResult.code);
        return;
      }

      await this.auth.loginWithGoogleToken(signInResult.idToken);
    } catch (err) {
      this.handleBackendLoginError(err);
    } finally {
      this.signingIn.set(false);
    }
  }

  private handleNativeSignInError(code: GoogleSignInErrorCode): void {
    switch (code) {
      case 'cancelled':
        // A felhasználó bezárta a fiókválasztót — szándékos, csendes ág, nincs hibaüzenet.
        return;
      case 'no_credentials':
        this.notify.error('Nincs Google-fiók beállítva ezen az eszközön. Adj hozzá egy Google-fiókot a beállításokban.');
        return;
      case 'unsupported':
        this.notify.error('Ez az eszköz nem támogatja a Google-bejelentkezést (hiányzó Google Play szolgáltatások).');
        return;
      default:
        this.notify.error('Bejelentkezés sikertelen. Kérjük, próbálj újra.');
    }
  }

  private handleBackendLoginError(err: unknown): void {
    const appError = err as AppError | null;
    const code = appError?.code ?? '';

    if (code.endsWith('/forbidden')) {
      // Allowlist-elutasítás (403) — a backend már magyar, felhasználóbarát szöveget ad.
      this.notify.error(appError?.message || 'A megadott e-mail cím nincs az engedélyezési listán.');
      return;
    }

    if (code.endsWith('/unauthorized')) {
      // A4: a `serverClientId` nem a konfigurált web client ID → `InvalidJwtException` a
      // backenden → 401. Ez NEM backend-hiba — a Google Console beállítását kell
      // ellenőrizni, ezért saját, pontosabb üzenetet adunk a generikus helyett.
      this.notify.error('A szerver nem fogadta el a bejelentkezést. Ellenőrizd a Google Console web kliens-ID-t.');
      return;
    }

    this.notify.error('Bejelentkezés sikertelen. Kérjük, próbálj újra.');
  }

  private async loadConfig(): Promise<void> {
    try {
      const config = await firstValueFrom(
        this.http.get<{ googleClientId: string }>('/api/v1/auth/config')
      );
      if (!config.googleClientId) {
        this.notify.error('Google Client ID nincs beállítva. Ellenőrizd a GOOGLE_CLIENT_ID env változót.');
        return;
      }
      this.loadGoogleScript(config.googleClientId);
    } catch {
      this.notify.error('Nem sikerült betölteni a bejelentkezési konfigurációt.');
    }
  }

  private loadGoogleScript(clientId: string): void {
    const script = document.createElement('script');
    script.src = 'https://accounts.google.com/gsi/client';
    script.async = true;
    script.defer = true;
    script.onload = () => this.initGoogleSignIn(clientId);
    document.head.appendChild(script);
  }

  private initGoogleSignIn(clientId: string): void {
    google.accounts.id.initialize({
      client_id: clientId,
      callback: async (response) => {
        try {
          await this.auth.loginWithGoogleToken(response.credential);
        } catch {
          this.notify.error('Bejelentkezés sikertelen. Kérjük, próbálj újra.');
        }
      },
    });

    const btn = document.getElementById('google-signin-btn');
    if (btn) {
      google.accounts.id.renderButton(btn, {
        theme: 'outline',
        size: 'large',
        text: 'signin_with',
        locale: 'hu',
      });
    }
  }
}
