import { Injectable } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import type { QaStreamDoneEvent } from '../../features/search/models/search.dto';

/**
 * Client for the qa-stream SignalR hub (07-llm-melyebb-integracio A2) — the first SignalR
 * connection on the frontend side (`NotificationsHub`/`DocumentsHub` exist on the backend but
 * nothing here has ever consumed them). Cookie-based auth carries over automatically for a
 * same-origin WebSocket handshake, same as every other API call — no token wiring needed.
 */
@Injectable({ providedIn: 'root' })
export class QaStreamService {
  private connection: signalR.HubConnection | null = null;
  private startPromise: Promise<void> | null = null;

  /** Establishes (or reuses) the hub connection and returns this client's connectionId — the
   * caller must send it back in the search request's `connectionId` field. Throws if the
   * connection cannot be established; callers should catch this and fall back to a
   * non-streamed request. */
  async ensureConnected(): Promise<string> {
    if (!this.connection) {
      this.connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/qa-stream')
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
