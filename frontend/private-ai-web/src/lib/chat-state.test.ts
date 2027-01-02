import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { canChoose, chatReducer, initialChatState, type ChatAction, type ChatState } from "./chat-state.ts";
import { ApiError } from "./chat-api.ts";
import type { ConversationDto, MessageDto, MessageRatingDto } from "./api-types.ts";

const stats = { promptTokens: 86, completionTokens: 4, durationSeconds: 0.2, tokensPerSecond: 20 };

/** What the API sends for a message with nothing to it. */
const plain = {
  sources: null,
  toolCalls: null,
  answerSource: null,
  answerSourceLabel: null,
  choices: null,
  check: null,
  rating: null,
  earlierConversations: null,
  notes: null,
} as const;

const savedReply: MessageDto = {
  ...plain,
  id: "m2",
  role: "assistant",
  content: "Halo Budi!",
  model: "llama3.2:3b",
  createdAt: "2026-12-17T01:00:00Z",
  stats,
};

const opened: ChatAction = {
  type: "streamEvent",
  event: { type: "conversation", conversationId: "c1", title: "Halo", userMessageId: "m1", model: "llama3.2:3b" },
};

function run(...actions: ChatAction[]): ChatState {
  return actions.reduce(chatReducer, initialChatState);
}

const submitted: ChatAction = { type: "submitted", text: "Halo", key: "tmp-1" };

function chosen(source: string, label: string | null = null): ChatAction {
  return { type: "streamEvent", event: { type: "source", source, chosenBy: "picker", label } };
}

describe("chatReducer while sending", () => {
  it("shows the question right away and waits for the model", () => {
    const state = run({ type: "errorDismissed" }, submitted);

    assert.equal(state.phase, "waiting");
    assert.deepEqual(state.messages, [
      { key: "tmp-1", role: "user", content: "Halo", model: null, stats: null, sources: null, toolCalls: null, answerSource: null, answerSourceLabel: null, choices: null, earlierConversations: null, notes: null, check: null, rating: null, state: "sending" },
    ]);
  });

  it("clears the previous error when a new question is sent", () => {
    const state = run(submitted, { type: "sendFailed", error: new Error("x") }, { ...submitted, key: "tmp-2" });

    assert.equal(state.error, null);
  });

  it("when the stream opens, learns the conversation, saves the question and starts an empty reply", () => {
    const state = run(submitted, opened);

    assert.equal(state.phase, "streaming");
    assert.equal(state.conversationId, "c1");
    assert.equal(state.title, "Halo");
    assert.deepEqual(state.messages[0], {
      key: "m1", role: "user", content: "Halo", model: null, stats: null, sources: null, toolCalls: null, answerSource: null, answerSourceLabel: null, choices: null, earlierConversations: null, notes: null, check: null, rating: null, state: "saved",
    });
    assert.equal(state.messages[1].role, "assistant");
    assert.equal(state.messages[1].content, "");
    assert.equal(state.messages[1].model, "llama3.2:3b");
    assert.equal(state.messages[1].state, "streaming");
  });

  it("adds each piece of text to the reply in order", () => {
    const state = run(
      submitted,
      opened,
      { type: "streamEvent", event: { type: "delta", text: "Halo " } },
      { type: "streamEvent", event: { type: "delta", text: "Budi" } },
    );

    assert.equal(state.messages[1].content, "Halo Budi");
  });

  it("replaces the streamed reply with the saved one when done", () => {
    const state = run(
      submitted,
      opened,
      { type: "streamEvent", event: { type: "delta", text: "Halo" } },
      { type: "streamEvent", event: { type: "done", message: savedReply } },
    );

    assert.equal(state.phase, "idle");
    assert.deepEqual(state.messages[1], {
      key: "m2", role: "assistant", content: "Halo Budi!", model: "llama3.2:3b", stats, sources: null, toolCalls: null, answerSource: null, answerSourceLabel: null, choices: null, earlierConversations: null, notes: null, check: null, rating: null, state: "saved",
    });
  });
});

describe("chatReducer with a checked reply", () => {
  it("keeps what to look at once the reply is saved", () => {
    const check = { numbers: ["14"], citations: [3] };
    const state = run(submitted, opened, { type: "streamEvent", event: { type: "done", message: { ...savedReply, check } } });

    assert.deepEqual(state.messages[1].check, check);
  });
});

describe("chatReducer with documents or attendance", () => {
  const source = { number: 1, documentId: "d1", fileName: "cuti.pdf", pageNumber: 3, chunkIndex: 0, text: "12 hari cuti.", score: 0.71, version: 1, uploadedAt: null };
  const budi = { name: "cari_absensi", arguments: { karyawan: "K-001", dari: "2026-12-02" }, succeeded: true, recordCount: 1, chart: null, description: "Absensi K-001: 1 catatan", from: "2026-12-02", to: "2026-12-02", keyNumber: null, table: null, canFetchRows: false };
  const siti = { name: "ringkasan_absensi", arguments: { karyawan: "Siti", dari: "2026-12-01" }, succeeded: false, recordCount: 0, chart: null, description: "Absensi Siti: gagal diambil", from: null, to: null, keyNumber: null, table: null, canFetchRows: false };

  it("waits without an answer source until the API says which one the model chose", () => {
    const state = run(submitted);

    assert.equal(state.answerSource, null);
  });

  it("shows the answer source the API chose on the reply being written", () => {
    const state = run(submitted, opened, chosen("attendance"));

    assert.equal(state.answerSource, "attendance");
    assert.equal(state.messages[1].answerSource, "attendance");
  });

  it("shows a connector's label on the reply being written, and keeps the saved one when it is done", () => {
    const writing = run(submitted, opened, chosen("gudang", "Gudang"));
    const done = run(submitted, opened, chosen("gudang", "Gudang"), {
      type: "streamEvent",
      event: { type: "done", message: { ...savedReply, answerSource: "gudang", answerSourceLabel: "Gudang" } },
    });

    assert.deepEqual([writing.messages[1].answerSource, writing.messages[1].answerSourceLabel], ["gudang", "Gudang"]);
    assert.deepEqual([done.messages[1].answerSource, done.messages[1].answerSourceLabel], ["gudang", "Gudang"]);
  });

  it("attaches the passages found to the reply being written", () => {
    const state = run(submitted, opened, { type: "streamEvent", event: { type: "sources", sources: [source] } });

    assert.deepEqual(state.messages[1].sources, [source]);
  });

  it("attaches the earlier conversations found to the reply being written, and keeps the saved ones when it is done", () => {
    const earlier = { number: 1, conversationId: "c9", title: "PC untuk AI", at: "2027-01-03T12:00:00Z" };
    const writing = run(submitted, opened, { type: "streamEvent", event: { type: "conversations", conversations: [earlier] } });
    const done = run(submitted, opened, {
      type: "streamEvent",
      event: { type: "done", message: { ...savedReply, earlierConversations: [earlier] } },
    });

    assert.deepEqual(writing.messages[1].earlierConversations, [earlier]);
    assert.deepEqual(done.messages[1].earlierConversations, [earlier]);
  });

  it("keeps what a reply has to do with notes, while it is written and when it is done", () => {
    const notes = { read: ["n1"], saved: null, mayReplace: null, listed: null };
    const writing = run(submitted, opened, { type: "streamEvent", event: { type: "notes", notes } });
    const done = run(submitted, opened, { type: "streamEvent", event: { type: "done", message: { ...savedReply, notes } } });

    assert.deepEqual(writing.messages[1].notes, notes);
    assert.deepEqual(done.messages[1].notes, notes);
  });

  it("adds each HR lookup to the reply as it is reported", () => {
    const state = run(
      submitted,
      opened,
      { type: "streamEvent", event: { type: "toolCall", toolCall: budi } },
      { type: "streamEvent", event: { type: "toolCall", toolCall: siti } },
    );

    assert.deepEqual(state.messages[1].toolCalls, [budi, siti]);
  });

  it("keeps the saved sources, lookups and answer source when the reply is done, and forgets the waiting source", () => {
    const state = run(
      submitted,
      opened,
      chosen("attendance"),
      {
        type: "streamEvent",
        event: { type: "done", message: { ...savedReply, sources: [source], toolCalls: [budi], answerSource: "attendance" } },
      },
    );

    assert.deepEqual(state.messages[1].sources, [source]);
    assert.deepEqual(state.messages[1].toolCalls, [budi]);
    assert.equal(state.messages[1].answerSource, "attendance");
    assert.equal(state.answerSource, null);
  });

  it("reads sources and lookups of saved messages, treating missing ones as none", () => {
    const conversation: ConversationDto = {
      id: "c1",
      title: "Absensi",
      createdAt: "2026-12-17T01:00:00Z",
      updatedAt: "2026-12-17T01:00:00Z",
      messages: [savedReply, { ...savedReply, id: "m3", toolCalls: [budi], sources: null }],
    };

    const state = run({ type: "loadStarted", conversationId: "c1" }, { type: "loaded", conversation });

    assert.deepEqual([state.messages[0].sources, state.messages[0].toolCalls], [null, null]);
    assert.deepEqual(state.messages[1].toolCalls, [budi]);
  });
});

describe("chatReducer when a reply fails or is stopped", () => {
  it("keeps the partial text of a reply that failed mid-stream and remembers why", () => {
    const state = run(
      submitted,
      opened,
      { type: "streamEvent", event: { type: "delta", text: "Hal" } },
      { type: "streamEvent", event: { type: "error", code: "Failed", message: "model crashed" } },
    );

    assert.equal(state.phase, "idle");
    assert.equal(state.messages[1].content, "Hal");
    assert.equal(state.messages[1].state, "interrupted");
    assert.ok(state.error instanceof ApiError);
    assert.equal(state.error.code, "Failed");
  });

  it("marks the question unanswered when the reply could not start", () => {
    const failure = new ApiError(503, "The AI model is not available", "Unavailable");

    const state = run(submitted, { type: "sendFailed", error: failure });

    assert.equal(state.phase, "idle");
    assert.equal(state.messages[0].state, "unanswered");
    assert.equal(state.error, failure);
  });

  it("marks the reply interrupted when the connection fails mid-stream", () => {
    const state = run(submitted, opened, { type: "sendFailed", error: new Error("lost") });

    assert.equal(state.messages[1].state, "interrupted");
  });

  it("keeps a stopped reply's text, marked stopped, without an error", () => {
    const state = run(submitted, opened, { type: "streamEvent", event: { type: "delta", text: "Hal" } }, { type: "stopped" });

    assert.equal(state.phase, "idle");
    assert.equal(state.messages[1].state, "stopped");
    assert.equal(state.messages[1].content, "Hal");
    assert.equal(state.error, null);
  });

  const unfinished: [string, ChatAction][] = [
    ["was stopped", { type: "stopped" }],
    ["lost its connection", { type: "sendFailed", error: new Error("lost") }],
    ["broke off", { type: "streamEvent", event: { type: "error", code: "Failed", message: "model crashed" } }],
  ];
  for (const [what, end] of unfinished) {
    it(`gives the next reply a key of its own after one that ${what}`, () => {
      const state = run(submitted, opened, end, { ...submitted, key: "tmp-2" }, {
        type: "streamEvent",
        event: { type: "conversation", conversationId: "c1", title: "Halo", userMessageId: "m3", model: "llama3.2:3b" },
      });

      const keys = state.messages.map((message) => message.key);
      assert.equal(keys.length, 4);
      assert.equal(new Set(keys).size, 4, `two messages share a key: ${keys.join(", ")}`);
    });
  }

  it("marks the question unanswered when stopped before the first word", () => {
    const state = run(submitted, { type: "stopped" });

    assert.equal(state.messages[0].state, "unanswered");
  });

  it("ignores stream events once nothing is being sent", () => {
    const state = run(submitted, opened, { type: "newChat" }, { type: "streamEvent", event: { type: "delta", text: "late" } });

    assert.deepEqual(state, initialChatState);
  });
});

describe("chatReducer when opening a conversation", () => {
  const conversation: ConversationDto = {
    id: "c1",
    title: "Halo",
    createdAt: "2026-12-17T01:00:00Z",
    updatedAt: "2026-12-17T01:00:00Z",
    messages: [
      { ...plain, id: "m1", role: "user", content: "Halo", model: null, createdAt: "2026-12-17T01:00:00Z", stats: null },
      savedReply,
    ],
  };

  it("shows a loading conversation without the previous messages", () => {
    const state = run(submitted, opened, { type: "loadStarted", conversationId: "c9" });

    assert.equal(state.phase, "loading");
    assert.equal(state.conversationId, "c9");
    assert.deepEqual(state.messages, []);
  });

  it("shows the loaded messages as saved", () => {
    const state = run({ type: "loadStarted", conversationId: "c1" }, { type: "loaded", conversation });

    assert.equal(state.phase, "idle");
    assert.equal(state.title, "Halo");
    assert.deepEqual(state.messages.map((m) => [m.key, m.role, m.state]), [
      ["m1", "user", "saved"],
      ["m2", "assistant", "saved"],
    ]);
    assert.deepEqual(state.messages[1].stats, stats);
  });

  it("ignores a conversation that arrives after the user opened another one", () => {
    const state = run(
      { type: "loadStarted", conversationId: "c1" },
      { type: "loadStarted", conversationId: "c2" },
      { type: "loaded", conversation },
    );

    assert.equal(state.conversationId, "c2");
    assert.equal(state.phase, "loading");
  });

  it("goes back to a new chat, with the error, when loading fails", () => {
    const failure = new ApiError(404, "Conversation not found");

    const state = run({ type: "loadStarted", conversationId: "c1" }, { type: "loadFailed", error: failure });

    assert.deepEqual(state, { ...initialChatState, error: failure });
  });

  it("starts a new chat from scratch", () => {
    const state = run({ type: "loadStarted", conversationId: "c1" }, { type: "loaded", conversation }, { type: "newChat" });

    assert.deepEqual(state, initialChatState);
  });
});

describe("chatReducer for other failures", () => {
  it("shows an error from elsewhere, such as a failed delete, without touching the chat", () => {
    const before = run(submitted, opened);
    const failure = new ApiError(500, "HTTP 500");

    const state = chatReducer(before, { type: "failed", error: failure });

    assert.deepEqual(state, { ...before, error: failure });
  });
});

describe("chatReducer with a rated reply", () => {
  const rating: MessageRatingDto = { verdict: "wrong", reason: "wrongData", correction: null, ratedAt: "2026-12-31T02:00:00Z" };
  const answered = [submitted, opened, { type: "streamEvent", event: { type: "done", message: savedReply } }] satisfies ChatAction[];

  it("keeps the rating with its reply, and forgets it when it is taken back", () => {
    const rated = run(...answered, { type: "rated", messageId: "m2", rating });

    assert.deepEqual(rated.messages.map((message) => message.rating), [null, rating]);
    assert.equal(chatReducer(rated, { type: "rated", messageId: "m2", rating: null }).messages[1].rating, null);
  });

  it("ignores a rating that was saved after another conversation was opened", () => {
    const state = run(...answered, { type: "newChat" }, submitted, { type: "rated", messageId: "m2", rating });

    assert.deepEqual(state.messages.map((message) => message.rating), [null]);
  });

  it("shows the rating of a conversation that is opened again", () => {
    const conversation = { id: "c1", title: "Halo", createdAt: "", updatedAt: "", messages: [{ ...savedReply, rating }] };
    const state = run({ type: "loadStarted", conversationId: "c1" }, { type: "loaded", conversation });

    assert.deepEqual(state.messages[0].rating, rating);
  });
});

describe("choices of a reply", () => {
  const choices = [
    { letter: "A", question: "Siapa yang sakit di Produksi minggu lalu?" },
    { letter: "B", question: "Siapa yang sakit minggu lalu, dari semua karyawan?" },
  ];
  const asked: ChatAction = { type: "streamEvent", event: { type: "done", message: { ...savedReply, choices } } };

  it("are kept with the saved reply, and can be chosen", () => {
    const state = run(submitted, opened, asked);

    assert.deepEqual(state.messages[1].choices, choices);
    assert.equal(canChoose(state.messages, state.messages[1], state.phase), true);
    assert.equal(canChoose(state.messages, state.messages[0], state.phase), false);
  });

  it("can no longer be chosen once the user has sent something else", () => {
    const state = run(submitted, opened, asked, { ...submitted, key: "tmp-2" });

    assert.equal(canChoose(state.messages, state.messages[1], state.phase), false);
  });

  it("are not there for an answer", () => {
    const state = run(submitted, opened, { type: "streamEvent", event: { type: "done", message: savedReply } });

    assert.equal(state.messages[1].choices, null);
    assert.equal(canChoose(state.messages, state.messages[1], state.phase), false);
  });
});
