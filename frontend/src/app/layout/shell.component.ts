import { Component, ChangeDetectionStrategy, inject, OnInit } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { NavbarComponent } from './navbar.component';
import { SidebarComponent } from './sidebar.component';
import { BottomNavComponent } from './bottom-nav.component';
import { OfflineOverlayComponent } from './offline-overlay.component';
import { HeartbeatService } from '../core/realtime/heartbeat.service';
import { VersionCheckService } from '../core/version/version-check.service';
import { UpdateBannerComponent } from '../core/version/update-banner.component';

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [
    RouterOutlet,
    NavbarComponent,
    SidebarComponent,
    BottomNavComponent,
    OfflineOverlayComponent,
    UpdateBannerComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (heartbeat.isOffline()) {
      <app-offline-overlay />
    } @else {
      <div class="flex flex-col h-screen">
        <app-update-banner />
        <app-navbar />
        <div class="flex flex-1 overflow-hidden">
          <app-sidebar class="hidden md:flex" />
          <main class="flex-1 overflow-y-auto p-4 md:p-6">
            <router-outlet />
          </main>
        </div>
        <app-bottom-nav class="md:hidden" />
      </div>
    }
  `,
})
export class ShellComponent implements OnInit {
  heartbeat = inject(HeartbeatService);
  private readonly versionCheck = inject(VersionCheckService);

  // M3.5 (08-android-port-terv-full.md): a HeartbeatService csak itt indul (bejelentkezett,
  // shell mögötti nézet) — a login/setup képernyőkön nincs mit pingelni. A shell az app
  // teljes bejelentkezett élettartamára mountolva marad, tehát ez effektíve egyszer fut.
  //
  // M8.3: a VersionCheckService ugyanezért (auth után, "egyszeri" Shell-mount) indul itt,
  // NEM az app.config.ts provideAppInitializer-ei közül — lásd a service doc-kommentjét.
  ngOnInit(): void {
    this.heartbeat.start();
    void this.versionCheck.init();
  }
}
