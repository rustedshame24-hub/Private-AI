// JSON shapes of the Private AI API (see src/PrivateAI.API/Contracts). Dates are ISO 8601 strings.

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

/** A lookup the model made in the HR system, e.g. name "data_absensi", arguments { karyawan: "K-001", dari: "2026-12-02" }. */
export interface ToolCallDto {
  name: string;
  /** As the model sent them; may contain empty placeholders such as "" or "None", which the API ignored. */
  arguments: Record<string, string>;
  succeeded: boolean;
  recordCount: number;
  /** The chart a count drew (jumlah_absensi or jumlah_karyawan with jenis; grafik_absensi in older replies); null or absent otherwise. */
  chart?: ChartDto | null;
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
  /** HR lookups made for the reply; [] when offered but not used; null when not offered. */
  toolCalls?: ToolCallDto[] | null;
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
  /** Answer from the uploaded documents. At most one of useKnowledge, useAttendance and useEmployees (the API answers 400). */
  useKnowledge?: boolean;
  /** Let the model look up attendance in the HR system. */
  useAttendance?: boolean;
  /** Let the model look up employees in the HR system: their details and length of service. */
  useEmployees?: boolean;
}

/**
 * Events of the POST /api/chat stream, in order: conversation, sources (documents only), toolCall (attendance
 * only, one per lookup), delta..., then done or error.
 */
export type ChatStreamEvent =
  | { type: "conversation"; conversationId: string; title: string; userMessageId: string; model: string }
  | { type: "sources"; sources: MessageSourceDto[] }
  | { type: "toolCall"; toolCall: ToolCallDto }
  | { type: "delta"; text: string }
  | { type: "done"; message: MessageDto }
  | { type: "error"; code: string; message: string };

/** Text body of GET /health. */
export type HealthStatus = "Healthy" | "Degraded" | "Unhealthy";

export type DocumentKind = "pdf" | "text" | "markdown" | "word";

/** processing: text stored, being indexed. ready: can be searched. failed: see failureReason. */
export type DocumentStatus = "processing" | "ready" | "failed";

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
}
