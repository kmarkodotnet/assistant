import { Component, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { TranslateModule } from '@ngx-translate/core';

@Component({
  selector: 'app-bottom-nav',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, TranslateModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <!-- M6.2 (08-android-port-terv-full.md): safe-area-inset-bottom - a kezelo-sav (gesture
         bar) / rendszer-navigacio ala NE csusszon a bottom-nav tartalma. A felso padding
         valtozatlan (0.5rem = py-2), az also a nagyobbikat kapja a ket ertek kozul. -->
    <nav class="border-t border-[var(--color-border)] bg-[var(--color-bg)] flex justify-around pt-2 pb-[max(0.5rem,env(safe-area-inset-bottom))] pl-[env(safe-area-inset-left)] pr-[env(safe-area-inset-right)]">
      <a routerLink="/" routerLinkActive="text-primary-600" [routerLinkActiveOptions]="{ exact: true }" data-testid="bottom-dashboard" class="tap-target flex flex-col items-center text-xs px-3">
        <span>🏠</span><span>{{ 'nav.dashboard' | translate }}</span>
      </a>
      <a routerLink="/search" routerLinkActive="text-primary-600" data-testid="bottom-search" class="tap-target flex flex-col items-center text-xs px-3">
        <span>🔍</span><span>{{ 'nav.search' | translate }}</span>
      </a>
      <a routerLink="/suggestions" routerLinkActive="text-primary-600" data-testid="bottom-suggestions" class="tap-target flex flex-col items-center text-xs px-3">
        <span>⭐</span><span>{{ 'nav.suggestions' | translate }}</span>
      </a>
      <a routerLink="/reminders" routerLinkActive="text-primary-600" data-testid="bottom-reminders" class="tap-target flex flex-col items-center text-xs px-3">
        <span>🔔</span><span>{{ 'nav.reminders' | translate }}</span>
      </a>
      <a routerLink="/documents" routerLinkActive="text-primary-600" data-testid="bottom-documents" class="tap-target flex flex-col items-center text-xs px-3">
        <span>📄</span><span>{{ 'nav.documents' | translate }}</span>
      </a>
    </nav>
  `,
})
export class BottomNavComponent {}
