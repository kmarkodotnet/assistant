import { Component, ChangeDetectionStrategy, effect, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { ToastComponent } from './core/notifications/toast.component';
import { ShareIntentService } from './core/platform/share-intent.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, ToastComponent],
  template: `<router-outlet /><app-toast />`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AppComponent {
  private readonly shareIntent = inject(ShareIntentService);
  private readonly router = inject(Router);

  constructor() {
    // M4.2 (08-android-port-terv-full.md): ha megosztásból érkezett fájl várakozik
    // (induláskor vagy háttérből visszatéréskor — lásd ShareIntentService.init()),
    // navigáljunk az upload-oldalra; a DocumentUploadPage a `consume()`-ból veszi át a
    // fájlokat és a felhasználó ott erősíti meg a feltöltést (NEM automatikus).
    effect(() => {
      if (this.shareIntent.pendingFiles().length > 0) {
        void this.router.navigate(['/documents/upload']);
      }
    });
  }
}
