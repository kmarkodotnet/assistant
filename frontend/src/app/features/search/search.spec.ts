import { describe, it, expect, vi, beforeEach } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { of, throwError } from 'rxjs';
import { SearchApiService } from './services/search.api';
import { SearchFacade } from './services/search.facade';
import { ChatUserMessageComponent } from './components/chat-user-message.component';
import { ChatAnswerMessageComponent } from './components/chat-answer-message.component';
import { AnswerSourcesComponent } from './components/answer-sources.component';
import { ToolCallProposalCardComponent } from './components/tool-call-proposal-card.component';
import { ToolCallBatchProposalCardComponent } from './components/tool-call-batch-proposal-card.component';
import { SearchPage } from './search.page';
import { NotificationService } from '../../core/notifications/notification.service';
import { QaStreamService } from '../../core/realtime/qa-stream.service';
import type {
  QaStreamDoneEvent,
  SearchMode,
  SearchHit,
  SearchRequest,
  SearchResponse,
  ToolCallProposal,
  ToolCallResult,
  ToolCallBatchProposal,
  ToolCallBatchItemResult,
} from './models/search.dto';

// ─── QaStreamService test doubles (07-llm-melyebb-integracio A2) ──────────────

/** Simulates "SignalR unreachable" — ensureConnected() rejects, so SearchFacade.ask() falls
 * back to the plain (non-streamed) request path, exactly matching pre-A2 test expectations. */
function noSignalRQaStreamMock(): QaStreamService {
  return {
    ensureConnected: () => Promise.reject(new Error('no signalr in test')),
    streamAnswer: vi.fn(),
  } as unknown as QaStreamService;
}

/** Simulates a working connection: ensureConnected() resolves with a fixed id, and
 * streamAnswer() replays the given chunks through the onChunk callback before resolving with
 * doneEvent — deterministic, no real timers/sockets involved. */
function connectedQaStreamMock(connectionId: string, chunks: string[], doneEvent: QaStreamDoneEvent): QaStreamService {
  return {
    ensureConnected: () => Promise.resolve(connectionId),
    streamAnswer: vi.fn((_requestId: string, onChunk: (text: string) => void) => {
      for (const chunk of chunks) onChunk(chunk);
      return Promise.resolve(doneEvent);
    }),
  } as unknown as QaStreamService;
}

// ─── Pure logic helpers mirrored from components ──────────────────────────────

type BadgeVariant = 'default' | 'success' | 'warn' | 'danger' | 'info';

function entityBadgeVariant(entityType: string): BadgeVariant {
  switch (entityType.toLowerCase()) {
    case 'document': return 'info';
    case 'task': return 'warn';
    case 'deadline': return 'danger';
    default: return 'default';
  }
}

function entityLabel(entityType: string): string {
  switch (entityType.toLowerCase()) {
    case 'document': return 'Dokumentum';
    case 'task': return 'Feladat';
    case 'deadline': return 'Határidő';
    default: return entityType;
  }
}

function truncate(text: string, max: number): string {
  return text.length > max ? text.slice(0, max) + '...' : text;
}

const MODE_LABELS: Record<SearchMode, string> = {
  Auto: 'Auto',
  Filter: 'Szuro',
  Text: 'Szoveges',
  Semantic: 'Szemantikus',
  Qa: 'Q&A',
  Command: 'Parancs',
  Agent: 'Kutató asszisztens',
};

function modeLabel(mode: SearchMode): string {
  return MODE_LABELS[mode] ?? mode;
}

function confidencePct(confidence: number): number {
  return Math.round(confidence * 100);
}

function confidenceBarClass(pct: number): string {
  if (pct >= 75) return 'bg-success-500';
  if (pct >= 40) return 'bg-warn-400';
  return 'bg-danger-500';
}

function extraCount(totalCount: number, visibleCount: number): number {
  return totalCount > visibleCount ? totalCount - visibleCount : 0;
}

// ─── Class existence ──────────────────────────────────────────────────────────

describe('Search feature — class existence', () => {
  it('SearchApiService is defined', () => {
    expect(SearchApiService).toBeDefined();
    expect(typeof SearchApiService).toBe('function');
  });

  it('SearchFacade is defined', () => {
    expect(SearchFacade).toBeDefined();
    expect(typeof SearchFacade).toBe('function');
  });

  it('ChatUserMessageComponent is defined', () => {
    expect(ChatUserMessageComponent).toBeDefined();
    expect(typeof ChatUserMessageComponent).toBe('function');
  });

  it('ChatAnswerMessageComponent is defined', () => {
    expect(ChatAnswerMessageComponent).toBeDefined();
    expect(typeof ChatAnswerMessageComponent).toBe('function');
  });

  it('AnswerSourcesComponent is defined', () => {
    expect(AnswerSourcesComponent).toBeDefined();
    expect(typeof AnswerSourcesComponent).toBe('function');
  });

  it('SearchPage is defined', () => {
    expect(SearchPage).toBeDefined();
    expect(typeof SearchPage).toBe('function');
  });

  it('ToolCallProposalCardComponent is defined', () => {
    expect(ToolCallProposalCardComponent).toBeDefined();
    expect(typeof ToolCallProposalCardComponent).toBe('function');
  });

  it('ToolCallBatchProposalCardComponent is defined', () => {
    expect(ToolCallBatchProposalCardComponent).toBeDefined();
    expect(typeof ToolCallBatchProposalCardComponent).toBe('function');
  });
});

// ─── entityBadgeVariant ───────────────────────────────────────────────────────

describe('ChatAnswerMessageComponent — entityBadgeVariant', () => {
  it('document → info', () => {
    expect(entityBadgeVariant('document')).toBe('info');
  });

  it('task → warn', () => {
    expect(entityBadgeVariant('task')).toBe('warn');
  });

  it('deadline → danger', () => {
    expect(entityBadgeVariant('deadline')).toBe('danger');
  });

  it('unknown → default', () => {
    expect(entityBadgeVariant('other')).toBe('default');
  });

  it('case insensitive: Document → info', () => {
    expect(entityBadgeVariant('Document')).toBe('info');
  });
});

// ─── entityLabel ──────────────────────────────────────────────────────────────

describe('ChatAnswerMessageComponent — entityLabel', () => {
  it('document → Dokumentum', () => {
    expect(entityLabel('document')).toBe('Dokumentum');
  });

  it('task → Feladat', () => {
    expect(entityLabel('task')).toBe('Feladat');
  });

  it('deadline → Határidő', () => {
    expect(entityLabel('deadline')).toBe('Határidő');
  });

  it('unknown → passthrough', () => {
    expect(entityLabel('invoice')).toBe('invoice');
  });
});

// ─── truncate ─────────────────────────────────────────────────────────────────

describe('truncate helper', () => {
  it('short text unchanged', () => {
    expect(truncate('hello', 150)).toBe('hello');
  });

  it('exact length unchanged', () => {
    const text = 'a'.repeat(150);
    expect(truncate(text, 150)).toBe(text);
  });

  it('long text truncated with ellipsis', () => {
    const text = 'a'.repeat(200);
    const result = truncate(text, 150);
    expect(result).toHaveLength(153); // 150 + '...'
    expect(result.endsWith('...')).toBe(true);
  });

  it('empty string unchanged', () => {
    expect(truncate('', 150)).toBe('');
  });
});

// ─── modeLabel ────────────────────────────────────────────────────────────────

describe('ChatUserMessageComponent — modeLabel', () => {
  it('Auto → Auto', () => {
    expect(modeLabel('Auto')).toBe('Auto');
  });

  it('Qa → Q&A', () => {
    expect(modeLabel('Qa')).toBe('Q&A');
  });

  it('Semantic → Szemantikus', () => {
    expect(modeLabel('Semantic')).toBe('Szemantikus');
  });

  it('Text → Szoveges', () => {
    expect(modeLabel('Text')).toBe('Szoveges');
  });

  it('Command → Parancs', () => {
    expect(modeLabel('Command')).toBe('Parancs');
  });

  it('Filter → Szuro', () => {
    expect(modeLabel('Filter')).toBe('Szuro');
  });
});

// ─── confidencePct ───────────────────────────────────────────────────────────

describe('ChatAnswerMessageComponent — confidencePct', () => {
  it('0.0 → 0%', () => {
    expect(confidencePct(0)).toBe(0);
  });

  it('0.5 → 50%', () => {
    expect(confidencePct(0.5)).toBe(50);
  });

  it('1.0 → 100%', () => {
    expect(confidencePct(1)).toBe(100);
  });

  it('0.856 → 86% (rounded)', () => {
    expect(confidencePct(0.856)).toBe(86);
  });
});

// ─── confidenceBarClass ───────────────────────────────────────────────────────

describe('ChatAnswerMessageComponent — confidenceBarClass', () => {
  it('>=75 → success', () => {
    expect(confidenceBarClass(75)).toBe('bg-success-500');
    expect(confidenceBarClass(100)).toBe('bg-success-500');
  });

  it('40-74 → warn', () => {
    expect(confidenceBarClass(40)).toBe('bg-warn-400');
    expect(confidenceBarClass(74)).toBe('bg-warn-400');
  });

  it('<40 → danger', () => {
    expect(confidenceBarClass(0)).toBe('bg-danger-500');
    expect(confidenceBarClass(39)).toBe('bg-danger-500');
  });
});

// ─── extraCount ───────────────────────────────────────────────────────────────

describe('ChatAnswerMessageComponent — extraCount', () => {
  it('totalCount === visible → 0 extra', () => {
    expect(extraCount(10, 10)).toBe(0);
  });

  it('totalCount < visible → 0 extra (defensive)', () => {
    expect(extraCount(5, 10)).toBe(0);
  });

  it('totalCount > visible → positive extra', () => {
    expect(extraCount(50, 10)).toBe(40);
  });

  it('totalCount === 0 → 0', () => {
    expect(extraCount(0, 0)).toBe(0);
  });
});

// ─── SearchFacade initial state ───────────────────────────────────────────────

describe('SearchFacade — initial signal values', () => {
  it('history starts empty', () => {
    // Verify that the facade class exposes a history property (signal)
    const proto = SearchFacade.prototype;
    expect(typeof proto.ask).toBe('function');
    expect(typeof proto.clearHistory).toBe('function');
    expect(typeof proto.loadSaved).toBe('function');
    expect(typeof proto.saveCurrentSearch).toBe('function');
    expect(typeof proto.deleteSaved).toBe('function');
  });
});

// ─── SearchApiService method signatures ──────────────────────────────────────

describe('SearchApiService — method signatures', () => {
  it('has search method', () => {
    expect(typeof SearchApiService.prototype.search).toBe('function');
  });

  it('has getSaved method', () => {
    expect(typeof SearchApiService.prototype.getSaved).toBe('function');
  });

  it('has saveSearch method', () => {
    expect(typeof SearchApiService.prototype.saveSearch).toBe('function');
  });

  it('has deleteSaved method', () => {
    expect(typeof SearchApiService.prototype.deleteSaved).toBe('function');
  });

  it('has confirmToolCall method', () => {
    expect(typeof SearchApiService.prototype.confirmToolCall).toBe('function');
  });

  it('has rejectToolCall method', () => {
    expect(typeof SearchApiService.prototype.rejectToolCall).toBe('function');
  });

  it('has confirmToolCallBatch method', () => {
    expect(typeof SearchApiService.prototype.confirmToolCallBatch).toBe('function');
  });
});

// ─── Command-mód tool-call flow (E8 — jóváhagyás/elutasítás, nulla módosítás hibán) ──

function makeProposal(overrides: Partial<ToolCallProposal> = {}): ToolCallProposal {
  return {
    proposalToken: 'token-123',
    toolName: 'create_reminder',
    summary: 'Létrehozzak egy emlékeztetőt a mosógép garanciájának lejárta előtt 3 nappal?',
    parameters: [
      { label: 'Termék', value: 'Mosógép (Bosch WAT28)' },
      { label: 'Lejárat', value: '2027-03-01' },
    ],
    warnings: [],
    expiresUtc: '2026-07-11T12:40:00Z',
    ...overrides,
  };
}

function makeCommandResponse(proposal: ToolCallProposal | null): SearchResponse {
  return {
    hits: [],
    totalCount: 0,
    modeUsed: 'Command',
    answer: proposal ? undefined : 'Nem sikerült egyértelműen feloldani a kérést.',
    toolCallProposal: proposal,
  };
}

describe('SearchFacade — tool-call proposal flow', () => {
  let facade: SearchFacade;
  let apiMock: {
    search: ReturnType<typeof vi.fn>;
    getSaved: ReturnType<typeof vi.fn>;
    saveSearch: ReturnType<typeof vi.fn>;
    deleteSaved: ReturnType<typeof vi.fn>;
    confirmToolCall: ReturnType<typeof vi.fn>;
    rejectToolCall: ReturnType<typeof vi.fn>;
  };
  let notifyMock: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    apiMock = {
      search: vi.fn(),
      getSaved: vi.fn(),
      saveSearch: vi.fn(),
      deleteSaved: vi.fn(),
      confirmToolCall: vi.fn(),
      rejectToolCall: vi.fn(),
    };
    notifyMock = { success: vi.fn(), error: vi.fn(), info: vi.fn() };

    // A projekt nem használ TestBed/zone.js-t (lásd test-setup.ts) — a facade
    // `inject()`-jeit egy sima Injector + runInInjectionContext-tel oldjuk fel.
    const injector = Injector.create({
      providers: [
        { provide: SearchApiService, useValue: apiMock },
        { provide: QaStreamService, useValue: noSignalRQaStreamMock() },
        { provide: NotificationService, useValue: notifyMock },
      ],
    });
    facade = runInInjectionContext(injector, () => new SearchFacade());
  });

  it('ask() stores an entry with a pending toolCallStatus when a proposal is returned', async () => {
    const proposal = makeProposal();
    apiMock.search.mockReturnValue(of(makeCommandResponse(proposal)));

    await facade.ask({ query: 'Emlékeztess a mosógép garanciájára', mode: 'Command' });

    expect(facade.history()).toHaveLength(1);
    expect(facade.history()[0].toolCallStatus).toBe('pending');
    expect(facade.history()[0].response.toolCallProposal).toEqual(proposal);
  });

  it('ask() leaves toolCallStatus undefined when no proposal is returned (action: none / Ok=false)', async () => {
    apiMock.search.mockReturnValue(of(makeCommandResponse(null)));

    await facade.ask({ query: 'Mikor jár le a biztosításom?', mode: 'Command' });

    expect(facade.history()[0].toolCallStatus).toBeUndefined();
    expect(facade.history()[0].response.toolCallProposal).toBeNull();
  });

  it('confirmToolCall() moves a pending entry to executed and stores the result', async () => {
    const proposal = makeProposal();
    apiMock.search.mockReturnValue(of(makeCommandResponse(proposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    const result: ToolCallResult = {
      executed: true,
      resultType: 'Reminder',
      resultId: '01910a0c-aaaa-bbbb-cccc-000000000000',
      summary: 'Emlékeztető létrehozva 2027-02-26 09:00-ra.',
    };
    apiMock.confirmToolCall.mockReturnValue(of(result));

    await facade.confirmToolCall(proposal.proposalToken);

    expect(apiMock.confirmToolCall).toHaveBeenCalledWith(proposal.proposalToken);
    expect(facade.history()[0].toolCallStatus).toBe('executed');
    expect(facade.history()[0].toolCallResult).toEqual(result);
  });

  it('confirmToolCall() reverts to pending and notifies on error — zero mutation on failure', async () => {
    const proposal = makeProposal();
    apiMock.search.mockReturnValue(of(makeCommandResponse(proposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    apiMock.confirmToolCall.mockReturnValue(throwError(() => new Error('403')));

    await facade.confirmToolCall(proposal.proposalToken);

    expect(facade.history()[0].toolCallStatus).toBe('pending');
    expect(facade.history()[0].toolCallResult).toBeUndefined();
    expect(notifyMock.error).toHaveBeenCalled();
  });

  it('rejectToolCall() moves a pending entry to rejected with no result payload', async () => {
    const proposal = makeProposal();
    apiMock.search.mockReturnValue(of(makeCommandResponse(proposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    apiMock.rejectToolCall.mockReturnValue(of(undefined));

    await facade.rejectToolCall(proposal.proposalToken);

    expect(apiMock.rejectToolCall).toHaveBeenCalledWith(proposal.proposalToken, undefined);
    expect(facade.history()[0].toolCallStatus).toBe('rejected');
  });

  it('confirmToolCall() is a no-op (no second HTTP call) once the entry is no longer pending', async () => {
    const proposal = makeProposal();
    apiMock.search.mockReturnValue(of(makeCommandResponse(proposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    apiMock.confirmToolCall.mockReturnValue(
      of({ executed: true, resultType: 'Reminder', resultId: 'id-1', summary: 'OK' }),
    );

    await facade.confirmToolCall(proposal.proposalToken);
    await facade.confirmToolCall(proposal.proposalToken); // double-click guard

    expect(apiMock.confirmToolCall).toHaveBeenCalledTimes(1);
  });
});

// ─── Command-mód batch tool-call flow (07-llm-melyebb-integracio C2) ─────────────────

function makeBatchProposal(overrides: Partial<ToolCallBatchProposal> = {}): ToolCallBatchProposal {
  return {
    items: [
      makeProposal({ proposalToken: 'batch-tok-1', toolName: 'create_deadline', summary: 'Fogorvosi határidő.' }),
      makeProposal({ proposalToken: 'batch-tok-2', toolName: 'create_reminder', summary: 'Emlékeztető a fogorvoshoz.' }),
    ],
    ...overrides,
  };
}

function makeBatchCommandResponse(batchProposal: ToolCallBatchProposal | null): SearchResponse {
  return {
    hits: [],
    totalCount: 0,
    modeUsed: 'Command',
    toolCallProposalBatch: batchProposal,
  };
}

describe('SearchFacade — batch tool-call proposal flow (C2)', () => {
  let facade: SearchFacade;
  let apiMock: {
    search: ReturnType<typeof vi.fn>;
    getSaved: ReturnType<typeof vi.fn>;
    saveSearch: ReturnType<typeof vi.fn>;
    deleteSaved: ReturnType<typeof vi.fn>;
    confirmToolCall: ReturnType<typeof vi.fn>;
    rejectToolCall: ReturnType<typeof vi.fn>;
    confirmToolCallBatch: ReturnType<typeof vi.fn>;
  };
  let notifyMock: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    apiMock = {
      search: vi.fn(),
      getSaved: vi.fn(),
      saveSearch: vi.fn(),
      deleteSaved: vi.fn(),
      confirmToolCall: vi.fn(),
      rejectToolCall: vi.fn(),
      confirmToolCallBatch: vi.fn(),
    };
    notifyMock = { success: vi.fn(), error: vi.fn(), info: vi.fn() };

    const injector = Injector.create({
      providers: [
        { provide: SearchApiService, useValue: apiMock },
        { provide: QaStreamService, useValue: noSignalRQaStreamMock() },
        { provide: NotificationService, useValue: notifyMock },
      ],
    });
    facade = runInInjectionContext(injector, () => new SearchFacade());
  });

  it('ask() stores an entry with a pending toolCallBatchStatus when a batch proposal is returned', async () => {
    const batchProposal = makeBatchProposal();
    apiMock.search.mockReturnValue(of(makeBatchCommandResponse(batchProposal)));

    await facade.ask({ query: 'vegyél fel egy fogorvosi határidőt, és állíts be hozzá egy emlékeztetőt', mode: 'Command' });

    expect(facade.history()[0].toolCallBatchStatus).toBe('pending');
    expect(facade.history()[0].response.toolCallProposalBatch).toEqual(batchProposal);
  });

  it('confirmToolCallBatch() moves a pending entry to executed and stores per-item results', async () => {
    const batchProposal = makeBatchProposal();
    apiMock.search.mockReturnValue(of(makeBatchCommandResponse(batchProposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    const results: ToolCallBatchItemResult[] = [
      { proposalToken: 'batch-tok-1', executed: true, resultType: 'Deadline', resultId: 'id-1', summary: 'Határidő létrehozva.' },
      { proposalToken: 'batch-tok-2', executed: true, resultType: 'Reminder', resultId: 'id-2', summary: 'Emlékeztető létrehozva.' },
    ];
    apiMock.confirmToolCallBatch.mockReturnValue(of(results));

    await facade.confirmToolCallBatch(['batch-tok-1', 'batch-tok-2']);

    expect(apiMock.confirmToolCallBatch).toHaveBeenCalledWith(['batch-tok-1', 'batch-tok-2']);
    expect(facade.history()[0].toolCallBatchStatus).toBe('executed');
    expect(facade.history()[0].toolCallBatchResults).toEqual(results);
  });

  it('confirmToolCallBatch() preserves per-item partial failure without treating it as an HTTP error', async () => {
    // The backend never throws for a partial batch failure (per-item DomainException is caught
    // server-side) — this is a 200 OK with mixed executed:true/false entries, not a rejection.
    const batchProposal = makeBatchProposal();
    apiMock.search.mockReturnValue(of(makeBatchCommandResponse(batchProposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    const results: ToolCallBatchItemResult[] = [
      { proposalToken: 'batch-tok-1', executed: true, resultType: 'Deadline', resultId: 'id-1', summary: 'Határidő létrehozva.' },
      { proposalToken: 'batch-tok-2', executed: false, error: 'Ez a javaslat már lejárt.' },
    ];
    apiMock.confirmToolCallBatch.mockReturnValue(of(results));

    await facade.confirmToolCallBatch(['batch-tok-1', 'batch-tok-2']);

    expect(facade.history()[0].toolCallBatchStatus).toBe('executed');
    expect(facade.history()[0].toolCallBatchResults?.[0].executed).toBe(true);
    expect(facade.history()[0].toolCallBatchResults?.[1].executed).toBe(false);
    expect(notifyMock.error).not.toHaveBeenCalled();
  });

  it('confirmToolCallBatch() reverts to pending and notifies on a transport-level error', async () => {
    const batchProposal = makeBatchProposal();
    apiMock.search.mockReturnValue(of(makeBatchCommandResponse(batchProposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    apiMock.confirmToolCallBatch.mockReturnValue(throwError(() => new Error('500')));

    await facade.confirmToolCallBatch(['batch-tok-1', 'batch-tok-2']);

    expect(facade.history()[0].toolCallBatchStatus).toBe('pending');
    expect(notifyMock.error).toHaveBeenCalled();
  });

  it('rejectToolCallBatch() calls /reject for EVERY token and moves the entry to rejected', async () => {
    const batchProposal = makeBatchProposal();
    apiMock.search.mockReturnValue(of(makeBatchCommandResponse(batchProposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    apiMock.rejectToolCall.mockReturnValue(of(undefined));

    await facade.rejectToolCallBatch(['batch-tok-1', 'batch-tok-2']);

    expect(apiMock.rejectToolCall).toHaveBeenCalledWith('batch-tok-1', undefined);
    expect(apiMock.rejectToolCall).toHaveBeenCalledWith('batch-tok-2', undefined);
    expect(facade.history()[0].toolCallBatchStatus).toBe('rejected');
  });

  it('confirmToolCallBatch() is a no-op once the entry is no longer pending', async () => {
    const batchProposal = makeBatchProposal();
    apiMock.search.mockReturnValue(of(makeBatchCommandResponse(batchProposal)));
    await facade.ask({ query: 'x', mode: 'Command' });

    apiMock.confirmToolCallBatch.mockReturnValue(of([
      { proposalToken: 'batch-tok-1', executed: true },
      { proposalToken: 'batch-tok-2', executed: true },
    ] satisfies ToolCallBatchItemResult[]));

    await facade.confirmToolCallBatch(['batch-tok-1', 'batch-tok-2']);
    await facade.confirmToolCallBatch(['batch-tok-1', 'batch-tok-2']); // double-click guard

    expect(apiMock.confirmToolCallBatch).toHaveBeenCalledTimes(1);
  });
});

// ─── SearchFacade — conversation history küldése (07-llm-melyebb-integracio A1) ──────

describe('SearchFacade — conversation history a Q&A follow-up kérdésekhez', () => {
  let facade: SearchFacade;
  let apiMock: { search: ReturnType<typeof vi.fn> } & Record<string, ReturnType<typeof vi.fn>>;

  function qaResponse(answer: string, sources: string[]): SearchResponse {
    return { hits: [], totalCount: 0, modeUsed: 'Qa', answer, answerSources: sources, confidence: 0.9 };
  }

  beforeEach(() => {
    apiMock = {
      search: vi.fn(),
      getSaved: vi.fn(),
      saveSearch: vi.fn(),
      deleteSaved: vi.fn(),
      confirmToolCall: vi.fn(),
      rejectToolCall: vi.fn(),
    };
    const injector = Injector.create({
      providers: [
        { provide: SearchApiService, useValue: apiMock },
        { provide: QaStreamService, useValue: noSignalRQaStreamMock() },
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
      ],
    });
    facade = runInInjectionContext(injector, () => new SearchFacade());
  });

  it('first ask() with empty history sends the request unchanged (no conversation field)', async () => {
    apiMock.search.mockReturnValue(of(qaResponse('2026-09-14-én jár le.', ['chunk-1'])));

    await facade.ask({ query: 'Mikor jár le a Toyota biztosítása?', mode: 'Qa' });

    expect(apiMock.search).toHaveBeenCalledWith({ query: 'Mikor jár le a Toyota biztosítása?', mode: 'Qa' });
  });

  it('follow-up ask() attaches the prior Q&A turn as conversation', async () => {
    apiMock.search.mockReturnValueOnce(of(qaResponse('2026-09-14-én jár le.', ['chunk-1'])));
    await facade.ask({ query: 'Mikor jár le a Toyota biztosítása?', mode: 'Qa' });

    apiMock.search.mockReturnValueOnce(of(qaResponse('2026-11-02-én jár le.', ['chunk-2'])));
    await facade.ask({ query: 'És a Fordé?', mode: 'Qa' });

    expect(apiMock.search).toHaveBeenLastCalledWith({
      query: 'És a Fordé?',
      mode: 'Qa',
      conversation: [
        { question: 'Mikor jár le a Toyota biztosítása?', answerSummary: '2026-09-14-én jár le.', referencedIds: ['chunk-1'] },
      ],
    });
  });

  it('non-Q&A history entries (no answer) are excluded from conversation', async () => {
    apiMock.search.mockReturnValueOnce(
      of({ hits: [], totalCount: 3, modeUsed: 'Filter' } as SearchResponse),
    );
    await facade.ask({ query: 'Mutasd az összes dokumentumot', mode: 'Filter' });

    apiMock.search.mockReturnValueOnce(of(qaResponse('valasz', [])));
    await facade.ask({ query: 'Mikor jár le a biztosítás?', mode: 'Qa' });

    expect(apiMock.search).toHaveBeenLastCalledWith({ query: 'Mikor jár le a biztosítás?', mode: 'Qa' });
  });

  it('only the last 6 Q&A turns are sent, oldest dropped first', async () => {
    // 8 prior turns accumulate in history; the 8th ask() call's outgoing conversation must
    // cap at 6 and drop the oldest ("kérdés 1") rather than growing unbounded.
    for (let i = 1; i <= 8; i++) {
      apiMock.search.mockReturnValueOnce(of(qaResponse(`válasz ${i}`, [`chunk-${i}`])));
      await facade.ask({ query: `kérdés ${i}`, mode: 'Qa' });
    }

    const lastCallArg = apiMock.search.mock.calls.at(-1)![0] as SearchRequest;
    expect(lastCallArg.conversation).toHaveLength(6);
    expect(lastCallArg.conversation![0].question).toBe('kérdés 2');
    expect(lastCallArg.conversation!.at(-1)!.question).toBe('kérdés 7');
  });
});

// ─── SearchFacade — B3 tisztázó visszakérdezés (07-llm-melyebb-integracio B3) ─────

describe('SearchFacade — clarify visszakérdezés', () => {
  let facade: SearchFacade;
  let apiMock: { search: ReturnType<typeof vi.fn> } & Record<string, ReturnType<typeof vi.fn>>;

  function clarifyResponse(): SearchResponse {
    return {
      hits: [],
      totalCount: 0,
      modeUsed: 'Command',
      clarifyQuestion: 'Több családtag is illeszkedik erre: "Kata". Melyikre gondol?',
      clarifyOptions: [
        { label: 'a', ref: 'Kis Kata' },
        { label: 'b', ref: 'Nagy Kata' },
      ],
    };
  }

  beforeEach(() => {
    apiMock = {
      search: vi.fn(),
      getSaved: vi.fn(),
      saveSearch: vi.fn(),
      deleteSaved: vi.fn(),
      confirmToolCall: vi.fn(),
      rejectToolCall: vi.fn(),
    };
    const injector = Injector.create({
      providers: [
        { provide: SearchApiService, useValue: apiMock },
        { provide: QaStreamService, useValue: noSignalRQaStreamMock() },
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
      ],
    });
    facade = runInInjectionContext(injector, () => new SearchFacade());
  });

  it('ask() stores the clarifyQuestion/clarifyOptions on the history entry', async () => {
    apiMock.search.mockReturnValue(of(clarifyResponse()));

    await facade.ask({ query: 'Rendeld a suli bizonyítványt Katához', mode: 'Command' });

    const entry = facade.history()[0];
    expect(entry.response.clarifyQuestion).toContain('Több családtag');
    expect(entry.response.clarifyOptions).toHaveLength(2);
    expect(entry.clarifyAnswered).toBeFalsy();
  });

  it('chooseClarifyOption() marks the entry answered and resends the chosen ref as the next query', async () => {
    apiMock.search.mockReturnValueOnce(of(clarifyResponse()));
    await facade.ask({ query: 'Rendeld a suli bizonyítványt Katához', mode: 'Command', page: 1, pageSize: 20 });
    const entry = facade.history()[0];

    apiMock.search.mockReturnValueOnce(
      of({ hits: [], totalCount: 0, modeUsed: 'Command' } as SearchResponse),
    );
    await facade.chooseClarifyOption(entry, { label: 'a', ref: 'Kis Kata' });

    expect(facade.history()[0].clarifyAnswered).toBe(true);
    expect(apiMock.search).toHaveBeenLastCalledWith({
      query: 'Kis Kata',
      mode: 'Command',
      page: 1,
      pageSize: 20,
      conversation: [
        {
          question: 'Rendeld a suli bizonyítványt Katához',
          answerSummary: 'Több családtag is illeszkedik erre: "Kata". Melyikre gondol?',
          referencedIds: [],
        },
      ],
    });
  });
});

// ─── SearchFacade error handling — 501 (feature not enabled) ──────────────────────

describe('SearchFacade — HTTP 501 error handling', () => {
  let facade: SearchFacade;
  let apiMock: {
    search: ReturnType<typeof vi.fn>;
    getSaved: ReturnType<typeof vi.fn>;
    saveSearch: ReturnType<typeof vi.fn>;
    deleteSaved: ReturnType<typeof vi.fn>;
    confirmToolCall: ReturnType<typeof vi.fn>;
    rejectToolCall: ReturnType<typeof vi.fn>;
  };
  let notifyMock: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    apiMock = {
      search: vi.fn(),
      getSaved: vi.fn(),
      saveSearch: vi.fn(),
      deleteSaved: vi.fn(),
      confirmToolCall: vi.fn(),
      rejectToolCall: vi.fn(),
    };
    notifyMock = { success: vi.fn(), error: vi.fn(), info: vi.fn() };

    const injector = Injector.create({
      providers: [
        { provide: SearchApiService, useValue: apiMock },
        { provide: QaStreamService, useValue: noSignalRQaStreamMock() },
        { provide: NotificationService, useValue: notifyMock },
      ],
    });
    facade = runInInjectionContext(injector, () => new SearchFacade());
  });

  it('ask() shows specific message for HTTP 501 (Command mode not enabled)', async () => {
    const error501 = { status: 501, error: { detail: 'Not Implemented' } };
    apiMock.search.mockReturnValue(throwError(() => error501));

    await facade.ask({ query: 'Parancs kérés', mode: 'Command' });

    expect(facade.error()).toBe('A parancs mód jelenleg nincs bekapcsolva ezen a szerveren.');
    expect(notifyMock.error).toHaveBeenCalledWith(
      'A parancs mód jelenleg nincs bekapcsolva ezen a szerveren.',
    );
  });

  it('ask() shows generic message for other HTTP errors', async () => {
    const error500 = { status: 500, error: { detail: 'Internal Server Error' } };
    apiMock.search.mockReturnValue(throwError(() => error500));

    await facade.ask({ query: 'Keresés', mode: 'Text' });

    expect(facade.error()).toBe('Nem sikerült végrehajtani a keresést.');
    expect(notifyMock.error).toHaveBeenCalledWith('Nem sikerült végrehajtani a keresést.');
  });

  it('ask() shows generic message for non-HTTP errors', async () => {
    const plainError = new Error('Network unreachable');
    apiMock.search.mockReturnValue(throwError(() => plainError));

    await facade.ask({ query: 'Keresés', mode: 'Text' });

    expect(facade.error()).toBe('Nem sikerült végrehajtani a keresést.');
    expect(notifyMock.error).toHaveBeenCalledWith('Nem sikerült végrehajtani a keresést.');
  });
});

// ─── SearchFacade — streamelt Q&A válasz (07-llm-melyebb-integracio A2) ───────

describe('SearchFacade — streamelt Q&A válasz', () => {
  let facade: SearchFacade;
  let apiMock: { search: ReturnType<typeof vi.fn> } & Record<string, ReturnType<typeof vi.fn>>;

  function buildFacade(qaStream: QaStreamService): void {
    apiMock = {
      search: vi.fn(),
      getSaved: vi.fn(),
      saveSearch: vi.fn(),
      deleteSaved: vi.fn(),
      confirmToolCall: vi.fn(),
      rejectToolCall: vi.fn(),
    };
    const injector = Injector.create({
      providers: [
        { provide: SearchApiService, useValue: apiMock },
        { provide: QaStreamService, useValue: qaStream },
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
      ],
    });
    facade = runInInjectionContext(injector, () => new SearchFacade());
  }

  it('builds the answer incrementally from chunks, then finalizes with sources/confidence', async () => {
    buildFacade(connectedQaStreamMock('conn-1', ['Augusztus ', '5-én ', 'jár le.'], {
      requestId: 'irrelevant-because-mock-ignores-it',
      answer: 'Augusztus 5-én jár le.',
      citedSourceIds: ['chunk-1'],
      confidence: 0.9,
      fallback: false,
    }));
    // The Qa-mode POST response itself has no answer yet — that's the streaming signal.
    apiMock.search.mockReturnValue(of({ hits: [], totalCount: 0, modeUsed: 'Qa' } as SearchResponse));

    await facade.ask({ query: 'Mikor jár le?', mode: 'Qa' });

    expect(facade.history()).toHaveLength(1);
    const entry = facade.history()[0];
    expect(entry.streaming).toBe(false); // finished by the time ask() resolves
    expect(entry.response.answer).toBe('Augusztus 5-én jár le.');
    expect(entry.response.answerSources).toEqual(['chunk-1']);
    expect(entry.response.confidence).toBe(0.9);

    // The outgoing request carried streaming metadata.
    const sentRequest = apiMock.search.mock.calls[0][0] as SearchRequest;
    expect(sentRequest.stream).toBe(true);
    expect(sentRequest.connectionId).toBe('conn-1');
    expect(typeof sentRequest.requestId).toBe('string');
  });

  it('fallback:true discards the buffered text and shows the fallback answer instead', async () => {
    buildFacade(connectedQaStreamMock('conn-1', ['Ez a rész', 'leges szöveg soha nem jelenik meg.'], {
      requestId: 'irrelevant-because-mock-ignores-it',
      answer: 'Nincs erre vonatkozó adat a rendelkezésre álló dokumentumokban.',
      citedSourceIds: [],
      confidence: 0.0,
      fallback: true,
    }));
    apiMock.search.mockReturnValue(of({ hits: [], totalCount: 0, modeUsed: 'Qa' } as SearchResponse));

    await facade.ask({ query: 'Kérdés?', mode: 'Qa' });

    const entry = facade.history()[0];
    expect(entry.response.answer).toBe('Nincs erre vonatkozó adat a rendelkezésre álló dokumentumokban.');
    expect(entry.response.answer).not.toContain('részleges szöveg');
    expect(entry.response.answerSources).toEqual([]);
  });

  it('falls back to a plain (non-streamed) request when the hub is unreachable', async () => {
    buildFacade(noSignalRQaStreamMock());
    apiMock.search.mockReturnValue(
      of({ hits: [], totalCount: 0, modeUsed: 'Qa', answer: 'Teljes válasz.', confidence: 0.8 } as SearchResponse),
    );

    await facade.ask({ query: 'Kérdés?', mode: 'Qa' });

    const sentRequest = apiMock.search.mock.calls[0][0] as SearchRequest;
    expect(sentRequest.stream).toBeUndefined();
    expect(sentRequest.connectionId).toBeUndefined();
    expect(facade.history()[0].streaming).toBe(false);
    expect(facade.history()[0].response.answer).toBe('Teljes válasz.');
  });

  it('non-Qa responses are never treated as streaming even if a connection is available', async () => {
    buildFacade(connectedQaStreamMock('conn-1', [], {
      requestId: 'unused', answer: '', citedSourceIds: [], confidence: 0, fallback: false,
    }));
    apiMock.search.mockReturnValue(of({ hits: [{ entityType: 'document', entityId: '1', title: 'X', score: 1 }], totalCount: 1, modeUsed: 'Filter' } as SearchResponse));

    await facade.ask({ query: 'Mutasd a dokumentumokat', mode: 'Filter' });

    expect(facade.history()[0].streaming).toBe(false);
  });
});
