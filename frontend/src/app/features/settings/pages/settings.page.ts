import { Component, ChangeDetectionStrategy, inject } from '@angular/core';
import { TranslateModule } from '@ngx-translate/core';
import { RouterOutlet, RouterLink, RouterLinkActive } from '@angular/router';
import { isAdmin } from '../../../core/auth/auth.store';
import { PlatformService } from '../../../core/platform/platform.service';

const TAB_ACTIVE = 'border-b-2 border-primary-600 text-primary-600 font-medium';
const TAB_BASE = 'px-4 py-2 text-sm text-[var(--color-text-muted)] hover:text-[var(--color-text)] transition-colors';

@Component({
  selector: 'app-settings-page',
  standalone: true,
  imports: [TranslateModule, RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="max-w-2xl mx-auto">
      <h1 class="text-xl font-bold mb-6">{{ 'nav.settings' | translate }}</h1>

      <!-- Tab navigation -->
      <div class="flex gap-1 mb-6 border-b border-[var(--color-border)] overflow-x-auto">
        <a routerLink="preferences"
          routerLinkActive="${TAB_ACTIVE}"
          [routerLinkActiveOptions]="{ exact: false }"
          data-testid="settings-tab-preferences"
          class="${TAB_BASE}">
          Személyes
        </a>

        @if (!isNative()) {
          <!-- M8.2 (08-android-port-terv-full.md): a "Mobil" (QR + APK/CA letöltés) oldal
          a webes böngészőből párosítja a telefont a szerverrel — natívon (már a telefonon
          futva) nincs értelme, ott a "Szerver" fül a natív megfelelője. -->
          <a routerLink="mobile"
            routerLinkActive="${TAB_ACTIVE}"
            [routerLinkActiveOptions]="{ exact: false }"
            data-testid="settings-tab-mobile"
            class="${TAB_BASE}">
            Mobil
          </a>
        }

        @if (isNative()) {
          <!-- M3 kártya: natívon a "Szerver címe" képernyő a Beállításokból is újra
          megnyitható (a kötöttség szerint a route csak natívon érhető el — nativeOnlyGuard). -->
          <a routerLink="/setup/server"
            data-testid="settings-tab-server"
            class="${TAB_BASE}">
            Szerver
          </a>
        }

        @if (isAdmin()) {
          <a routerLink="system"
            routerLinkActive="${TAB_ACTIVE}"
            [routerLinkActiveOptions]="{ exact: false }"
            data-testid="settings-tab-system"
            class="${TAB_BASE}">
            Rendszer
          </a>
          <a routerLink="integrations"
            routerLinkActive="${TAB_ACTIVE}"
            [routerLinkActiveOptions]="{ exact: false }"
            data-testid="settings-tab-integrations"
            class="${TAB_BASE}">
            Integrációk
          </a>
          <a routerLink="ai-providers"
            routerLinkActive="${TAB_ACTIVE}"
            [routerLinkActiveOptions]="{ exact: false }"
            data-testid="settings-tab-ai-providers"
            class="${TAB_BASE}">
            AI providerek
          </a>
          <a routerLink="backup"
            routerLinkActive="${TAB_ACTIVE}"
            [routerLinkActiveOptions]="{ exact: false }"
            data-testid="settings-tab-backup"
            class="${TAB_BASE}">
            Mentések
          </a>
        }
      </div>

      <router-outlet />
    </div>
  `,
})
export class SettingsPage {
  readonly isAdmin = isAdmin;
  private readonly platform = inject(PlatformService);
  readonly isNative = () => this.platform.isNative();
}
