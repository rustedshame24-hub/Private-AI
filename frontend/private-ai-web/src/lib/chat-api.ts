import type {
  AnswerSourceDto,
  ChatStreamEvent,
  ConversationDto,
  ConversationSummary,
  EarlierConversationDto,
  HealthStatus,
  MessageDto,
  MessageRatingDto,
  MessageSourceDto,
  ModelsDto,
  NotesOfReplyDto,
  RateReplyRequest,
  SendMessageRequest,
  ToolCallDto,
} from "./api-types.ts";
import { ApiError, UnreachableStatus, createHttp, failureText, isAbort } from "./http.ts";
import { SseParser, type SseEvent } from "./sse.ts";

export { ApiError, UnreachableStatus } from "./http.ts";

/** The stream closed before a "done" or "error" event: the reply never finished. */
export const StreamEndedCode = "StreamEnded";

export interface ChatApi {
  getModels(): Promise<ModelsDto>;
  /** The answer sources that can be asked, in the order to show them. */
  getSources(): Promise<AnswerSourceDto[]>;
  listConversations(): Promise<ConversationSummary[]>;
  getConversation(id: string): Promise<ConversationDto>;
  deleteConversation(id: string): Promise<void>;
  /** Says whether a reply is right, in place of what was said before; resolves with the rating as it was saved. */
  rateReply(conversationId: string, messageId: string, rating: RateReplyRequest): Promise<MessageRatingDto>;
  takeBackRating(conversationId: string, messageId: string): Promise<void>;
  /** Resolves with the status even when it is Unhealthy (HTTP 503); throws only if the API is unreachable. */
  getHealth(): Promise<HealthStatus>;
  /** Streams the reply; resolves after the "done" or "error" event. Abort with `signal` to stop it. */
  sendMessage(
    request: SendMessageRequest,
    onEvent: (event: ChatStreamEvent) => void,
    signal?: AbortSignal,
  ): Promise<void>;
}

export function createChatApi(baseUrl: string, fetchImpl: typeof fetch = fetch): ChatApi {
  const { send, sendOk, getJson } = createHttp(baseUrl, fetchImpl);

  return {
    getModels: () => getJson<ModelsDto>("/api/models"),
    getSources: () => getJson<AnswerSourceDto[]>("/api/sources"),
    listConversations: () => getJson<ConversationSummary[]>("/api/conversations"),
    getConversation: (id) => getJson<ConversationDto>(`/api/conversations/${encodeURIComponent(id)}`),

    async deleteConversation(id) {
      await sendOk(`/api/conversations/${encodeURIComponent(id)}`, { method: "DELETE" });
    },

    async rateReply(conversationId, messageId, rating) {
      const response = await sendOk(ratingPath(conversationId, messageId), {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(rating),
      });
      return (await response.json()) as MessageRatingDto;
    },

    async takeBackRating(conversationId, messageId) {
      await sendOk(ratingPath(conversationId, messageId), { method: "DELETE" });
    },

    async getHealth() {
      const response = await send("/health");
      return (await response.text()) as HealthStatus;
    },

    async sendMessage(request, onEvent, signal) {
      const response = await sendOk("/api/chat", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(request),
        signal,
      });
      await readEventStream(response, onEvent);
    },
  };
}

function ratingPath(conversationId: string, messageId: string): string {
  return `/api/conversations/${encodeURIComponent(conversationId)}/messages/${encodeURIComponent(messageId)}/rating`;
}

async function readEventStream(response: Response, onEvent: (event: ChatStreamEvent) => void): Promise<void> {
  if (!response.body) {
    throw new ApiError(response.status, "The reply had no body.", StreamEndedCode);
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  const parser = new SseParser();

  try {
    while (true) {
      const { done, value } = await readChunk(reader);
      // stream: true keeps a multi-byte character that is split between chunks until it is complete.
      const text = done ? decoder.decode() : decoder.decode(value, { stream: true });
      for (const event of parser.push(text).map(toStreamEvent)) {
        if (event) {
          onEvent(event);
          if (event.type === "done" || event.type === "error") {
            return;
          }
        }
      }

      if (done) {
        throw new ApiError(response.status, "The connection closed before the reply was finished.", StreamEndedCode);
      }
    }
  } finally {
    reader.releaseLock();
  }
}

async function readChunk(reader: ReadableStreamDefaultReader<Uint8Array>) {
  try {
    return await reader.read();
  } catch (error) {
    if (isAbort(error)) {
      throw error;
    }
    throw new ApiError(UnreachableStatus, "The connection to the API was lost.", StreamEndedCode, failureText(error));
  }
}

function toStreamEvent({ event, data }: SseEvent): ChatStreamEvent | null {
  switch (event) {
    case "conversation": {
      const parsed = JSON.parse(data) as Omit<Extract<ChatStreamEvent, { type: "conversation" }>, "type">;
      return { type: "conversation", ...parsed };
    }
    case "source": {
      const parsed = JSON.parse(data) as Omit<Extract<ChatStreamEvent, { type: "source" }>, "type">;
      return { type: "source", source: parsed.source, chosenBy: parsed.chosenBy, label: parsed.label ?? null };
    }
    case "sources":
      return { type: "sources", sources: (JSON.parse(data) as { sources: MessageSourceDto[] }).sources };
    case "conversations":
      return { type: "conversations", conversations: (JSON.parse(data) as { conversations: EarlierConversationDto[] }).conversations };
    case "notes":
      return { type: "notes", notes: JSON.parse(data) as NotesOfReplyDto };
    case "toolCall":
      return { type: "toolCall", toolCall: JSON.parse(data) as ToolCallDto };
    case "delta":
      return { type: "delta", text: (JSON.parse(data) as { text: string }).text };
    case "done":
      return { type: "done", message: JSON.parse(data) as MessageDto };
    case "error": {
      const parsed = JSON.parse(data) as { code: string; message: string };
      return { type: "error", code: parsed.code, message: parsed.message };
    }
    default:
      return null; // newer API versions may add events; old UIs simply skip them
  }
}
