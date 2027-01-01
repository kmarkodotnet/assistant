import { Injectable, inject } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import type { QaStreamDoneEvent } from '../../features/search/models/search.dto';
import { PlatformService } from '../platform/platform.service';

/**
 * Client for the qa-stream SignalR hub (07-llm-melyebb-integracio A2) — the first SignalR
 * connection on the frontend side (`NotificationsHub`/`DocumentsHub` exist on the backend but
 * nothing here has ever consumed them). Cookie-based auth carries over automatically for a
 * same-origin WebSocket handshake, same as every other API call — no token wiring needed.
 */
@Injectable({ providedIn: 'root' })
export class QaStreamService {
  private readonly platform = inject(PlatformService);
  private connection: signalR.HubConnection | null = null;
  private startPromise: Promise<void> | null = null;

  /** Establishes (or reuses) the hub connection and returns this client's connectionId — the
   * caller must send it back in the search request's `connectionId` field. Throws if the
   * connection cannot be established; callers should catch this and fall back to a
   * non-streamed request. */
  async ensureConnected(): Promise<string> {
    if (!this.connection) {
      // M1.3 (X5-döntés): a hub-URL-t is a PlatformService.getApiBaseUrl() mögé kötjük —
      // weben '' (same-origin relatív URL, változatlan), natívon a szerver LAN-alap-URL-je.
      // Az HttpClient-lánc baseUrlInterceptor-a ide nem ér el (ez a SignalR-kliens saját
      // URL-je, nem HttpClient-kérés), ezért itt közvetlenül a PlatformService-t hívjuk.
      const baseUrl = this.platform.getApiBaseUrl();
      this.connection = new signalR.HubConnectionBuilder()
        .withUrl(`${baseUrl}/hubs/qa-stream`)
        .withAutomaticReconnect()
        .build();
    }

    if (this.connection.state === signalR.HubConnectionState.Disconnected) {
      this.startPromise = this.connection.start();
    }
    if (this.startPromise) {
      await this.startPromise;
    }

    if (!this.connection.connectionId) {
      throw new Error('SignalR connection established but connectionId is unavailable.');
    }
    return this.connection.connectionId;
  }

  /** Registers listeners scoped to a single requestId, resolving once the terminal
   * `qaStreamDone` event for THAT request arrives — `onChunk` fires for each incremental
   * `qaStreamChunk` in between. Listeners are removed as soon as the matching done event
   * arrives, so concurrent streams on the same connection don't leak handlers. */
  streamAnswer(requestId: string, onChunk: (text: string) => void): Promise<QaStreamDoneEvent> {
    const connection = this.connection;
    if (!connection) {
      return Promise.reject(new Error('ensureConnected() must resolve before streamAnswer().'));
    }

    return new Promise<QaStreamDoneEvent>((resolve) => {
      const chunkHandler = (evt: { requestId: string; text: string }) => {
        if (evt.requestId === requestId) onChunk(evt.text);
      };
      const doneHandler = (evt: QaStreamDoneEvent) => {
        if (evt.requestId !== requestId) return;
        connection.off('qaStreamChunk', chunkHandler);
        connection.off('qaStreamDone', doneHandler);
        resolve(evt);
      };

      connection.on('qaStreamChunk', chunkHandler);
      connection.on('qaStreamDone', doneHandler);
    });
  }
}
