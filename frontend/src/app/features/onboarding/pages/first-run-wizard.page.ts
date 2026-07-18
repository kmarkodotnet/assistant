import { Component, ChangeDetectionStrategy, inject, signal, viewChild, ElementRef, OnInit, OnDestroy } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { TranslateModule } from '@ngx-translate/core';
import jsQR from 'jsqr';
import { NativeSetupService } from '../../../core/platform/native-setup.service';

type WizardStep = 'searching' | 'manual' | 'qr';

/**
 * Android-port M3.3 (08-android-port-terv-full.md, "Első-indítás varázsló TELJES
 * fallback-lánccal"): mDNS (NsdManager) → találat → az NSD IP-jére csatlakozás → mDNS-bukás
 * (AP-izoláció/mesh) → kézi IP-megadás → utolsó mentsvár QR (a pontos URL-lel, IP-alapút is
 * tud). Minden lépés a `NativeSetupService.testConnection()`-en át validál, mielőtt
 * `commit()`-tel élesítené a base-URL-t és a dashboardra navigálna.
 *
 * A kamera/QR-plumbing (`startQrScan`/`stopQrScan`) szándékosan KÜLÖN metódusokban él a
 * döntési logikától (`startDiscovery`/`submitManual`/`onQrDecoded`/`tryConnect`) — jsdomban
 * nincs `getUserMedia`, ezért a unit-tesztek (lásd .spec.ts) csak a döntési logikát fedik,
 * a kamera-utat manuális/emulátoros próba igazolja (lásd zárójelentés).
 */
@Component({
  selector: 'app-first-run-wizard',
  standalone: true,
  imports: [ReactiveFormsModule, TranslateModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-screen flex items-center justify-center p-6" data-testid="onboarding-wizard">
      <div class="max-w-md w-full bg-[var(--color-surface)] border border-[var(--color-border)] rounded-xl p-6 space-y-5">
        <h1 class="text-lg font-semibold">Family OS szerver keresése</h1>

        @switch (step()) {
          @case ('searching') {
            <div class="flex flex-col items-center gap-3 py-6" data-testid="onboarding-searching">
              <span class="animate-pulse text-4xl">📡</span>
              <p class="text-sm text-[var(--color-text-muted)] text-center">
                Otthoni hálózat keresése (mDNS)…
              </p>
            </div>
          }
          @case ('manual') {
            <div data-testid="onboarding-manual" class="space-y-3">
              @if (errorMessage()) {
                <p class="text-sm text-danger-600" data-testid="onboarding-error">{{ errorMessage() }}</p>
              }
              <form [formGroup]="manualForm" (ngSubmit)="submitManual()" class="space-y-3">
                <div>
                  <label class="text-sm font-medium">Szerver IP-je vagy címe</label>
                  <input
                    data-testid="onboarding-manual-input"
                    formControlName="serverUrl"
                    type="text"
                    placeholder="192.168.1.50 vagy family-os.local"
                    class="mt-1 w-full border border-[var(--color-border)] rounded-lg px-3 py-2 text-sm"
                  />
                </div>
                <button
                  data-testid="onboarding-manual-submit"
                  type="submit"
                  [disabled]="manualForm.invalid || testing()"
                  class="w-full bg-primary-600 text-white px-4 py-2 rounded-lg hover:bg-primary-700 disabled:opacity-50"
                >
                  {{ testing() ? 'Csatlakozás…' : 'Csatlakozás' }}
                </button>
              </form>
              <button data-testid="onboarding-goto-qr" type="button" (click)="goToQr()" class="w-full text-sm text-[var(--color-text-muted)] underline">
                Inkább QR-kódot olvasnék be
              </button>
              <button data-testid="onboarding-retry-search" type="button" (click)="startDiscovery()" class="w-full text-sm text-[var(--color-text-muted)] underline">
                Keresés újra (mDNS)
              </button>
            </div>
          }
          @case ('qr') {
            <div data-testid="onboarding-qr" class="space-y-3">
              @if (errorMessage()) {
                <p class="text-sm text-danger-600" data-testid="onboarding-error">{{ errorMessage() }}</p>
              }
              <video #qrVideo class="w-full rounded-lg bg-black aspect-square" muted playsinline data-testid="onboarding-qr-video"></video>
              <p class="text-xs text-[var(--color-text-muted)] text-center">
                Irányítsd a kamerát a webes "Mobil" beállítás-oldalon megjelenő QR-kódra.
              </p>
              <button data-testid="onboarding-goto-manual" type="button" (click)="goToManual()" class="w-full text-sm text-[var(--color-text-muted)] underline">
                Vissza a kézi megadáshoz
              </button>
            </div>
          }
        }
      </div>
    </div>
  `,
})
export class FirstRunWizardPage implements OnInit, OnDestroy {
  private readonly setup = inject(NativeSetupService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);

  private readonly qrVideoRef = viewChild<ElementRef<HTMLVideoElement>>('qrVideo');

  readonly step = signal<WizardStep>('searching');
  readonly testing = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly manualForm = this.fb.group({
    serverUrl: ['', [Validators.required, Validators.pattern(/^(https?:\/\/)?[a-zA-Z0-9.-]+(:[0-9]{1,5})?\/?$/)]],
  });

  private mediaStream: MediaStream | null = null;
  private qrFrameHandle: number | null = null;

  ngOnInit(): void {
    void this.startDiscovery();
  }

  ngOnDestroy(): void {
    this.stopQrScan();
  }

  /** M3.3 1. lépés: mDNS-felderítés. Timeout/nincs találat esetén a kézi megadásra lép —
   * ez a fallback-lánc VÁRT ága (AP-izoláció/mesh), nem hibaállapot. */
  async startDiscovery(): Promise<void> {
    this.step.set('searching');
    this.errorMessage.set(null);
    const candidate = await this.setup.discoverViaMdns();
    if (!candidate) {
      this.goToManual('Nem található family-os szerver a helyi hálózaton. Add meg kézzel az IP-t, vagy olvasd be a QR-kódot.');
      return;
    }
    await this.tryConnect(candidate, () =>
      this.goToManual('A talált szerver nem válaszol. Add meg kézzel az IP-t, vagy olvasd be a QR-kódot.')
    );
  }

  goToManual(message?: string): void {
    this.stopQrScan();
    this.step.set('manual');
    this.errorMessage.set(message ?? null);
  }

  goToQr(): void {
    this.step.set('qr');
    this.errorMessage.set(null);
    void this.startQrScan();
  }

  /** M3.3 kézi IP-megadás lépés. */
  async submitManual(): Promise<void> {
    if (this.manualForm.invalid) return;
    const raw = this.manualForm.getRawValue().serverUrl ?? '';
    const candidate = this.setup.buildCandidateUrl(raw);
    await this.tryConnect(candidate, () =>
      this.errorMessage.set('Nem sikerült csatlakozni ehhez a címhez. Ellenőrizd az IP-t, vagy próbáld a QR-kódot.')
    );
  }

  /** M3.3 utolsó mentsvár: a QR-kamera egy sikeres dekódolás után ide hív vissza a
   * beolvasott szöveggel (a webes "Mobil" oldal — M3.4 — a pontos URL-t kódolja QR-be). */
  async onQrDecoded(text: string): Promise<void> {
    this.stopQrScan();
    const candidate = this.setup.buildCandidateUrl(text);
    await this.tryConnect(candidate, () =>
      this.errorMessage.set('A beolvasott QR-kód nem egy elérhető family-os szerverre mutat.')
    );
  }

  private async tryConnect(candidate: string, onFail: () => void): Promise<void> {
    this.testing.set(true);
    const ok = await this.setup.testConnection(candidate);
    this.testing.set(false);
    if (ok) {
      this.setup.commit(candidate);
      void this.router.navigateByUrl('/');
    } else {
      onFail();
    }
  }

  // ─── Kamera/QR-plumbing — NEM unit-tesztelt (jsdomban nincs getUserMedia); a valós
  // eszközön/emulátoron végzett kézi kör igazolja (lásd zárójelentés). ──────────────────

  private async startQrScan(): Promise<void> {
    let stream: MediaStream;
    try {
      stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
    } catch {
      this.errorMessage.set('Nincs hozzáférés a kamerához. Engedélyezd a Beállításokban, vagy térj vissza a kézi megadáshoz.');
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
          void this.onQrDecoded(code.data);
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
