import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { chatReducer, initialChatState, type ChatState } from "./chat-state.ts";
import { turnsOf, type Turn } from "./turn.ts";

const at = "2027-01-01T08:00:00Z";
const plain = {
  model: null, stats: null, sources: null, toolCalls: null, answerSource: null, answerSourceLabel: null, choices: null, check: null, rating: null, earlierConversations: null, notes: null,
} as const;

/** A conversation of this many messages, with a reply being written below it. */
function writing(count: number): ChatState {
  const messages = Array.from({ length: count }, (_, index) => ({
    ...plain, id: `m${index}`, role: index % 2 === 0 ? ("user" as const) : ("assistant" as const), content: `pesan ${index}`, createdAt: at,
  }));
  return [
    { type: "loadStarted", conversationId: "c1" } as const,
    { type: "loaded", conversation: { id: "c1", title: "Panjang", createdAt: at, updatedAt: at, messages } } as const,
    { type: "submitted", text: "lanjut", key: "k1" } as const,
    { type: "streamEvent", event: { type: "conversation", conversationId: "c1", title: "Panjang", userMessageId: "u1", model: "llama3.1:8b" } } as const,
    { type: "streamEvent", event: { type: "delta", text: "Halo" } } as const,
  ].reduce(chatReducer, initialChatState);
}

/** What React.memo does: a turn is only drawn again when something it is given is another thing than before. */
const drawnAgain = (before: Turn[], after: Turn[]) =>
  after.filter((turn, index) => (Object.keys(turn) as (keyof Turn)[]).some((key) => !Object.is(turn[key], before[index]?.[key]))).map((turn) => turn.message.key);

describe("turnsOf", () => {
  it("leaves every turn as it is but the one being written", () => {
    const state = writing(100);
    const next = chatReducer(state, { type: "streamEvent", event: { type: "delta", text: " Budi" } });

    assert.equal(next.messages.length, 102);
    assert.deepEqual(drawnAgain(turnsOf(state.messages, state.phase), turnsOf(next.messages, next.phase)), [next.messages[101].key]);
  });

  it("gives a reply the question before it", () => {
    const turns = turnsOf(writing(4).messages, "streaming");

    assert.deepEqual(turns.map((turn) => turn.question), [null, "pesan 0", null, "pesan 2", null, "lanjut"]);
  });

  it("lets only the last reply be answered with a choice, and not while another is written", () => {
    const choices = [{ letter: "A", question: "Yang mana?" }];
    const messages = writing(4).messages.slice(0, 4).map((message) => (message.role === "assistant" ? { ...message, choices } : message));

    assert.deepEqual(turnsOf(messages, "idle").map((turn) => turn.canChoose), [false, false, false, true]);
    assert.deepEqual(turnsOf(messages, "streaming").map((turn) => turn.canChoose), [false, false, false, false]);
  });
});
