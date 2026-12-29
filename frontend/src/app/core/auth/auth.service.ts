import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { CapacitorCookies } from '@capacitor/core';
import { firstValueFrom } from 'rxjs';
import { authStore, currentUser, isAuthenticated, isAdmin } from './auth.store';
import { NativeGoogleAuthService } from './native-google-auth.service';
import { PlatformService } from '../platform/platform.service';
import type { CurrentUserDto } from './current-user.dto';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);
  private router = inject(Router);
  private platform = inject(PlatformService);
  private nativeAuth = inject(NativeGoogleAuthService);

  readonly currentUser = currentUser;
  readonly isAuthenticated = isAuthenticated;
  readonly isAdmin = isAdmin;
  readonly status = authStore.select(s => s.status);

  async loadCurrentUser(): Promise<void> {
    try {
      const user = await firstValueFrom(
        this.http.get<CurrentUserDto>('/api/v1/auth/me')
      );
      authStore.update({ user, status: 'authenticated' });
    } catch {
      authStore.update({ user: null, status: 'anonymous' });
    }
  }

  async loginWithGoogleToken(idToken: string): Promise<void> {
    const user = await firstValueFrom(
      this.http.post<CurrentUserDto>('/api/v1/auth/login/google', { idToken })
    );
    authStore.update({ user, status: 'authenticated' });
    const returnUrl = new URLSearchParams(window.location.search).get('returnUrl') ?? '/';
    await this.router.navigateByUrl(returnUrl);
  }

  /**
   * Android-port M2.4 (08-android-port-terv-full.md, M2 kártya "Session-életciklus
   * natívon") — a logout mindkét platformon elindítja a szerver-oldali session-
   * megszüntetést (`POST /auth/logout`), de natívon ehhez járul:
   * 1. a Credential Manager állapotának törlése (`NativeGoogleAuthService.signOut()`),
   *    hogy a következő bejelentkezéskor a fiókválasztó újra felajánlja a fiókokat;
   * 2. a `CapacitorHttp` natív cookie-jarjának ürítése (`CapacitorCookies.clearAllCookies`),
   *    hogy a `__Host-family-os-session` cookie ne maradjon a jarban a kijelentkezés után.
   * Mindkét natív lépés BEST-EFFORT — egyik hibája sem akadályozhatja a szerver-oldali
   * kijelentkezést és a `/login`-ra navigálást (lásd a `catch`-eket). Weben mindkettő no-op
   * (a `NativeGoogleAuthService.signOut()` a plugin-hívást eldobja hiba nélkül; a
   * `CapacitorCookies` webes implementációja a `document.cookie`-t törli, ami itt
   * harmless — a böngésző a session-cookie-t HttpOnly miatt amúgy sem adja JS kézbe).
   */
  async logout(): Promise<void> {
    await firstValueFrom(this.http.post<void>('/api/v1/auth/logout', {}));

    if (this.platform.isNative()) {
      await this.nativeAuth.signOut();
      try {
        await CapacitorCookies.clearAllCookies();
      } catch {
        // Best-effort — lásd a metódus doc-komment.
      }
    }

    authStore.set({ user: null, status: 'anonymous' });
    await this.router.navigate(['/login']);
  }
}
