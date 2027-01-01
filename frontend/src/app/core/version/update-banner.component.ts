import { Component, ChangeDetectionStrategy, inject } from '@angular/core';
import { PlatformService } from '../platform/platform.service';
import { VersionCheckService } from './version-check.service';

/**
 * Android-port M8.3 (08-android-port-terv-full.md) — nem-blokkoló "Új verzió érhető el"
 * banner, KIZÁRÓLAG natívon (a `VersionCheckService.visible()` weben sosem igaz, lásd ott).
 *
 * A `ShellComponent`-ben, a bejelentkezett nézet mögött jelenik meg (lásd
 * `OfflineOverlayComponent`/`HeartbeatService` hasonló elhelyezését) — a letöltési link a
 * natívon beállított szerver-base-URL (`PlatformService.getApiBaseUrl()`) alatti
 * `/downloads/` oldalra mutat (M8.2, nginx statikus útvonal).
 */
@Component({
  selector: 'app-update-banner',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (versionCheck.visible()) {
      <div
        class="bg-primary-600 text-white text-sm px-4 py-2 flex items-center justify-between gap-3"
        data-testid="update-banner"
      >
        <span data-testid="update-banner-text">
          Új verzió érhető el{{ versionCheck.latestServerVersion() ? ' (' + versionCheck.latestServerVersion() + ')' : '' }}.
        </span>
        <div class="flex items-center gap-3 shrink-0">
          <a [href]="downloadUrl" class="underline font-medium" data-testid="update-banner-link"> Letöltés </a>
          <button
            type="button"
            class="opacity-80 hover:opacity-100"
            aria-label="Bezárás"
            data-testid="update-banner-dismiss"
            (click)="versionCheck.dismiss()"
          >
            ✕
          </button>
        </div>
      </div>
    }
  `,
})
export class UpdateBannerComponent {
  protected readonly versionCheck = inject(VersionCheckService);
  private readonly platform = inject(PlatformService);

  /** A family-os szerver natívon beállított base-URL-je alatti letöltő-oldal — lásd M8.2
   * (`docker/nginx/family-os.conf` `/downloads/` útvonala). */
  get downloadUrl(): string {
    return `${this.platform.getApiBaseUrl()}/downloads/`;
  }
}
