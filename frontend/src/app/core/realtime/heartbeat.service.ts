import { Injectable, signal, inject, OnDestroy } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { Network } from '@capacitor/network';
import type { PluginListenerHandle } from '@capacitor/core';

@Injectable({ providedIn: 'root' })
export class HeartbeatService implements OnDestroy {
  private http = inject(HttpClient);
  private failCount = 0;
  private intervalId?: ReturnType<typeof setInterval>;
  private networkListenerHandle?: PluginListenerHandle;

  readonly isOffline = signal(false);

  start(): void {
    this.intervalId = setInterval(() => void this.doPing(), 60_000);
    void this.doPing();
    void this.listenForNetworkChanges();
  }

  ngOnDestroy(): void {
    if (this.intervalId) clearInterval(this.intervalId);
    void this.networkListenerHandle?.remove();
  }

  retry(): void {
    this.failCount = 0;
    void this.doPing();
  }

  /**
   * M3.5 (08-android-port-terv-full.md, "M3-d" feloldva): a Capacitor Network plugin
   * `networkStatusChange` eseménye AZONNAL jelzi az offline állapotot — nem várunk a
   * 3 sikertelen heartbeat-pingre, ami kb. 3 perc késést jelentene (60s intervallum ×
   * 3 hiba). Visszatéréskor `retry()`-t hívunk, ami azonnal újra pingel és nullázza a
   * failCount-ot. A Network plugin webes implementációja a böngésző `online`/`offline`
   * eseményeire épül, ezért ez a viselkedés weben is aktív — nulla regresszió, csak
   * gyorsabb reakció (a heartbeat-fallback ugyanúgy fut, ha a plugin nem jelezne).
   */
  private async listenForNetworkChanges(): Promise<void> {
    this.networkListenerHandle = await Network.addListener('networkStatusChange', (status) => {
      if (!status.connected) {
        this.failCount = 0;
        this.isOffline.set(true);
      } else {
        this.retry();
      }
    });
  }

  private async doPing(): Promise<void> {
    try {
      await firstValueFrom(this.http.get('/api/v1/system/heartbeat'));
      this.failCount = 0;
      this.isOffline.set(false);
    } catch {
      this.failCount++;
      if (this.failCount >= 3) {
        this.isOffline.set(true);
      }
    }
  }
}
