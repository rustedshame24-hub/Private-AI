// JSON shapes of the Private AI API (see src/PrivateAI.API/Contracts). Dates are ISO 8601 strings.

export type MessageRole = "user" | "assistant";

export interface GenerationStats {
  promptTokens: number;
  completionTokens: number;
  durationSeconds: number;
  tokensPerSecond: number;
}

export interface MessageDto {
  id: string;
  role: MessageRole;
  content: string;
  model: string | null;
  createdAt: string;
  stats: GenerationStats | null;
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
}

/** Events of the POST /api/chat stream, in order: conversation, delta..., then done or error. */
export type ChatStreamEvent =
  | { type: "conversation"; conversationId: string; title: string; userMessageId: string; model: string }
  | { type: "delta"; text: string }
  | { type: "done"; message: MessageDto }
  | { type: "error"; code: string; message: string };

/** Text body of GET /health. */
export type HealthStatus = "Healthy" | "Degraded" | "Unhealthy";
