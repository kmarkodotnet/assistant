import { describe, it, expect } from 'vitest';
import { DocumentDetailPage } from './document-detail.page';
import type { DocumentConversationTurn } from '../models/document.dto';

describe('DocumentDetailPage', () => {
  it('should be defined as a class', () => {
    expect(DocumentDetailPage).toBeDefined();
    expect(typeof DocumentDetailPage).toBe('function');
  });
});

// ─── Ask-panel conversation building (07-llm-melyebb-integracio A3) ───────────
// Mirrors DocumentDetailPage.sendAskQuestion's conversation-building logic — extracted here as a
// pure function so it's testable without instantiating the full page (DocumentsFacade,
// DocumentsApiService, TopicsService, NotificationService), matching this feature's existing
// lightweight test convention (documents-list.page.spec.ts).

interface AskTurn {
  question: string;
  answer: string;
  sources: string[];
  confidence: number;
}

const MAX_ASK_CONVERSATION_TURNS = 6;

function buildAskConversation(history: AskTurn[]): DocumentConversationTurn[] {
  return history
    .slice(-MAX_ASK_CONVERSATION_TURNS)
    .map(t => ({ question: t.question, answerSummary: t.answer, referencedIds: t.sources }));
}

describe('DocumentDetailPage — ask-panel conversation building', () => {
  it('empty history produces an empty conversation', () => {
    expect(buildAskConversation([])).toEqual([]);
  });

  it('maps question/answer/sources into a ConversationTurn', () => {
    const history: AskTurn[] = [{ question: 'Mennyi az önrész?', answer: '50000 forint.', sources: ['chunk-1'], confidence: 0.9 }];

    expect(buildAskConversation(history)).toEqual([
      { question: 'Mennyi az önrész?', answerSummary: '50000 forint.', referencedIds: ['chunk-1'] },
    ]);
  });

  it('only the last 6 turns are kept, oldest dropped first', () => {
    const history: AskTurn[] = Array.from({ length: 8 }, (_, i) => ({
      question: `kérdés ${i + 1}`, answer: `válasz ${i + 1}`, sources: [], confidence: 0.5,
    }));

    const conversation = buildAskConversation(history);

    expect(conversation).toHaveLength(6);
    expect(conversation[0].question).toBe('kérdés 3');
    expect(conversation.at(-1)!.question).toBe('kérdés 8');
  });
});
