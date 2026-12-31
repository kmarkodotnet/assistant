import { Component, ChangeDetectionStrategy, inject, signal, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { TranslateModule } from '@ngx-translate/core';
import { firstValueFrom } from 'rxjs';
import { LocalNotifications } from '@capacitor/local-notifications';
import { ButtonComponent } from '../../../shared/ui/button.component';
import { NotificationService } from '../../../core/notifications/notification.service';
import { PlatformService } from '../../../core/platform/platform.service';
import { PreferencesApiService } from '../services/preferences.api';
import type { CurrentUserDto } from '../../../core/auth/current-user.dto';

@Component({
  selector: 'app-preferences-page',
  standalone: true,
  imports: [ReactiveFormsModule, TranslateModule, ButtonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form [formGroup]="form" (ngSubmit)="save()" class="flex flex-col gap-6">
      <div>
        <label class="flex items-center gap-3 cursor-pointer">
          <input data-testid="prefs-email-enabled" formControlName="emailEnabled" type="checkbox"
            class="w-4 h-4 rounded text-primary-600">
          <span class="text-sm font-medium">Email értesítések engedélyezése</span>
        </label>
        <p class="text-xs text-[var(--color-text-muted)] mt-1">Az email értesítés a háztartási SMTP konfigurálása után válik aktívvá.</p>
      </div>

      <div class="grid grid-cols-2 gap-4">
        <div>
          <label class="text-sm font-medium block mb-1">Csendes óra kezdete</label>
          <input data-testid="prefs-quiet-start" formControlName="quietHoursStart" type="time"
            class="w-full border border-[var(--color-border)] rounded-lg px-3 py-2 text-sm">
        </div>
        <div>
          <label class="text-sm font-medium block mb-1">Csendes óra vége</label>
          <input data-testid="prefs-quiet-end" formControlName="quietHoursEnd" type="time"
            class="w-full border border-[var(--color-border)] rounded-lg px-3 py-2 text-sm">
        </div>
      </div>

      <div>
        <ui-button type="submit" data-testid="prefs-save">Mentés</ui-button>
      </div>
    </form>

    <!-- Android-port M5.2 (08-android-port-terv-full.md): az emlékeztető-tükrözés pontos
         időzítéséhez (AlarmManager exact alarm) Android 12+-on a felhasználónak külön
         engedélyt kell adnia - weben ez a blokk nem jelenik meg (nincs mit beállítani). -->
    @if (showExactAlarmSection()) {
      <div class="mt-8 pt-6 border-t border-[var(--color-border)] space-y-2" data-testid="prefs-exact-alarm-section">
        <p class="text-sm font-medium">Pontos idejű emlékeztető-értesítések</p>
        <p class="text-xs text-[var(--color-text-muted)]">
          Ahhoz, hogy a közelgő emlékeztetők a pontos időpontban szólaljanak meg (ne csak
          nagyjából), az Android rendszer egy külön engedélyt kér.
        </p>
        <p class="text-sm" data-testid="prefs-exact-alarm-status">
          Állapot: {{ exactAlarmStatus() === 'granted' ? 'engedélyezve' : exactAlarmStatus() === 'denied' ? 'nincs engedélyezve' : 'ismeretlen' }}
        </p>
        @if (exactAlarmStatus() !== 'granted') {
          <ui-button data-testid="prefs-exact-alarm-request" (click)="requestExactAlarmPermission()">
            Engedély megadása
          </ui-button>
        }
      </div>
    }
  `,
})
export class PreferencesPage implements OnInit {
  private api = inject(PreferencesApiService);
  private notify = inject(NotificationService);
  private fb = inject(FormBuilder);
  private platform = inject(PlatformService);

  form = this.fb.group({
    emailEnabled: [false],
    quietHoursStart: ['22:00'],
    quietHoursEnd: ['07:00'],
  });

  /** Natívon igaz — weben az exact-alarm engedélynek nincs értelme (nincs AlarmManager). */
  readonly showExactAlarmSection = signal(this.platform.isNative());
  readonly exactAlarmStatus = signal<'granted' | 'denied' | 'unknown'>('unknown');

  async ngOnInit(): Promise<void> {
    try {
      const resp = await firstValueFrom(this.api.get());
      const user = resp as unknown as CurrentUserDto;
      if (user.preferences) {
        const p = user.preferences;
        this.form.patchValue({
          emailEnabled: p.emailEnabled,
          quietHoursStart: p.quietHoursStart ?? '22:00',
          quietHoursEnd: p.quietHoursEnd ?? '07:00',
        });
      }
    } catch { /* silent */ }

    if (this.showExactAlarmSection()) {
      await this.refreshExactAlarmStatus();
    }
  }

  /** A rendszer "Pontos riasztások" beállítás-képernyőjét nyitja meg (M5.2) — nem
   * kényszerítjük, a felhasználó dönt; visszatéréskor frissítjük az állapotot. */
  async requestExactAlarmPermission(): Promise<void> {
    try {
      await LocalNotifications.changeExactNotificationSetting();
    } catch { /* silent */ }
    await this.refreshExactAlarmStatus();
  }

  private async refreshExactAlarmStatus(): Promise<void> {
    try {
      const result = await LocalNotifications.checkExactNotificationSetting();
      this.exactAlarmStatus.set(result.exact_alarm === 'granted' ? 'granted' : 'denied');
    } catch {
      this.exactAlarmStatus.set('unknown');
    }
  }

  async save(): Promise<void> {
    try {
      const v = this.form.getRawValue();
      await firstValueFrom(this.api.patch({
        emailEnabled: v.emailEnabled ?? false,
        quietHoursStart: v.quietHoursStart,
        quietHoursEnd: v.quietHoursEnd,
      }));
      this.notify.success('Beállítások mentve.');
    } catch {
      this.notify.error('Nem sikerült menteni a beállításokat.');
    }
  }
}
