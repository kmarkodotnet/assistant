export type ProcessingStatus = 'Pending' | 'Extracting' | 'Analyzing' | 'Done' | 'Failed';
export type SourceType = 'Upload' | 'Email' | 'Manual';
export type Origin = 'Manual' | 'AiSuggested' | 'AiApproved' | 'ImportedEmail' | 'ImportedFile';
export type ExtractionMethod = 'PdfTextLayer' | 'TesseractOcr' | 'ManualPaste' | 'EmailBody';

export interface DocumentDto {
  id: string;
  title: string;
  originalFileName: string;
  mimeType: string;
  sizeBytes: number;
  sha256: string;
  sourceType: SourceType;
  isPrivate: boolean;
  processingStatus: ProcessingStatus;
  documentDate: string | null;
  relatedFamilyMemberId: string | null;
  createdByUserAccountId: string;
  createdUtc: string;
  updatedUtc: string;
}

export interface DocumentDetailDto extends DocumentDto {
  textSummary: {
    charCount: number;
    languageDetected: string | null;
    isManuallyEdited: boolean;
    extractionMethod: ExtractionMethod;
  } | null;
  aiSummary: string | null;
}

export interface DocumentTextDto {
  content: string;
  extractionMethod: ExtractionMethod;
  languageDetected: string | null;
  charCount: number;
  isManuallyEdited: boolean;
}

export interface DocumentListResponse {
  items: DocumentDto[];
  page: number;
  pageSize: number;
  totalCount: number;
}

/** Egy korábbi fordulat a dokumentum-chatben (07-llm-melyebb-integracio A3) — ugyanaz az alak,
 * mint a keresés A1-es `ConversationTurn`-je, csak a documents modulhoz külön deklarálva, hogy a
 * feature-ök ne importáljanak egymás modelljeiből. */
export interface DocumentConversationTurn {
  question: string;
  answerSummary: string;
  referencedIds: string[];
}

export interface DocumentAskResponse {
  answer: string;
  answerSources: string[];
  confidence: number;
}
