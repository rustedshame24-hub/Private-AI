import type { components } from "./api-schema.ts";

// The JSON shapes of the Private AI API by the names this UI gives them. What is in them comes from the API's own contracts
// (api-schema.ts, made by scripts/update-api-types.ps1), with their descriptions. Dates are ISO 8601 texts.

type Schemas = components["schemas"];

export type MessageDto = Schemas["MessageResponse"];
export type MessageRole = MessageDto["role"];
export type GenerationStats = Schemas["GenerationStatsResponse"];
/** A document passage a reply can cite as [number]. */
export type MessageSourceDto = Schemas["MessageSourceResponse"];
/** An earlier conversation a reply can cite as [number]. */
export type EarlierConversationDto = Schemas["EarlierConversationResponse"];
export type MessageCheckDto = Schemas["MessageCheckResponse"];
export type MessageChoiceDto = Schemas["MessageChoiceResponse"];
export type NotesOfReplyDto = Schemas["NotesEvent"];
export type ToolCallDto = Schemas["MessageToolCallResponse"];
/** The one number a lookup came down to: "1.320 pesanan". */
export type KeyNumberDto = NonNullable<ToolCallDto["keyNumber"]>;
/** What a lookup found as a table: every row, or a row per group that was counted. */
export type TableDto = Schemas["DataTableResponse"];
export type TableColumnDto = Schemas["TableColumnResponse"];
/** The rows of an earlier reply as they are now, for each lookup whose rows were not saved. */
export type LatestTablesDto = Schemas["LatestTablesResponse"];
export type LatestTableDto = Schemas["LatestTableResponse"];
export type ChartDto = Schemas["MessageChartResponse"];
export type ChartSeriesDto = Schemas["ChartSeriesResponse"];
export type MessageRatingDto = Schemas["MessageRatingResponse"];
export type RatingVerdict = MessageRatingDto["verdict"];
export type RatingReason = NonNullable<MessageRatingDto["reason"]>;
export type RateReplyRequest = Schemas["RateReplyRequest"];

export type ConversationDto = Schemas["ConversationResponse"];
export type ConversationSummary = Schemas["ConversationSummary"];
export type ModelsDto = Schemas["ModelsResponse"];
export type AnswerSourceDto = Schemas["SourceResponse"];
/** A system registered by a connector file, and whether it answers. */
export type ConnectorDto = Schemas["ConnectorResponse"];
/** An answer source by its id, such as "documents". Which there are differs per customer: GET /api/sources lists them. */
export type AnswerSource = AnswerSourceDto["id"];
export type SendMessageRequest = Schemas["SendMessageRequest"];

type ChatEvent = Schemas["ChatEvents"];
export type ChatEventName = ChatEvent["event"];
/** The JSON of one event of the POST /api/chat stream. */
export type ChatEventData<Name extends ChatEventName> = Extract<ChatEvent, { event: Name }>["data"];

/**
 * The events of the POST /api/chat stream as this UI handles them, in order: conversation, source (where the answer comes from), sources
 * (documents only) or conversations (earlier conversations only), notes (only when notes of the user have to do with it), toolCall
 * (one per lookup in a system), delta..., then done or error.
 */
export type ChatStreamEvent =
  | ({ type: "conversation" } & ChatEventData<"conversation">)
  | ({ type: "source" } & ChatEventData<"source">)
  | ({ type: "sources" } & ChatEventData<"sources">)
  | ({ type: "conversations" } & ChatEventData<"conversations">)
  | { type: "notes"; notes: ChatEventData<"notes"> }
  | { type: "toolCall"; toolCall: ChatEventData<"toolCall"> }
  | ({ type: "delta" } & ChatEventData<"delta">)
  | { type: "done"; message: ChatEventData<"done"> }
  | ({ type: "error" } & ChatEventData<"error">);

/** GET /api/reviews: latest question first. */
export type ReviewListDto = Schemas["ReviewListResponse"];
export type ReviewItemDto = Schemas["ReviewItemResponse"];
/** Why an answer is to be looked at: the user said it is wrong, or code recognised a problem. */
export type ReviewReason = ReviewItemDto["reasons"][number];
/** done: what was wrong is taken care of. ignored: nothing needs to be done. */
export type ReviewDecision = NonNullable<Schemas["DecideReviewRequest"]["decision"]>;
export type CheckMarksDto = Schemas["CheckMarksResponse"];
export type ReviewDto = Schemas["ReviewResponse"];
/** How a question was answered, or why it was not. Its words come from the API; one this UI does not know is shown as it is. */
export type TraceDto = Schemas["TraceResponse"];
export type TraceStepDto = Schemas["TraceStepResponse"];
export type AnswerSourceChosenBy = NonNullable<TraceDto["chosenBy"]>;

export type CreateTestQuestionRequest = Schemas["CreateTestQuestionRequest"];
export type TestQuestionDto = Schemas["TestQuestionResponse"];
export type TestQuestionResultDto = Schemas["TestQuestionResultResponse"];
export type MistakeDto = Schemas["MistakeResponse"];
export type MistakeKind = MistakeDto["kind"];

/** GET /api/memories: the note that changed last first. */
export type MemoriesDto = Schemas["MemoriesResponse"];
export type MemoryNoteDto = Schemas["MemoryNoteResponse"];
/** preference: read for every question. context and decision: read when it matters for the question. */
export type NoteKind = MemoryNoteDto["kind"];
export type MemoryProposalsDto = Schemas["MemoryProposalsResponse"];
/** Something the user said that may be worth remembering. It is not remembered until they save it. */
export type MemoryProposalDto = Schemas["MemoryProposalResponse"];
export type SaveNoteRequest = Schemas["SaveMemoryRequest"];
export type ChangeNoteRequest = Schemas["ChangeMemoryRequest"];
export type NoteSavedDto = Schemas["MemorySavedResponse"];

/** Text body of GET /health, which is not in the OpenAPI document. */
export type HealthStatus = "Healthy" | "Degraded" | "Unhealthy";

export type KnowledgeDocumentDto = Schemas["KnowledgeDocumentResponse"];
export type DocumentKind = KnowledgeDocumentDto["kind"];
/**
 * processing: text stored, being indexed. ready: can be searched. failed: see failureReason. replaced: a newer version is ready,
 * so this one is kept but no longer searched.
 */
export type DocumentStatus = KnowledgeDocumentDto["status"];
/** GET /api/knowledge/index: whether the documents can be searched, and how far a new index is. */
export type KnowledgeIndexDto = Schemas["KnowledgeIndexResponse"];
