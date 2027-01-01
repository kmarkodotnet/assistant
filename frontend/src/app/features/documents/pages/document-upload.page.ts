import { Component, ChangeDetectionStrategy, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { TranslateModule } from '@ngx-translate/core';
import { DocumentsFacade } from '../services/documents.facade';
import { UploadQueueService } from '../services/upload-queue.service';
import { DropzoneComponent } from '../components/dropzone.component';
import { ButtonComponent } from '../../../shared/ui/button.component';
import { BadgeComponent } from '../../../shared/ui/badge.component';
import { PlatformService } from '../../../core/platform/platform.service';
import { CameraCaptureService } from '../../../core/platform/camera-capture.service';
import { ShareIntentService } from '../../../core/platform/share-intent.service';

@Component({
  selector: 'app-document-upload-page',
  standalone: true,
  imports: [RouterLink, TranslateModule, DropzoneComponent, ButtonComponent, BadgeComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="max-w-2xl mx-auto">
      <div class="flex items-center gap-4 mb-6">
        <button (click)="back()" class="text-[var(--color-text-muted)] hover:text-[var(--color-text)]">← Vissza</button>
        <h1 class="text-xl font-bold">Dokumentum feltöltése</h1>
      </div>

      @if (sharedFiles().length > 0) {
        <div class="mb-4 border border-[var(--color-border)] rounded-lg p-4 bg-gray-50 dark:bg-gray-800" data-testid="share-intent-panel">
          <p class="text-sm font-medium mb-2">Megosztott fájlok várnak feltöltésre:</p>
          <ul class="text-sm mb-3 list-disc list-inside">
            @for (f of sharedFiles(); track f.name) { <li>{{ f.name }}</li> }
          </ul>
          <div class="flex gap-2">
            <ui-button (click)="confirmSharedUpload()" data-testid="share-intent-confirm-btn">Feltöltés</ui-button>
            <ui-button variant="ghost" (click)="dismissSharedFiles()" data-testid="share-intent-dismiss-btn">Elvetés</ui-button>
          </div>
        </div>
      }

      @if (platform.isNative()) {
        <ui-button variant="ghost" (click)="capturePhoto()" data-testid="documents-camera-btn" class="mb-4 inline-block">
          📷 Fotózás
        </ui-button>
      }

      <app-dropzone (filesSelected)="onFiles($event)" />

      @if (uploadQueue.queue().length > 0) {
        <div class="mt-4 flex items-center justify-between rounded-lg border border-warn-200 bg-warn-50 px-4 py-2" data-testid="upload-queue-banner">
          <span class="text-sm text-warn-800">{{ uploadQueue.queue().length }} feltöltés vár (offline)</span>
        </div>
        <div class="mt-3 flex flex-col gap-2">
          @for (q of uploadQueue.queue(); track q.id) {
            <div class="flex items-center justify-between border border-[var(--color-border)] rounded-lg px-4 py-2" data-testid="upload-queue-item">
              <div class="min-w-0">
                <span class="text-sm truncate block">{{ q.fileName }}</span>
                @if (q.status === 'failed') {
                  <!-- SÚLYOS #6 (code review 2027-01-01): 5 sikertelen próbálkozás után az
                       automatikus retry leáll — a felhasználó dönt. -->
                  <span class="text-xs text-danger-600" data-testid="upload-queue-failed-label">Sikertelen</span>
                }
              </div>
              <div class="flex items-center gap-3 shrink-0">
                @if (q.status === 'failed') {
                  <button class="text-xs text-primary-600 underline" (click)="retryQueued(q.id)" data-testid="upload-queue-retry-btn">Újra</button>
                }
                <button class="text-xs text-danger-600 underline" (click)="removeQueued(q.id)" data-testid="upload-queue-remove-btn">Törlés</button>
              </div>
            </div>
          }
        </div>
      }

      @if (facade.uploads().length > 0) {
        <div class="mt-6 flex flex-col gap-3">
          @for (item of facade.uploads(); track item.file.name) {
            <div class="border border-[var(--color-border)] rounded-lg p-4">
              <div class="flex items-center justify-between mb-2">
                <span class="text-sm font-medium truncate">{{ item.file.name }}</span>
                <ui-badge [variant]="item.status === 'done' ? 'success' : item.status === 'error' || item.status === 'duplicate' ? 'danger' : item.status === 'queued' ? 'warn' : 'info'">
                  {{ uploadLabel(item.status) }}
                </ui-badge>
              </div>
              @if (item.status === 'uploading') {
                <div class="w-full bg-gray-200 rounded-full h-1.5">
                  <div class="bg-primary-600 h-1.5 rounded-full transition-all" [style.width]="item.progress + '%'"></div>
                </div>
              }
              @if (item.status === 'duplicate') {
                <p class="text-xs text-warn-700 mt-1">Ez a fájl már létezik.
                  @if (item.existingId) {
                    <a [routerLink]="['/documents', item.existingId]" class="underline ml-1">Megnyitom a meglévőt →</a>
                  }
                </p>
              }
              @if (item.status === 'queued') {
                <p class="text-xs text-warn-700 mt-1">Nincs hálózat — automatikusan felmegy, amint visszatér a kapcsolat.</p>
              }
              @if (item.error) {
                <p class="text-xs text-danger-600 mt-1">{{ item.error }}</p>
              }
            </div>
          }
          <ui-button variant="ghost" (click)="clearAndBack()" data-testid="upload-done-btn">Kész</ui-button>
        </div>
      }
    </div>
  `,
})
export class DocumentUploadPage {
  facade = inject(DocumentsFacade);
  uploadQueue = inject(UploadQueueService);
  platform = inject(PlatformService);
  private router = inject(Router);
  private camera = inject(CameraCaptureService);
  private shareIntent = inject(ShareIntentService);

  /** M4.2 — a megosztásból érkezett, még meg nem erősített fájlok (a felhasználó dönt a
   * "Feltöltés"/"Elvetés" gombon). */
  sharedFiles = signal<File[]>(this.shareIntent.consume());

  onFiles(files: File[]): void { void this.facade.uploadFiles(files); }
  back(): void { void this.router.navigate(['/documents']); }
  clearAndBack(): void { this.facade.clearUploads(); void this.router.navigate(['/documents']); }

  /** M4.1 — natív "Fotózás" gomb; a kész fotót a meglévő upload-úton küldi tovább. A
   * felhasználó általi megszakítás (Camera plugin reject) csendes no-op. */
  async capturePhoto(): Promise<void> {
    try {
      const file = await this.camera.capturePhoto();
      if (file) {
        void this.facade.uploadFiles([file]);
      }
    } catch {
      // Megszakított fotózás / natív hiba — nincs teendő (a felhasználó újra próbálhatja).
    }
  }

  confirmSharedUpload(): void {
    const files = this.sharedFiles();
    this.sharedFiles.set([]);
    void this.facade.uploadFiles(files);
  }

  dismissSharedFiles(): void {
    this.sharedFiles.set([]);
  }

  removeQueued(id: string): void {
    void this.uploadQueue.removeFromQueue(id);
  }

  /** SÚLYOS #6 (code review 2027-01-01) — a `failed` sorelem "Újra" gombja. */
  retryQueued(id: string): void {
    void this.uploadQueue.retryNow(id);
  }

  uploadLabel(status: string): string {
    switch (status) {
      case 'pending': return 'Várakozik';
      case 'uploading': return 'Feltöltés...';
      case 'done': return 'Kész';
      case 'duplicate': return 'Már létezik';
      case 'queued': return 'Sorba állítva (offline)';
      case 'error': return 'Hiba';
      default: return status;
    }
  }
}
