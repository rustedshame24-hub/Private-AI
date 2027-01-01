// JSON shapes of the Private AI API (see backend/src/PrivateAI.API/Contracts). Dates are ISO 8601 strings.

export type MessageRole = "user" | "assistant";

export interface GenerationStats {
  promptTokens: number;
  completionTokens: number;
  durationSeconds: number;
  tokensPerSecond: number;
}

/** A document passage a reply can cite as [number]. */
export interface MessageSourceDto {
  number: number;
  documentId: string;
  fileName: string;
  /** Page in a PDF; null for other files. */
  pageNumber: number | null;
  chunkIndex: number;
  text: string;
  score: number;
  /** Version of the document that was read; null or absent in replies saved before it was kept, as is the date. */
  version?: number | null;
  /** When that version was uploaded. */
  uploadedAt?: string | null;
}

/** An earlier conversation a reply can cite as [number]. */
export interface EarlierConversationDto {
  number: number;
  /** To open it; it may have been deleted since. */
  conversationId: string;
  title: string;
  /** When that what the reply is about was said. */
  at: string;
}

/**
 * What a reply from the documents or from earlier conversations says and those do not. Code cannot tell whether it is wrong, so the
 * user should look.
 */
export interface MessageCheckDto {
  /** Numbers as the reply writes them, e.g. "1.450". */
  numbers: string[];
  /** Citation numbers without a source. */
  citations: number[];
}

/** One row of counts in a chart: one value per category, in the same order. */
export interface ChartSeriesDto {
  name: string;
  values: number[];
}

/**
 * Counts to draw, made by the API from the HR data (never by the model). A pie has one series (a slice per
 * category); a bar chart has a bar per category, stacked from its series (e.g. Hadir, Sakit, Cuti).
 */
export interface ChartDto {
  kind: "pie" | "bar";
  title: string;
  categories: string[];
  series: ChartSeriesDto[];
}

/** A lookup the model made in a system, e.g. name "data_absensi", arguments { karyawan: "K-001", dari: "2026-12-02" }. */
export interface ToolCallDto {
  name: string;
  /** As the model sent them; may contain empty placeholders such as "" or "None", which the API ignored. */
  arguments: Record<string, string>;
  succeeded: boolean;
  recordCount: number;
  /** The chart a count drew (jumlah_absensi or jumlah_karyawan with jenis; grafik_absensi in older replies); null or absent otherwise. */
  chart?: ChartDto | null;
}

/**
 * Where a reply gets its facts, by its id, such as "documents". One per reply; the model chooses it unless the request
 * names one. Which there are differs per customer: GET /api/sources lists them.
 */
export type AnswerSource = string;

/** One answer source of GET /api/sources, in the order to show them. */
export interface AnswerSourceDto {
  id: AnswerSource;
  /** The name to show. */
  label: string;
  /** What can be asked, for the start page; null for a source that is not listed there. */
  about: string | null;
  /** The system its data comes from, e.g. "sistem HR"; null when it looks nothing up in one. */
  system: string | null;
}

/**
 * How the reply's answer source was decided: by the model, by the request, a fallback when the model's choice was unusable, or by
 * the words of the message ("conversation"), when it goes on from the previous answer or refers to an earlier conversation.
 */
export type AnswerSourceChosenBy = "picker" | "request" | "fallback" | "conversation";

/** A question the user may choose, when their message could mean more than one. */
export interface MessageChoiceDto {
  /** Sent as the next message to choose it, e.g. "A". */
  letter: string;
  question: string;
}

export type RatingVerdict = "right" | "wrong";

/** What is wrong with a reply, as far as the user can tell. */
export type RatingReason = "wrongSource" | "wrongData" | "notAnswered" | "other";

/** What the user thinks of a reply. */
export interface MessageRatingDto {
  verdict: RatingVerdict;
  /** Null when it is right, or when the user did not say; the same for the correction. */
  reason: RatingReason | null;
  /** What the answer should have been. */
  correction: string | null;
  /** When the rating last changed. */
  ratedAt: string;
}

/** Body of PUT /api/conversations/{id}/messages/{messageId}/rating; the last two only for a wrong reply. */
export interface RateReplyRequest {
  verdict: RatingVerdict;
  reason?: RatingReason | null;
  correction?: string | null;
}

/**
 * What a reply has to do with the notes of the user, by their ids: GET /api/memories has what they say. With nothing read, the reply
 * only says what was done with a note, and is no answer.
 */
export interface NotesOfReplyDto {
  /** The notes the model read for it. */
  read: string[];
  /** The note the message asked for. */
  saved: string | null;
  /** An earlier note about nearly the same as that one. */
  mayReplace: string | null;
  /** The notes the user asked to see, latest first; null or absent when they did not. */
  listed?: string[] | null;
}

export interface MessageDto {
  id: string;
  role: MessageRole;
  content: string;
  model: string | null;
  createdAt: string;
  stats: GenerationStats | null;
  /** Passages the reply was given; [] when the documents had nothing relevant; null when they were not searched. */
  sources?: MessageSourceDto[] | null;
  /** Lookups made for the reply; [] when offered but not used; null when not offered. */
  toolCalls?: ToolCallDto[] | null;
  /** Where the reply's answer came from; null or absent for questions and replies saved before it was kept. */
  answerSource?: AnswerSource | null;
  /** The name to show for the answer source, also when it can no longer be asked. */
  answerSourceLabel?: string | null;
  /** What the reply asks to choose from; the content has them too. Null or absent for every other message. */
  choices?: MessageChoiceDto[] | null;
  /** Empty lists when nothing was found; null or absent when the reply was not written from documents or earlier conversations. */
  check?: MessageCheckDto | null;
  /** Null or absent until the user says what they think of the reply. */
  rating?: MessageRatingDto | null;
  /** Conversations the reply refers to; [] when none was found; null or absent when it is about something else. */
  earlierConversations?: EarlierConversationDto[] | null;
  /** Null or absent when the reply has nothing to do with notes. */
  notes?: NotesOfReplyDto | null;
}

export interface ConversationDto {
  id: string;
  title: string;
  createdAt: string;
  updatedAt: string;
  messages: MessageDto[];
}

export interface ConversationSummary {
  id: string;
  title: string;
  createdAt: string;
  updatedAt: string;
  messageCount: number;
}

export interface ModelsDto {
  defaultModel: string;
  allowedModels: string[];
}

export interface SendMessageRequest {
  conversationId?: string;
  message: string;
  model?: string;
  /** Where the answer comes from; left out, the model chooses ("auto"). */
  source?: "auto" | AnswerSource;
}

/**
 * Events of the POST /api/chat stream, in order: conversation, source (where the answer comes from), sources
 * (documents only) or conversations (earlier conversations only), notes (only when notes of the user have to do with it), toolCall
 * (one per lookup in a system), delta..., then done or error.
 */
export type ChatStreamEvent =
  | { type: "conversation"; conversationId: string; title: string; userMessageId: string; model: string }
  | { type: "source"; source: AnswerSource; chosenBy: AnswerSourceChosenBy; label: string | null }
  | { type: "sources"; sources: MessageSourceDto[] }
  | { type: "conversations"; conversations: EarlierConversationDto[] }
  | { type: "notes"; notes: NotesOfReplyDto }
  | { type: "toolCall"; toolCall: ToolCallDto }
  | { type: "delta"; text: string }
  | { type: "done"; message: MessageDto }
  | { type: "error"; code: string; message: string };

/** Why an answer is to be looked at: the user said it is wrong, or code recognised a problem. */
export type ReviewReason = "ratedWrong" | "notFound" | "toolFailed" | "needsCheck" | "noAnswer";

/** done: what was wrong is taken care of. ignored: nothing needs to be done. */
export type ReviewDecision = "done" | "ignored";

/** A question whose answer is to be looked at; the answer itself is in its conversation. */
export interface ReviewItemDto {
  questionId: string;
  conversationId: string;
  /** Null when there is no answer. */
  replyId: string | null;
  askedAt: string;
  question: string;
  source: AnswerSource | null;
  reasons: ReviewReason[];
}

/** How often the mark "Perlu dicek" was mistaken: answers with it, and those of them rated right and wrong. */
export interface CheckMarksDto {
  marked: number;
  ratedRight: number;
  ratedWrong: number;
}

/** GET /api/reviews: latest question first. */
export interface ReviewListDto {
  items: ReviewItemDto[];
  checkMarks: CheckMarksDto;
}

/** One step of making an answer, e.g. "pickSource"; tokens are 0 for a step without the model. */
export interface TraceStepDto {
  kind: string;
  durationSeconds: number;
  promptTokens: number;
  completionTokens: number;
}

/** How a question was answered, or why it was not. The words come from the API; one this UI does not know is shown as it is. */
export interface TraceDto {
  /** Finds everything done for the question in the log. */
  traceId: string | null;
  outcome: string;
  failure: string | null;
  messageKind: string | null;
  /** What the message was answered as, when it was completed from the conversation. */
  question: string | null;
  source: AnswerSource | null;
  chosenBy: AnswerSourceChosenBy | null;
  hintFailure: string | null;
  model: string;
  temperature: number | null;
  versions: { prompts: string; configuration: string; fingerprint: string; build: string };
  durationSeconds: number;
  steps: TraceStepDto[];
  refusedRewrites: { text: string; problems: string[] }[];
}

/** GET /api/reviews/{questionId}. */
export interface ReviewDto {
  item: ReviewItemDto;
  /** Null for a question asked before it was kept. */
  trace: TraceDto | null;
  /** The question before it, when it was read as going on from that. */
  goesOnFrom: string | null;
}

/** Body of POST /api/test-questions. */
export interface CreateTestQuestionRequest {
  /** The question whose answer was reviewed. */
  questionId: string;
  question: string;
  before: string | null;
  source: AnswerSource;
  mustBeNotFound: boolean;
  /** Each as "a/b" for either a or b. */
  mustSay: string[];
  mustNotSay: string[];
}

/** One item of GET /api/test-questions. */
export interface TestQuestionDto {
  id: string;
  question: string;
  before: string | null;
  source: AnswerSource;
  mustBeNotFound: boolean;
  mustSay: string[];
  mustNotSay: string[];
  createdAt: string;
  /** Null when it was not asked yet. */
  lastResult: TestQuestionResultDto | null;
}

/** How a test question went in the latest evaluation. */
export interface TestQuestionResultDto {
  /** The number the command "evaluate" shows. */
  run: number;
  startedAt: string;
  /** How often the answer was right, of how often it was asked. */
  right: number;
  asked: number;
  /** Of the last wrong answer. */
  mistakes: MistakeDto[];
  answer: string | null;
}

export type MistakeKind = "wrongSource" | "missingWords" | "forbiddenWords" | "notFound" | "shouldBeNotFound" | "askedBack" | "noAnswer";

export interface MistakeDto {
  kind: MistakeKind;
  /** The source, the words or the code it is about. */
  detail: string | null;
}

/** preference: read for every question. context and decision: read when it matters for the question. */
export type NoteKind = "preference" | "context" | "decision";

/** Something the user wants to be remembered in every conversation. */
export interface MemoryNoteDto {
  id: string;
  text: string;
  kind: NoteKind;
  /** The last day it holds, e.g. "2027-07-31"; null when it holds until it is deleted. */
  validUntil: string | null;
  /** Where it was said, which deletes the note when it is deleted; null when it was written by itself. */
  conversationId: string | null;
  /** Null in the answer to a change. */
  conversationTitle: string | null;
  /** Its last day has passed, so it is no longer used. */
  isOver: boolean;
  createdAt: string;
  changedAt: string;
}

/** GET /api/memories: the note that changed last first. */
export interface MemoriesDto {
  /** Whether notes and earlier conversations are used. */
  isOn: boolean;
  notes: MemoryNoteDto[];
  proposals: MemoryProposalsDto;
}

/** What was proposed to the user so far. */
export interface MemoryProposalsDto {
  /** Those the user has not decided on; empty while the memory is off. */
  open: MemoryProposalDto[];
  saved: number;
  ignored: number;
}

/** Something the user said that may be worth remembering. It is not remembered until they save it. */
export interface MemoryProposalDto {
  id: string;
  conversationId: string;
  /** The reply it is shown under. */
  replyId: string;
  /** In the user's own words. */
  text: string;
  kind: NoteKind;
}

/** Body of POST /api/memories. */
export interface SaveNoteRequest {
  text: string;
  /** Left out, the API goes by the words. */
  kind?: NoteKind;
  validUntil?: string | null;
  conversationId?: string | null;
  /** The proposal this answers, also when its words were changed. */
  proposalId?: string | null;
}

/** Body of PUT /api/memories/{id}: the whole note. */
export interface ChangeNoteRequest {
  text: string;
  kind: NoteKind;
  validUntil: string | null;
}

export interface NoteSavedDto {
  /** The note, or the one that said the same already. */
  note: MemoryNoteDto;
  /** An earlier note about nearly the same, to ask the user whether it should go. */
  mayReplace: MemoryNoteDto | null;
}

/** Text body of GET /health. */
export type HealthStatus = "Healthy" | "Degraded" | "Unhealthy";

export type DocumentKind = "pdf" | "text" | "markdown" | "word";

/**
 * processing: text stored, being indexed. ready: can be searched. failed: see failureReason. replaced: a newer version is ready,
 * so this one is kept but no longer searched.
 */
export type DocumentStatus = "processing" | "ready" | "failed" | "replaced";

/** One document in the knowledge base (GET /api/knowledge/documents, answer of the upload). */
export interface KnowledgeDocumentDto {
  id: string;
  fileName: string;
  kind: DocumentKind;
  sizeBytes: number;
  status: DocumentStatus;
  failureReason: string | null;
  chunkCount: number;
  uploadedAt: string;
  processedAt: string | null;
  /** 1, or one more than the document it replaces. */
  version: number;
  /** The document this one is a newer version of; that document may be deleted since. */
  replacesId: string | null;
}

/** GET /api/knowledge/index: whether the documents can be searched, and how far a new index is. */
export interface KnowledgeIndexDto {
  /** waiting: it could not be built and is tried again by itself; see problem. */
  state: "building" | "waiting" | "ready";
  /** While a new index is built, the older one still answers. */
  searchable: boolean;
  documentsDone: number;
  documentsTotal: number;
  problem: string | null;
}
