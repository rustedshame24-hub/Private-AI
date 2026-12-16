import { ApiError } from "./chat-api.ts";
import type { ChatStreamEvent, ConversationDto, GenerationStats, MessageDto, MessageRole } from "./api-types.ts";

/**
 * saved: stored in the database. sending: question shown, server not answered yet.
 * streaming: reply arriving. unanswered: no reply came (API or model down, or stopped before the first word).
 * interrupted: reply broke off mid-way and was not stored. stopped: user stopped it; not stored either.
 */
export type MessageState = "saved" | "sending" | "streaming" | "unanswered" | "interrupted" | "stopped";

export interface ChatMessage {
  key: string;
  role: MessageRole;
  content: string;
  model: string | null;
  stats: GenerationStats | null;
  state: MessageState;
}

/** waiting: question sent, no reply text yet. streaming: reply text arriving. */
export type ChatPhase = "idle" | "loading" | "waiting" | "streaming";

export interface ChatState {
  conversationId: string | null;
  title: string | null;
  messages: ChatMessage[];
  phase: ChatPhase;
  /** Last failure, shown to the user (see describeError). */
  error: unknown;
}

export type ChatAction =
  | { type: "newChat" }
  | { type: "loadStarted"; conversationId: string }
  | { type: "loaded"; conversation: ConversationDto }
  | { type: "loadFailed"; error: unknown }
  | { type: "submitted"; text: string; key: string }
  | { type: "streamEvent"; event: ChatStreamEvent }
  | { type: "sendFailed"; error: unknown }
  | { type: "stopped" }
  | { type: "failed"; error: unknown }
  | { type: "errorDismissed" };

export const initialChatState: ChatState = { conversationId: null, title: null, messages: [], phase: "idle", error: null };

const StreamingReplyKey = "streaming-reply";

/** All chat screen changes in one pure function, so they can be tested without a browser. */
export function chatReducer(state: ChatState, action: ChatAction): ChatState {
  switch (action.type) {
    case "newChat":
      return initialChatState;
    case "loadStarted":
      return { ...initialChatState, conversationId: action.conversationId, phase: "loading" };
    case "loaded":
      // The user may have clicked another conversation while this one was loading.
      if (state.phase !== "loading" || action.conversation.id !== state.conversationId) {
        return state;
      }
      return { ...state, title: action.conversation.title, messages: action.conversation.messages.map(fromSaved), phase: "idle" };
    case "loadFailed":
      return { ...initialChatState, error: action.error };
    case "submitted":
      return {
        ...state,
        phase: "waiting",
        error: null,
        messages: [
          ...state.messages,
          { key: action.key, role: "user", content: action.text, model: null, stats: null, state: "sending" },
        ],
      };
    case "streamEvent":
      return isSending(state) ? applyStreamEvent(state, action.event) : state;
    case "sendFailed":
      return isSending(state) ? endReply(state, "interrupted", action.error) : state;
    case "stopped":
      return isSending(state) ? endReply(state, "stopped", null) : state;
    case "failed":
      return { ...state, error: action.error };
    case "errorDismissed":
      return { ...state, error: null };
  }
}

function applyStreamEvent(state: ChatState, event: ChatStreamEvent): ChatState {
  switch (event.type) {
    case "conversation":
      return {
        ...state,
        conversationId: event.conversationId,
        title: event.title,
        phase: "streaming",
        messages: [
          ...updateWhere(state.messages, (m) => m.state === "sending", (m) => ({ ...m, key: event.userMessageId, state: "saved" })),
          { key: StreamingReplyKey, role: "assistant", content: "", model: event.model, stats: null, state: "streaming" },
        ],
      };
    case "delta":
      return { ...state, messages: updateStreaming(state.messages, (m) => ({ ...m, content: m.content + event.text })) };
    case "done":
      return { ...state, phase: "idle", messages: updateStreaming(state.messages, () => fromSaved(event.message)) };
    case "error":
      return endReply(state, "interrupted", new ApiError(200, event.message, event.code));
  }
}

/** Ends a reply that did not finish: a started reply keeps its text; otherwise the question was left unanswered. */
function endReply(state: ChatState, replyState: "interrupted" | "stopped", error: unknown): ChatState {
  const messages =
    state.phase === "streaming"
      ? updateStreaming(state.messages, (m) => ({ ...m, state: replyState }))
      : updateWhere(state.messages, (m) => m.state === "sending", (m) => ({ ...m, state: "unanswered" }));
  return { ...state, phase: "idle", error, messages };
}

function isSending(state: ChatState): boolean {
  return state.phase === "waiting" || state.phase === "streaming";
}

function fromSaved(message: MessageDto): ChatMessage {
  return { key: message.id, role: message.role, content: message.content, model: message.model, stats: message.stats, state: "saved" };
}

function updateStreaming(messages: ChatMessage[], update: (message: ChatMessage) => ChatMessage): ChatMessage[] {
  return updateWhere(messages, (m) => m.state === "streaming", update);
}

function updateWhere(
  messages: ChatMessage[],
  matches: (message: ChatMessage) => boolean,
  update: (message: ChatMessage) => ChatMessage,
): ChatMessage[] {
  return messages.map((message) => (matches(message) ? update(message) : message));
}
