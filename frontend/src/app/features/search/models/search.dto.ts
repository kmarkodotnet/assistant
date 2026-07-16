export type SearchMode = 'Auto' | 'Filter' | 'Text' | 'Semantic' | 'Qa' | 'Command' | 'Agent';

/** Egy korábbi beszélgetés-fordulat (07-llm-melyebb-integracio A1) — a kontextus a
 * kérésben utazik, nincs szerveroldali beszélgetés-perzisztencia. */
export interface ConversationTurn {
  question: string;
  answerSummary: string;
  referencedIds: string[];
}

export interface SearchRequest {
  query: string;
  mode: SearchMode;
  entityTypes?: string[];
  topicSlugs?: string[];
  tagNames?: string[];
  from?: string;
  to?: string;
  relatedFamilyMemberId?: string;
  page?: number;
  pageSize?: number;
  /** Az utolsó néhány fordulat, régiről újra — csak Qa módban vesszük figyelembe. */
  conversation?: ConversationTurn[];
  /** Streamelt válasz kérése (07-llm-melyebb-integracio A2) — csak akkor van hatása, ha a
   * feloldott mód Qa; más módoknál a backend egyszerűen figyelmen kívül hagyja. */
  stream?: boolean;
  /** A hívó SignalR connectionId-je a qa-stream hubhoz — kötelező, ha stream=true. */
  connectionId?: string;
  /** Kliens-generált korrelációs azonosító, minden streamelt eseményben visszakapva. */
  requestId?: string;
}

export interface SearchHit {
  entityType: string;
  entityId: string;
  title: string;
  snippet?: string;
  score: number;
  metadata?: Record<string, unknown>;
}

export interface SearchResponse {
  hits: SearchHit[];
  totalCount: number;
  modeUsed: SearchMode;
  answer?: string;
  answerSources?: string[];
  confidence?: number;
  toolCallProposal?: ToolCallProposal | null;
  /** Command-módú láncolt (2-3 tételes) javaslat egy kártyán, egy jóváhagyással
   * (07-llm-melyebb-integracio C2). Egyszerre csak ez VAGY a fenti toolCallProposal van jelen. */
  toolCallProposalBatch?: ToolCallBatchProposal | null;
  /** Command-módú tisztázó visszakérdezés (07-llm-melyebb-integracio B3) — akkor jelenik meg,
   * ha egy RefMatcher-feloldás több találatot adott. Nincs proposalToken/confirm-kapu ehhez. */
  clarifyQuestion?: string | null;
  clarifyOptions?: ClarifyOption[] | null;
}

/** Egy tisztázó visszakérdezés gombja (07-llm-melyebb-integracio B3). `ref` a második kör
 * bemenete lesz — sima szöveg, nem végrehajtható hivatkozás. */
export interface ClarifyOption {
  label: string;
  ref: string;
}

/** Egy whitelistelt tool-hívási javaslat megjelenítéshez (api-design.md §16.1). */
export interface ToolCallProposal {
  proposalToken: string;
  toolName: string;
  summary: string;
  parameters: ToolParamDisplay[];
  warnings: string[];
  expiresUtc: string;
}

export interface ToolParamDisplay {
  label: string;
  value: string;
}

/** A `/tool-calls/confirm` sikeres válasza (api-design.md §16.3.1). */
export interface ToolCallResult {
  executed: boolean;
  resultType: string;
  resultId: string;
  summary: string;
}

/** 2-3 összefüggő, EGY kártyán jóváhagyandó javaslat (api-design.md §16.3.3,
 * 07-llm-melyebb-integracio C2). Minden tétel a MEGLÉVŐ ToolCallProposal alakot használja —
 * saját proposalToken-nel, saját replay-guard-érvényességgel. Nincs batch-szintű token. */
export interface ToolCallBatchProposal {
  items: ToolCallProposal[];
}

/** A `/tool-calls/confirm-batch` egy tételének eredménye — siker/hiba tételenként, nem
 * batch-szinten (07-llm-melyebb-integracio C2, nincs tranzakciós összevonás). */
export interface ToolCallBatchItemResult {
  proposalToken: string;
  executed: boolean;
  resultType?: string;
  resultId?: string;
  summary?: string;
  error?: string;
}

/** A megerősítő kártya kliensoldali állapota — a §16.3 flow-t tükrözi. */
export type ToolCallStatus = 'pending' | 'executing' | 'executed' | 'rejected';

export interface SavedSearchDto {
  id: string;
  name: string;
  queryJson: string;
  createdUtc: string;
}

export interface SearchEntry {
  query: SearchRequest;
  response: SearchResponse;
  timestamp: Date;
  /** Csak akkor releváns, ha response.toolCallProposal jelen van. */
  toolCallStatus?: ToolCallStatus;
  toolCallResult?: ToolCallResult;
  /** Csak akkor releváns, ha response.toolCallProposalBatch jelen van
   * (07-llm-melyebb-integracio C2) — a KÁRTYA egy státusszal rendelkezik (a gombok ez alapján
   * váltanak), de az eredmény tételenkénti. */
  toolCallBatchStatus?: ToolCallStatus;
  toolCallBatchResults?: ToolCallBatchItemResult[];
  /** Igaz, amíg a válasz szövege a qa-stream hubon keresztül folyamatosan épül
   * (07-llm-melyebb-integracio A2) — a chat-buborék ez alapján mutat "gépel..." jelzést. */
  streaming?: boolean;
  /** A streameléshez használt korrelációs azonosító — csak akkor van, ha streaming valaha
   * igaz volt erre a bejegyzésre. */
  requestId?: string;
  /** Igaz, amint a felhasználó választott egy clarify-opciót erre a bejegyzésre
   * (07-llm-melyebb-integracio B3) — a gombok ezután elrejtve, kétszeri válasz ellen. */
  clarifyAnswered?: boolean;
}

/** A qa-stream hub záró eseménye (`qaStreamDone`). */
export interface QaStreamDoneEvent {
  requestId: string;
  answer: string;
  citedSourceIds: string[];
  confidence: number;
  /** Igaz, ha a HallucinationGuard elutasította a választ, vagy a záró JSON nem volt
   * feldolgozható — a kliensnek EL KELL DOBNIA a bufferelt szöveget, és ezt az answer
   * mezőt kell megjelenítenie helyette. */
  fallback: boolean;
}
