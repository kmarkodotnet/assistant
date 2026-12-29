import { Component, ChangeDetectionStrategy, inject, signal, computed, viewChild, ElementRef, OnDestroy } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { TranslateModule } from '@ngx-translate/core';
import jsQR from 'jsqr';
import { NativeSetupService, HealthCheckResult } from '../../../core/platform/native-setup.service';

type Step = 'form' | 'qr';

const DEFAULT_SERVER_URL = 'https://family-os.local';

const CHECK_RESULT_TEXT: Record<HealthCheckResult['kind'], string> = {
  ok: '✓ Kapcsolódva — ez egy Family OS szerver.',
  'not-ready': 'A szerver elérhető, de még nem áll készen. Próbáld újra néhány másodperc múlva.',
  'tls-error':
    'TLS-hiba: a tanúsítvány nincs telepítve ezen az eszközön, vagy nem erre a címre lett kiállítva. ' +
    'Lásd: Beállítások → Biztonság → Tanúsítvány telepítése.',
  unreachable:
    'Nem sikerült elérni ezt a címet. Ellenőrizd, hogy a telefon ugyanazon a Wi-Fi-n van, mint a szerver, és hogy a cím helyes.',
  'not-family-os': 'Ezen a címen válaszolt valami, de nem egy Family OS szerver.',
};

/**
 * Android-port M3 (08-android-port-terv-full.md, "Szerver címe képernyő") — natívon az
 * ELSŐ indításkor (lásd `nativeSetupGuard`), vagy a Beállításokból bármikor újra
 * megnyitható egyszerű, magyar nyelvű beállító képernyő:
 * - URL-mező, előtöltve `https://family-os.local` (kanonikus hosztnév, 2. szakasz).
 * - "Keresés a hálózaton" (opcionális, mDNS/NsdManager) — a talált címet beírja a mezőbe,
 *   NEM navigál el automatikusan.
 * - "Kapcsolat ellenőrzése" — `NativeSetupService.checkHealth()`-csel PONTOS okot ad
 *   (TLS-hiba / nem elérhető / nem Family OS / nem kész), nem csak igen/nem-et.
 * - "Mentés" — `NativeSetupService.commit()`: élesíti a `PlatformService` base-URL-jét,
 *   `@capacitor/preferences`-be perzisztálja, majd a bejelentkezésre navigál.
 * - "Inkább QR-kódot olvasnék be" — MÁSODLAGOS, opcionális kényelmi út (a webes
 *   "Mobil" beállítás-oldal — settings/mobile — generálja a QR-t); a dekódolt szöveg
 *   csak beírja a mezőt, a felhasználó utána ugyanúgy ellenőriz/ment.
 */
@Component({
  selector: 'app-first-run-wizard',
  standalone: true,
  imports: [ReactiveFormsModule, TranslateModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-screen flex items-center justify-center p-6" data-testid="server-setup-page">
      <div class="max-w-md w-full bg-[var(--color-surface)] border border-[var(--color-border)] rounded-xl p-6 space-y-5">
        <h1 class="text-lg font-semibold">Szerver címe</h1>

        @switch (step()) {
          @case ('form') {
            <p class="text-sm text-[var(--color-text-muted)]">
              Add meg az otthoni Family OS szerver címét. Alapértelmezésként a kanonikus
              nevet ajánljuk — ha ez nem működik, add meg a szerver LAN-IP-jét.
            </p>

            <form [formGroup]="form" class="space-y-3">
              <div>
                <label class="text-sm font-medium" for="server-setup-url">Szerver címe</label>
                <input
                  id="server-setup-url"
                  data-testid="server-setup-url-input"
                  formControlName="serverUrl"
                  type="text"
                  placeholder="https://family-os.local vagy 192.168.1.50"
                  class="mt-1 w-full border border-[var(--color-border)] rounded-lg px-3 py-2 text-sm"
                />
              </div>

              <div class="flex flex-wrap gap-2">
                <button
                  data-testid="server-setup-search"
                  type="button"
                  (click)="searchNetwork()"
                  [disabled]="searching()"
                  class="flex-1 text-sm border border-[var(--color-border)] rounded-lg px-3 py-2 hover:bg-[var(--color-bg)] disabled:opacity-50"
                >
                  {{ searching() ? 'Keresés…' : 'Keresés a hálózaton' }}
                </button>
                <button
                  data-testid="server-setup-check"
                  type="button"
                  (click)="checkConnection()"
                  [disabled]="form.invalid || checking()"
                  class="flex-1 text-sm border border-[var(--color-border)] rounded-lg px-3 py-2 hover:bg-[var(--color-bg)] disabled:opacity-50"
                >
                  {{ checking() ? 'Ellenőrzés…' : 'Kapcsolat ellenőrzése' }}
                </button>
              </div>

              @if (infoMessage()) {
                <p class="text-xs text-[var(--color-text-muted)]" data-testid="server-setup-info">{{ infoMessage() }}</p>
              }
              @if (checkResultText(); as resultText) {
                <p
                  class="text-sm"
                  [class.text-success-600]="checkStatus() === 'ok'"
                  [class.text-danger-600]="checkStatus() !== 'ok' && checkStatus() !== 'idle'"
                  data-testid="server-setup-check-result"
                >
                  {{ resultText }}
                </p>
              }

              <button
                data-testid="server-setup-save"
                type="button"
                (click)="save()"
                [disabled]="form.invalid || saving()"
                class="w-full bg-primary-600 text-white px-4 py-2 rounded-lg hover:bg-primary-700 disabled:opacity-50"
              >
                {{ saving() ? 'Mentés…' : 'Mentés' }}
              </button>
            </form>

            <button data-testid="server-setup-goto-qr" type="button" (click)="goToQr()" class="w-full text-sm text-[var(--color-text-muted)] underline">
              Inkább QR-kódot olvasnék be
            </button>
          }
          @case ('qr') {
            <div data-testid="server-setup-qr" class="space-y-3">
              @if (qrError()) {
                <p class="text-sm text-danger-600" data-testid="server-setup-qr-error">{{ qrError() }}</p>
              }
              <video #qrVideo class="w-full rounded-lg bg-black aspect-square" muted playsinline data-testid="server-setup-qr-video"></video>
              <p class="text-xs text-[var(--color-text-muted)] text-center">
                Irányítsd a kamerát a webes "Mobil" beállítás-oldalon (Beállítások → Mobil) megjelenő QR-kódra.
              </p>
              <button data-testid="server-setup-goto-form" type="button" (click)="goToForm()" class="w-full text-sm text-[var(--color-text-muted)] underline">
                Vissza a kézi megadáshoz
              </button>
            </div>
          }
        }
      </div>
    </div>
  `,
})
export class FirstRunWizardPage implements OnDestroy {
  private readonly setup = inject(NativeSetupService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);

  private readonly qrVideoRef = viewChild<ElementRef<HTMLVideoElement>>('qrVideo');

  readonly step = signal<Step>('form');
  readonly searching = signal(false);
  readonly checking = signal(false);
  readonly saving = signal(false);
  readonly checkStatus = signal<HealthCheckResult['kind'] | 'idle'>('idle');
  readonly infoMessage = signal<string | null>(null);
  readonly qrError = signal<string | null>(null);

  readonly checkResultText = computed(() => {
    const status = this.checkStatus();
    return status === 'idle' ? null : CHECK_RESULT_TEXT[status];
  });

  readonly form = this.fb.group({
    serverUrl: [
      DEFAULT_SERVER_URL,
      [Validators.required, Validators.pattern(/^(https?:\/\/)?[a-zA-Z0-9.-]+(:[0-9]{1,5})?\/?$/)],
    ],
  });

  private mediaStream: MediaStream | null = null;
  private qrFrameHandle: number | null = null;

  ngOnDestroy(): void {
    this.stopQrScan();
  }

  /** "Keresés a hálózaton" gomb (opcionális) — siker esetén beírja a talált címet a
   * mezőbe, NEM navigál/ment automatikusan. Nincs találat esetén tájékoztató üzenet
   * (NEM hiba — a mDNS-hiány várt ág AP-izolált/mesh hálózaton). */
  async searchNetwork(): Promise<void> {
    this.searching.set(true);
    this.infoMessage.set(null);
    const candidate = await this.setup.discoverViaMdns();
    this.searching.set(false);
    if (candidate) {
      this.form.patchValue({ serverUrl: candidate });
      this.checkStatus.set('idle');
    } else {
      this.infoMessage.set('Nem található szerver automatikusan a hálózaton. Add meg kézzel a címet.');
    }
  }

  /** "Kapcsolat ellenőrzése" gomb — csak teszt, NEM ment/navigál. */
  async checkConnection(): Promise<void> {
    if (this.form.invalid) return;
    const candidate = this.setup.buildCandidateUrl(this.form.getRawValue().serverUrl ?? '');
    this.checking.set(true);
    const result = await this.setup.checkHealth(candidate);
    this.checking.set(false);
    this.checkStatus.set(result.kind);
  }

  /** "Mentés" gomb — élesíti és perzisztálja a base-URL-t, majd a bejelentkezésre lép. */
  async save(): Promise<void> {
    if (this.form.invalid) return;
    const candidate = this.setup.buildCandidateUrl(this.form.getRawValue().serverUrl ?? '');
    this.saving.set(true);
    await this.setup.commit(candidate);
    this.saving.set(false);
    void this.router.navigateByUrl('/');
  }

  goToForm(): void {
    this.stopQrScan();
    this.step.set('form');
    this.qrError.set(null);
  }

  goToQr(): void {
    this.step.set('qr');
    this.qrError.set(null);
    void this.startQrScan();
  }

  /** A QR beolvasása csak kitölti a mezőt — a felhasználó utána ugyanúgy ellenőriz/ment. */
  onQrDecoded(text: string): void {
    this.stopQrScan();
    const candidate = this.setup.buildCandidateUrl(text);
    this.form.patchValue({ serverUrl: candidate });
    this.checkStatus.set('idle');
    this.step.set('form');
  }

  // ─── Kamera/QR-plumbing — NEM unit-tesztelt (jsdomban nincs getUserMedia); a valós
  // eszközön/emulátoron végzett kézi kör igazolja (lásd zárójelentés). ──────────────────

  private async startQrScan(): Promise<void> {
    let stream: MediaStream;
    try {
      stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
    } catch {
      this.qrError.set('Nincs hozzáférés a kamerához. Engedélyezd a Beállításokban, vagy térj vissza a kézi megadáshoz.');
      return;
    }
    this.mediaStream = stream;

    const video = this.qrVideoRef()?.nativeElement;
    if (!video) {
      this.stopQrScan();
      return;
    }
    video.srcObject = stream;
    await video.play();

    const canvas = document.createElement('canvas');
    const canvasCtx = canvas.getContext('2d');

    const scanFrame = () => {
      if (!this.mediaStream) return; // leállítva
      if (canvasCtx && video.readyState === video.HAVE_ENOUGH_DATA) {
        canvas.width = video.videoWidth;
        canvas.height = video.videoHeight;
        canvasCtx.drawImage(video, 0, 0, canvas.width, canvas.height);
        const imageData = canvasCtx.getImageData(0, 0, canvas.width, canvas.height);
        const code = jsQR(imageData.data, imageData.width, imageData.height);
        if (code?.data) {
          this.onQrDecoded(code.data);
          return;
        }
      }
      this.qrFrameHandle = requestAnimationFrame(scanFrame);
    };
    this.qrFrameHandle = requestAnimationFrame(scanFrame);
  }

  private stopQrScan(): void {
    if (this.qrFrameHandle !== null) {
      cancelAnimationFrame(this.qrFrameHandle);
      this.qrFrameHandle = null;
    }
    this.mediaStream?.getTracks().forEach((track) => track.stop());
    this.mediaStream = null;
  }
}
