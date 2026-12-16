import type {
  ChatStreamEvent,
  ConversationDto,
  ConversationSummary,
  HealthStatus,
  MessageDto,
  ModelsDto,
  SendMessageRequest,
} from "./api-types.ts";
import { SseParser, type SseEvent } from "./sse.ts";

/** Status 0 means the API could not be reached at all (not running, wrong URL, CORS refused). */
export const UnreachableStatus = 0;

/** The stream closed before a "done" or "error" event: the reply never finished. */
export const StreamEndedCode = "StreamEnded";

/** A failed API call. `code` comes from the API's problem details (Unavailable, ModelNotFound, Failed, Conflict). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string | null;
  readonly detail: string | null;
  readonly fieldErrors: Record<string, string[]>;

  constructor(
    status: number,
    message: string,
    code: string | null = null,
    detail: string | null = null,
    fieldErrors: Record<string, string[]> = {},
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
    this.detail = detail;
    this.fieldErrors = fieldErrors;
  }
}

export interface ChatApi {
  getModels(): Promise<ModelsDto>;
  listConversations(): Promise<ConversationSummary[]>;
  getConversation(id: string): Promise<ConversationDto>;
  deleteConversation(id: string): Promise<void>;
  /** Resolves with the status even when it is Unhealthy (HTTP 503); throws only if the API is unreachable. */
  getHealth(): Promise<HealthStatus>;
  /** Streams the reply; resolves after the "done" or "error" event. Abort with `signal` to stop it. */
  sendMessage(
    request: SendMessageRequest,
    onEvent: (event: ChatStreamEvent) => void,
    signal?: AbortSignal,
  ): Promise<void>;
}

interface ProblemDetails {
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
}

export function createChatApi(baseUrl: string, fetchImpl: typeof fetch = fetch): ChatApi {
  async function send(path: string, init?: RequestInit): Promise<Response> {
    let response: Response;
    try {
      response = await fetchImpl(`${baseUrl}${path}`, init);
    } catch (error) {
      if (isAbort(error)) {
        throw error;
      }
      throw new ApiError(UnreachableStatus, "The API could not be reached.", null, describe(error));
    }
    return response;
  }

  async function sendOk(path: string, init?: RequestInit): Promise<Response> {
    const response = await send(path, init);
    if (!response.ok) {
      throw await toApiError(response);
    }
    return response;
  }

  const getJson = async <T>(path: string): Promise<T> => (await (await sendOk(path)).json()) as T;

  return {
    getModels: () => getJson<ModelsDto>("/api/models"),
    listConversations: () => getJson<ConversationSummary[]>("/api/conversations"),
    getConversation: (id) => getJson<ConversationDto>(`/api/conversations/${encodeURIComponent(id)}`),

    async deleteConversation(id) {
      await sendOk(`/api/conversations/${encodeURIComponent(id)}`, { method: "DELETE" });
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
    throw new ApiError(UnreachableStatus, "The connection to the API was lost.", StreamEndedCode, describe(error));
  }
}

function toStreamEvent({ event, data }: SseEvent): ChatStreamEvent | null {
  switch (event) {
    case "conversation": {
      const parsed = JSON.parse(data) as Omit<Extract<ChatStreamEvent, { type: "conversation" }>, "type">;
      return { type: "conversation", ...parsed };
    }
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

async function toApiError(response: Response): Promise<ApiError> {
  const fallback = `HTTP ${response.status}`;
  let problem: ProblemDetails = {};
  try {
    problem = (await response.json()) as ProblemDetails;
  } catch {
    // Not JSON (e.g. a proxy error page): the status code alone still says what happened.
  }

  return new ApiError(
    response.status,
    problem.title ?? fallback,
    problem.code ?? null,
    problem.detail ?? null,
    problem.errors ?? {},
  );
}

function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === "AbortError";
}

function describe(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
