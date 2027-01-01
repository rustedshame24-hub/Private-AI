import { ApiError } from "./chat-api.ts";
import type {
  AnswerSource,
  ChatStreamEvent,
  ConversationDto,
  EarlierConversationDto,
  GenerationStats,
  MessageCheckDto,
  MessageChoiceDto,
  MessageDto,
  MessageRatingDto,
  MessageRole,
  MessageSourceDto,
  NotesOfReplyDto,
  ToolCallDto,
} from "./api-types.ts";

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
  /** Document passages the reply was given (null: documents not searched). */
  sources: MessageSourceDto[] | null;
  /** Lookups made for the reply, in the HR system or a connector's (null: no tools used). */
  toolCalls: ToolCallDto[] | null;
  /** Where a reply's answer came from; null for questions, and for a reply until the API has said. */
  answerSource: AnswerSource | null;
  /** The name to show for a connector's answer source; null for the built-in sources. */
  answerSourceLabel: string | null;
  /** The questions this reply asks to choose from; null when it is an answer. */
  choices: MessageChoiceDto[] | null;
  /** Earlier conversations the reply refers to (null: it is about something else). */
  earlierConversations: EarlierConversationDto[] | null;
  /** What the reply has to do with the notes of the user; null when nothing. */
  notes: NotesOfReplyDto | null;
  /** What to look at in a reply from the documents or earlier conversations; null when it was not checked, also while it is being written. */
  check: MessageCheckDto | null;
  /** What the user thinks of the reply; null until they say. */
  rating: MessageRatingDto | null;
  state: MessageState;
}

/** waiting: question sent, no reply text yet. streaming: reply text arriving. */
export type ChatPhase = "idle" | "loading" | "waiting" | "streaming";

export interface ChatState {
  conversationId: string | null;
  title: string | null;
  messages: ChatMessage[];
  phase: ChatPhase;
  /** Where the reply on its way gets its facts; null until the API says, and when no reply is on its way. */
  answerSource: AnswerSource | null;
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
  | { type: "rated"; messageId: string; rating: MessageRatingDto | null }
  | { type: "failed"; error: unknown }
  | { type: "errorDismissed" };

export const initialChatState: ChatState = {
  conversationId: null,
  title: null,
  messages: [],
  phase: "idle",
  answerSource: null,
  error: null,
};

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
        answerSource: null,
        error: null,
        messages: [
          ...state.messages,
          {
            key: action.key,
            role: "user",
            content: action.text,
            model: null,
            stats: null,
            sources: null,
            toolCalls: null,
            answerSource: null,
            answerSourceLabel: null,
            choices: null,
            earlierConversations: null,
            notes: null,
            check: null,
            rating: null,
            state: "sending",
          },
        ],
      };
    case "streamEvent":
      return isSending(state) ? applyStreamEvent(state, action.event) : state;
    case "sendFailed":
      return isSending(state) ? endReply(state, "interrupted", action.error) : state;
    case "stopped":
      return isSending(state) ? endReply(state, "stopped", null) : state;
    case "rated":
      return { ...state, messages: updateWhere(state.messages, (m) => m.key === action.messageId, (m) => ({ ...m, rating: action.rating })) };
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
          {
            // Of its own question: a stopped or interrupted reply stays on screen, next to the reply that comes after it.
            key: `reply-to-${event.userMessageId}`,
            role: "assistant",
            content: "",
            model: event.model,
            stats: null,
            sources: null,
            toolCalls: null,
            answerSource: state.answerSource,
            answerSourceLabel: null,
            choices: null,
            earlierConversations: null,
            notes: null,
            check: null,
            rating: null,
            state: "streaming",
          },
        ],
      };
    case "source":
      return {
        ...state,
        answerSource: event.source,
        messages: updateStreaming(state.messages, (m) => ({ ...m, answerSource: event.source, answerSourceLabel: event.label })),
      };
    case "sources":
      return { ...state, messages: updateStreaming(state.messages, (m) => ({ ...m, sources: event.sources })) };
    case "conversations":
      return { ...state, messages: updateStreaming(state.messages, (m) => ({ ...m, earlierConversations: event.conversations })) };
    case "notes":
      return { ...state, messages: updateStreaming(state.messages, (m) => ({ ...m, notes: event.notes })) };
    case "toolCall":
      return {
        ...state,
        messages: updateStreaming(state.messages, (m) => ({ ...m, toolCalls: [...(m.toolCalls ?? []), event.toolCall] })),
      };
    case "delta":
      return { ...state, messages: updateStreaming(state.messages, (m) => ({ ...m, content: m.content + event.text })) };
    case "done":
      return { ...state, phase: "idle", answerSource: null, messages: updateStreaming(state.messages, () => fromSaved(event.message)) };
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
  return { ...state, phase: "idle", answerSource: null, error, messages };
}

/** Whether the choices of a message can be chosen: only right after they were asked, as the API understands a letter only then. */
export function canChoose(messages: ChatMessage[], message: ChatMessage, phase: ChatPhase): boolean {
  return phase === "idle" && message.choices !== null && messages.at(-1) === message;
}

function isSending(state: ChatState): boolean {
  return state.phase === "waiting" || state.phase === "streaming";
}

/** A message as the API has it, to be shown. */
export function fromSaved(message: MessageDto): ChatMessage {
  return {
    key: message.id,
    role: message.role,
    content: message.content,
    model: message.model,
    stats: message.stats,
    sources: message.sources ?? null,
    toolCalls: message.toolCalls ?? null,
    answerSource: message.answerSource ?? null,
    answerSourceLabel: message.answerSourceLabel ?? null,
    choices: message.choices ?? null,
    earlierConversations: message.earlierConversations ?? null,
    notes: message.notes ?? null,
    check: message.check ?? null,
    rating: message.rating ?? null,
    state: "saved",
  };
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
