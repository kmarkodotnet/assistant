import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SearchApiService } from './search.api';
import { NotificationService } from '../../../core/notifications/notification.service';
import { QaStreamService } from '../../../core/realtime/qa-stream.service';
import type {
  SearchRequest,
  SearchResponse,
  SavedSearchDto,
  SearchEntry,
  ConversationTurn,
  ClarifyOption,
} from '../models/search.dto';

function generateRequestId(): string {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `req-${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

/** Utolsó 6 forduló, amelyeknek valódi Q&A válaszuk volt (07-llm-melyebb-integracio A1) —
 * Filter/Text/Semantic módú előzmény-bejegyzéseknek nincs answerSummary-juk, ezek kimaradnak. */
const MAX_CONVERSATION_TURNS = 6;

function buildConversation(history: SearchEntry[]): ConversationTurn[] {
  return history
    // A clarify-választ VÁRÓ bejegyzések (07-llm-melyebb-integracio B3) is bekerülnek — a
    // clarifyQuestion lesz az answerSummary, ugyanúgy, mint egy sima Q&A válasz.
    .filter(e => !!e.response.answer || !!e.response.clarifyQuestion)
    .slice(-MAX_CONVERSATION_TURNS)
    .map(e => ({
      question: e.query.query,
      answerSummary: e.response.answer ?? e.response.clarifyQuestion!,
      referencedIds: e.response.answerSources ?? [],
    }));
}

function findPendingEntry(
  history: SearchEntry[],
  proposalToken: string,
): SearchEntry | undefined {
  return history.find(
    e =>
      e.response.toolCallProposal?.proposalToken === proposalToken &&
      (e.toolCallStatus ?? 'pending') === 'pending',
  );
}

function findPendingBatchEntry(
  history: SearchEntry[],
  batchProposalTokens: string[],
): SearchEntry | undefined {
  return history.find(
    e =>
      e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') ===
        batchProposalTokens.join(',') &&
      (e.toolCallBatchStatus ?? 'pending') === 'pending',
  );
}

@Injectable({ providedIn: 'root' })
export class SearchFacade {
  private api = inject(SearchApiService);
  private notify = inject(NotificationService);
  private qaStream = inject(QaStreamService);

  readonly history = signal<SearchEntry[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly savedSearches = signal<SavedSearchDto[]>([]);

  async ask(query: SearchRequest): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const conversation = buildConversation(this.history());
      const requestId = generateRequestId();

      // Opt-in streaming (07-llm-melyebb-integracio A2): if the hub can't be reached, silently
      // fall back to the plain request — a broken SignalR connection must never break search.
      let connectionId: string | null = null;
      try {
        connectionId = await this.qaStream.ensureConnected();
      } catch {
        connectionId = null;
      }

      const requestToSend: SearchRequest = {
        ...query,
        ...(conversation.length > 0 ? { conversation } : {}),
        ...(connectionId ? { stream: true, connectionId, requestId } : {}),
      };

      const response: SearchResponse = await firstValueFrom(this.api.search(requestToSend));

      // The backend only ever leaves `answer` unset for a Qa-mode request when it actually
      // started streaming (aggregate/no-data/non-Qa responses always populate it synchronously)
      // — so this combination is an unambiguous "wait for SignalR" signal.
      const isStreaming = connectionId != null && response.modeUsed === 'Qa' && response.answer == null;

      const entry: SearchEntry = {
        query,
        response,
        timestamp: new Date(),
        streaming: isStreaming,
        ...(isStreaming ? { requestId } : {}),
        ...(response.toolCallProposal ? { toolCallStatus: 'pending' as const } : {}),
        ...(response.toolCallProposalBatch ? { toolCallBatchStatus: 'pending' as const } : {}),
      };
      this.history.update(h => [...h, entry]);

      if (isStreaming) {
        await this.consumeStream(requestId);
      }
    } catch (err) {
      // Distinguish HTTP 501 (Command mode not enabled) from other errors
      const errorMessage = this.getErrorMessage(err);
      this.error.set(errorMessage);
      this.notify.error(errorMessage);
    } finally {
      this.loading.set(false);
    }
  }

  private async consumeStream(requestId: string): Promise<void> {
    const appendChunk = (text: string) => {
      this.history.update(h =>
        h.map(e =>
          e.requestId === requestId
            ? { ...e, response: { ...e.response, answer: (e.response.answer ?? '') + text } }
            : e,
        ),
      );
    };

    const done = await this.qaStream.streamAnswer(requestId, appendChunk);

    this.history.update(h =>
      h.map(e =>
        e.requestId === requestId
          ? {
              ...e,
              streaming: false,
              // fallback:true means HallucinationGuard rejected the answer (or the closing JSON
              // never parsed) — discard whatever was buffered from PushChunkAsync and show the
              // fallback text instead, exactly like the non-streamed path always has.
              response: {
                ...e.response,
                answer: done.answer,
                answerSources: done.fallback ? [] : done.citedSourceIds,
                confidence: done.confidence,
              },
            }
          : e,
      ),
    );
  }

  private getErrorMessage(error: unknown): string {
    // Check if error is HttpErrorResponse with status 501
    if (
      error &&
      typeof error === 'object' &&
      'status' in error &&
      'error' in error &&
      (error as { status: number }).status === 501
    ) {
      return 'A parancs mód jelenleg nincs bekapcsolva ezen a szerveren.';
    }
    // Default generic error message for all other errors
    return 'Nem sikerült végrehajtani a keresést.';
  }

  clearHistory(): void {
    this.history.set([]);
  }

  /**
   * A felhasználó egy clarify-gombot választott (07-llm-melyebb-integracio B3). A választott
   * opció `ref` szövege megy a következő kör `query`-jébe; a `conversation` (buildConversation
   * a `history()`-ból, ami már tartalmazza ezt a clarify-bejegyzést) adja a kontextust, hogy a
   * planner a TELJES tool-hívást újra összeállíthassa, ne csak a tisztázott mezőt.
   */
  async chooseClarifyOption(entry: SearchEntry, option: ClarifyOption): Promise<void> {
    this.history.update(h => h.map(e => (e === entry ? { ...e, clarifyAnswered: true } : e)));

    await this.ask({
      query: option.ref,
      mode: entry.query.mode,
      page: entry.query.page ?? 1,
      pageSize: entry.query.pageSize ?? 20,
    });
  }

  /** api-design.md §16.3.1 — a javaslat végrehajtása jóváhagyás után. */
  async confirmToolCall(proposalToken: string): Promise<void> {
    if (!findPendingEntry(this.history(), proposalToken)) return;

    this.history.update(h =>
      h.map(e =>
        e.response.toolCallProposal?.proposalToken === proposalToken
          ? { ...e, toolCallStatus: 'executing' }
          : e,
      ),
    );

    try {
      const result = await firstValueFrom(this.api.confirmToolCall(proposalToken));
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposal?.proposalToken === proposalToken
            ? { ...e, toolCallStatus: 'executed', toolCallResult: result }
            : e,
        ),
      );
    } catch {
      // Hiba esetén nulla módosítás történt a backenden — a kártya visszaáll
      // pending állapotba, hogy a felhasználó újrapróbálhassa vagy elutasíthassa.
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposal?.proposalToken === proposalToken
            ? { ...e, toolCallStatus: 'pending' }
            : e,
        ),
      );
      this.notify.error('Nem sikerült végrehajtani a parancsot.');
    }
  }

  /** api-design.md §16.3.2 — a javaslat elvetése, nulla adatváltozással. */
  async rejectToolCall(proposalToken: string, reason?: string): Promise<void> {
    if (!findPendingEntry(this.history(), proposalToken)) return;

    this.history.update(h =>
      h.map(e =>
        e.response.toolCallProposal?.proposalToken === proposalToken
          ? { ...e, toolCallStatus: 'executing' }
          : e,
      ),
    );

    try {
      await firstValueFrom(this.api.rejectToolCall(proposalToken, reason));
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposal?.proposalToken === proposalToken
            ? { ...e, toolCallStatus: 'rejected' }
            : e,
        ),
      );
    } catch {
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposal?.proposalToken === proposalToken
            ? { ...e, toolCallStatus: 'pending' }
            : e,
        ),
      );
      this.notify.error('Nem sikerült elutasítani a parancsot.');
    }
  }

  /** api-design.md §16.3.3 (07-llm-melyebb-integracio C2) — egy jóváhagyással hajtja végre a
   * batch MINDEN tételét; a válasz tételenkénti siker/hiba, sosem all-or-nothing (nincs
   * batch-szintű token/rollback — lásd ConfirmToolCallBatchCommandHandler). */
  async confirmToolCallBatch(proposalTokens: string[]): Promise<void> {
    if (!findPendingBatchEntry(this.history(), proposalTokens)) return;

    this.history.update(h =>
      h.map(e =>
        e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') === proposalTokens.join(',')
          ? { ...e, toolCallBatchStatus: 'executing' }
          : e,
      ),
    );

    try {
      const results = await firstValueFrom(this.api.confirmToolCallBatch(proposalTokens));
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') === proposalTokens.join(',')
            ? { ...e, toolCallBatchStatus: 'executed', toolCallBatchResults: results }
            : e,
        ),
      );
    } catch {
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') === proposalTokens.join(',')
            ? { ...e, toolCallBatchStatus: 'pending' }
            : e,
        ),
      );
      this.notify.error('Nem sikerült végrehajtani a parancs-listát.');
    }
  }

  /** A batch-kártya elutasítása — tételenként a MEGLÉVŐ /tool-calls/reject végponton át (nincs
   * külön batch-reject végpont, mert minden tétel önmagában is érvényes egyetlen token). */
  async rejectToolCallBatch(proposalTokens: string[], reason?: string): Promise<void> {
    if (!findPendingBatchEntry(this.history(), proposalTokens)) return;

    this.history.update(h =>
      h.map(e =>
        e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') === proposalTokens.join(',')
          ? { ...e, toolCallBatchStatus: 'executing' }
          : e,
      ),
    );

    try {
      await Promise.all(proposalTokens.map(token => firstValueFrom(this.api.rejectToolCall(token, reason))));
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') === proposalTokens.join(',')
            ? { ...e, toolCallBatchStatus: 'rejected' }
            : e,
        ),
      );
    } catch {
      this.history.update(h =>
        h.map(e =>
          e.response.toolCallProposalBatch?.items.map(i => i.proposalToken).join(',') === proposalTokens.join(',')
            ? { ...e, toolCallBatchStatus: 'pending' }
            : e,
        ),
      );
      this.notify.error('Nem sikerült elutasítani a parancs-listát.');
    }
  }

  loadSaved(): void {
    this.api.getSaved().subscribe({
      next: saved => this.savedSearches.set(saved),
      error: () => this.notify.error('Nem sikerült betölteni a mentett kereséseket.'),
    });
  }

  async saveCurrentSearch(name: string, query: SearchRequest): Promise<void> {
    try {
      const saved = await firstValueFrom(this.api.saveSearch(name, query));
      this.savedSearches.update(s => [...s, saved]);
      this.notify.success('Keresés elmentve.');
    } catch {
      this.notify.error('Nem sikerült menteni a keresést.');
    }
  }

  async deleteSaved(id: string): Promise<void> {
    try {
      await firstValueFrom(this.api.deleteSaved(id));
      this.savedSearches.update(s => s.filter(x => x.id !== id));
      this.notify.success('Mentett keresés törölve.');
    } catch {
      this.notify.error('Nem sikerült törölni a mentett keresést.');
    }
  }
}
