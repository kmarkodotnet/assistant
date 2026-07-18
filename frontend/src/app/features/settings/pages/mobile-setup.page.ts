import { Component, ChangeDetectionStrategy, signal, OnInit } from '@angular/core';
import { TranslateModule } from '@ngx-translate/core';
import QRCode from 'qrcode';

/**
 * Android-port M3.4 (08-android-port-terv-full.md, "Webes «Mobil» beállítás-oldal") — a
 * natív első-indítás varázsló (M3.3) UTOLSÓ mentsvár-lépése ezt a QR-kódot olvassa be. A
 * QR ugyanazt a szerver-URL-t (`window.location.origin`) kódolja, amin ez a lap éppen fut —
 * a varázsló `buildCandidateUrl()`-je egy már-`https://`-vel kezdődő szöveget változatlanul
 * továbbenged, tehát ez a QR-tartalom közvetlenül `testConnection()`-be futtatható.
 *
 * A CA-letöltés és APK-letöltés linkek a 09-hordozhato-telepitokeszlet.md L4/M8.2 alá
 * tartozó `/downloads/` útvonalra mutatnak — AMÍG az a kártya nem landolt, ezek a linkek
 * 404-elhetnek (lásd zárójelentés, X6/M8-c függés). Ez a lap CSAK a QR-generálást és a
 * linkek megjelenítését adja, a `/downloads` szolgáltatást NEM (nem ez a scope-ja).
 */
@Component({
  selector: 'app-mobile-setup-page',
  standalone: true,
  imports: [TranslateModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="max-w-md space-y-5" data-testid="mobile-setup-page">
      <div class="bg-[var(--color-surface)] border border-[var(--color-border)] rounded-xl p-6 text-center">
        <h2 class="text-sm font-semibold mb-4">Android-app beállítása</h2>
        @if (qrDataUrl()) {
          <img
            [src]="qrDataUrl()"
            alt="QR-kód a family-os szerver eléréséhez"
            class="mx-auto w-56 h-56"
            data-testid="mobile-setup-qr-image"
          />
        } @else if (qrError()) {
          <p class="text-sm text-danger-600" data-testid="mobile-setup-qr-error">
            Nem sikerült előállítani a QR-kódot. Add meg kézzel a cím alábbi listáját az app varázslójában.
          </p>
        } @else {
          <div class="w-56 h-56 mx-auto animate-pulse bg-[var(--color-bg)] rounded-lg"></div>
        }
        <p class="text-xs text-[var(--color-text-muted)] mt-4" data-testid="mobile-setup-server-url">{{ serverUrl }}</p>
        <p class="text-xs text-[var(--color-text-muted)] mt-1">
          Nyisd meg az Android-appot, és a varázslóban válaszd a "QR-kódot olvasnék be" opciót.
        </p>
      </div>

      <div class="bg-[var(--color-surface)] border border-[var(--color-border)] rounded-xl p-6 space-y-3">
        <h3 class="text-sm font-semibold">Első alkalommal?</h3>
        <a
          [href]="caDownloadUrl"
          class="block text-sm text-primary-600 underline"
          data-testid="mobile-setup-ca-download"
        >
          Belső CA-tanúsítvány letöltése (a HTTPS-hez szükséges)
        </a>
        <a
          [href]="apkDownloadUrl"
          class="block text-sm text-primary-600 underline"
          data-testid="mobile-setup-apk-download"
        >
          Android-app letöltése (APK)
        </a>
      </div>
    </div>
  `,
})
export class MobileSetupPage implements OnInit {
  readonly serverUrl = typeof window !== 'undefined' ? window.location.origin : '';
  readonly caDownloadUrl = `${this.serverUrl}/downloads/family-os-ca.crt`;
  readonly apkDownloadUrl = `${this.serverUrl}/downloads/family-os.apk`;

  readonly qrDataUrl = signal<string | null>(null);
  readonly qrError = signal(false);

  ngOnInit(): void {
    void this.generateQr();
  }

  async generateQr(): Promise<void> {
    try {
      const dataUrl = await QRCode.toDataURL(this.serverUrl, { errorCorrectionLevel: 'M' });
      this.qrDataUrl.set(dataUrl);
      this.qrError.set(false);
    } catch {
      this.qrDataUrl.set(null);
      this.qrError.set(true);
    }
  }
}
