import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { ApiError, createChatApi } from "./chat-api.ts";
import type { ChatStreamEvent } from "./api-types.ts";

const BaseUrl = "http://api.test";

interface Call {
  url: string;
  method: string;
  body: string | null;
  contentType: string | null;
}

function fakeFetch(respond: () => Response | Promise<Response>) {
  const calls: Call[] = [];
  const fetchImpl: typeof fetch = async (input, init) => {
    const headers = new Headers(init?.headers);
    calls.push({
      url: String(input),
      method: init?.method ?? "GET",
      body: typeof init?.body === "string" ? init.body : null,
      contentType: headers.get("Content-Type"),
    });
    return respond();
  };
  return { calls, fetchImpl };
}

function json(body: unknown, status = 200, contentType = "application/json") {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": contentType } });
}

/** A text/event-stream body delivered in the given byte-level pieces. */
function eventStream(text: string, cuts: number[] = []) {
  const bytes = new TextEncoder().encode(text);
  const bounds = [0, ...cuts, bytes.length];
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      for (let i = 0; i < bounds.length - 1; i++) {
        controller.enqueue(bytes.slice(bounds[i], bounds[i + 1]));
      }
      controller.close();
    },
  });
  return new Response(stream, { status: 200, headers: { "Content-Type": "text/event-stream" } });
}

const doneMessage = {
  id: "m2",
  role: "assistant",
  content: "Halo Budi 👋",
  model: "llama3.2:3b",
  createdAt: "2026-12-17T01:00:00Z",
  stats: { promptTokens: 86, completionTokens: 4, durationSeconds: 0.2, tokensPerSecond: 20 },
};

const fullStream =
  'event: conversation\ndata: {"conversationId":"c1","title":"Halo","userMessageId":"m1","model":"llama3.2:3b"}\n\n' +
  'event: delta\ndata: {"text":"Halo "}\n\n' +
  'event: delta\ndata: {"text":"Budi 👋"}\n\n' +
  `event: done\ndata: ${JSON.stringify(doneMessage)}\n\n`;

describe("createChatApi reads", () => {
  it("gets the models", async () => {
    const { calls, fetchImpl } = fakeFetch(() => json({ defaultModel: "a", allowedModels: ["a", "b"] }));

    const models = await createChatApi(BaseUrl, fetchImpl).getModels();

    assert.deepEqual(models, { defaultModel: "a", allowedModels: ["a", "b"] });
    assert.equal(calls[0].url, "http://api.test/api/models");
  });

  it("gets the answer sources", async () => {
    const sources = [{ id: "chat", label: "Biasa", about: "Jawaban dari model saja, tanpa data tambahan.", system: null }];
    const { calls, fetchImpl } = fakeFetch(() => json(sources));

    assert.deepEqual(await createChatApi(BaseUrl, fetchImpl).getSources(), sources);
    assert.equal(calls[0].url, "http://api.test/api/sources");
  });

  it("lists the conversations", async () => {
    const { calls, fetchImpl } = fakeFetch(() => json([]));

    await createChatApi(BaseUrl, fetchImpl).listConversations();

    assert.equal(calls[0].url, "http://api.test/api/conversations");
  });

  it("gets one conversation, escaping the id", async () => {
    const { calls, fetchImpl } = fakeFetch(() => json({ id: "a/b", messages: [] }));

    await createChatApi(BaseUrl, fetchImpl).getConversation("a/b");

    assert.equal(calls[0].url, "http://api.test/api/conversations/a%2Fb");
  });

  it("deletes a conversation", async () => {
    const { calls, fetchImpl } = fakeFetch(() => new Response(null, { status: 204 }));

    await createChatApi(BaseUrl, fetchImpl).deleteConversation("c1");

    assert.equal(calls[0].method, "DELETE");
    assert.equal(calls[0].url, "http://api.test/api/conversations/c1");
  });

  it("reads the health status, also when it is unhealthy (503)", async () => {
    const { calls, fetchImpl } = fakeFetch(() => new Response("Unhealthy", { status: 503 }));

    const health = await createChatApi(BaseUrl, fetchImpl).getHealth();

    assert.equal(health, "Unhealthy");
    assert.equal(calls[0].url, "http://api.test/health");
  });

  it("lists the connected systems", async () => {
    const systems = [{ id: "kasir", label: "Kasir", type: "mcp", connected: false, tools: [] }];
    const { calls, fetchImpl } = fakeFetch(() => Response.json(systems));

    assert.deepEqual(await createChatApi(BaseUrl, fetchImpl).listConnectors(), systems);
    assert.equal(calls[0].url, "http://api.test/api/connectors");
  });
});

describe("createChatApi replies", () => {
  const rating = { verdict: "wrong", reason: "other", correction: "14 hari.", ratedAt: "2026-12-31T02:00:00Z" } as const;

  it("saves a rating and gives it back as it was saved", async () => {
    const { calls, fetchImpl } = fakeFetch(() => json(rating));

    const saved = await createChatApi(BaseUrl, fetchImpl).rateReply("c1", "m2", { verdict: "wrong", reason: "other", correction: "14 hari." });

    assert.deepEqual(saved, rating);
    assert.deepEqual(calls, [
      {
        url: "http://api.test/api/conversations/c1/messages/m2/rating",
        method: "PUT",
        body: '{"verdict":"wrong","reason":"other","correction":"14 hari."}',
        contentType: "application/json",
      },
    ]);
  });

  it("looks up the rows of a reply again", async () => {
    const latest = { fetchedAt: "2027-01-02T03:00:00Z", tables: [] };
    const { calls, fetchImpl } = fakeFetch(() => json(latest));

    assert.deepEqual(await createChatApi(BaseUrl, fetchImpl).getLatestTables("c1", "m2"), latest);
    assert.equal(calls[0].url, "http://api.test/api/conversations/c1/messages/m2/tables");
  });

  it("takes a rating back", async () => {
    const { calls, fetchImpl } = fakeFetch(() => new Response(null, { status: 204 }));

    await createChatApi(BaseUrl, fetchImpl).takeBackRating("c1", "m2");

    assert.deepEqual(calls.map(({ method, url }) => [method, url]), [["DELETE", "http://api.test/api/conversations/c1/messages/m2/rating"]]);
  });
});

describe("createChatApi errors", () => {
  it("turns problem details into an ApiError with status, code and detail", async () => {
    const problem = { status: 503, title: "The AI model is not available", detail: "Ollama is down", code: "Unavailable" };
    const { fetchImpl } = fakeFetch(() => json(problem, 503, "application/problem+json"));

    const error = await createChatApi(BaseUrl, fetchImpl).getModels().catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.status, 503);
    assert.equal(error.code, "Unavailable");
    assert.equal(error.detail, "Ollama is down");
    assert.equal(error.message, "The AI model is not available");
  });

  it("keeps the field errors of a validation problem", async () => {
    const problem = { status: 400, title: "One or more validation errors occurred.", errors: { model: ["Model 'x' is not allowed."] } };
    const { fetchImpl } = fakeFetch(() => json(problem, 400, "application/problem+json"));

    const error = await createChatApi(BaseUrl, fetchImpl).listConversations().catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.deepEqual(error.fieldErrors, { model: ["Model 'x' is not allowed."] });
  });

  it("still gives an ApiError when the error body is not JSON", async () => {
    const { fetchImpl } = fakeFetch(() => new Response("oops", { status: 500 }));

    const error = await createChatApi(BaseUrl, fetchImpl).getModels().catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.status, 500);
    assert.equal(error.code, null);
  });

  it("reports an unreachable API as status 0", async () => {
    const fetchImpl: typeof fetch = async () => {
      throw new TypeError("Failed to fetch");
    };

    const error = await createChatApi(BaseUrl, fetchImpl).getHealth().catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.status, 0);
  });

  it("lets a cancellation through unchanged", async () => {
    const abort = new DOMException("The operation was aborted.", "AbortError");
    const fetchImpl: typeof fetch = async () => {
      throw abort;
    };

    const error = await createChatApi(BaseUrl, fetchImpl).getModels().catch((e: unknown) => e);

    assert.equal(error, abort);
  });
});

describe("createChatApi sendMessage with documents or attendance", () => {
  const source = { number: 1, documentId: "d1", fileName: "cuti.pdf", pageNumber: 3, chunkIndex: 0, text: "12 hari cuti.", score: 0.71 };
  const toolCall = { name: "cari_absensi", arguments: { karyawan: "K-001", dari: "2026-12-02" }, succeeded: true, recordCount: 1 };

  it("hands out the answer source, the passages and each tool call before the reply text", async () => {
    const stream =
      'event: conversation\ndata: {"conversationId":"c1","title":"Cuti","userMessageId":"m1","model":"llama3.1:8b"}\n\n' +
      'event: source\ndata: {"source":"documents","chosenBy":"picker","label":null}\n\n' +
      `event: sources\ndata: ${JSON.stringify({ sources: [source] })}\n\n` +
      `event: toolCall\ndata: ${JSON.stringify(toolCall)}\n\n` +
      'event: delta\ndata: {"text":"12 hari [1]."}\n\n' +
      `event: done\ndata: ${JSON.stringify({ ...doneMessage, sources: [source], toolCalls: [toolCall] })}\n\n`;
    const { fetchImpl } = fakeFetch(() => eventStream(stream));
    const events: ChatStreamEvent[] = [];

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "Cuti?" }, (event) => events.push(event));

    assert.deepEqual(
      events.map((event) => event.type),
      ["conversation", "source", "sources", "toolCall", "delta", "done"],
    );
    assert.deepEqual(events[1], { type: "source", source: "documents", chosenBy: "picker", label: null });
    assert.deepEqual(events[2], { type: "sources", sources: [source] });
    assert.deepEqual(events[3], { type: "toolCall", toolCall });
  });

  it("hands out the earlier conversations a reply refers to", async () => {
    const earlier = { number: 1, conversationId: "c9", title: "PC untuk AI", at: "2027-01-03T12:00:00Z" };
    const { fetchImpl } = fakeFetch(() =>
      eventStream(
        `event: conversations\ndata: ${JSON.stringify({ conversations: [earlier] })}\n\n` + `event: done\ndata: ${JSON.stringify(doneMessage)}\n\n`,
      ),
    );
    const events: ChatStreamEvent[] = [];

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "dulu kita bahas PC apa?" }, (event) => events.push(event));

    assert.deepEqual(events[0], { type: "conversations", conversations: [earlier] });
  });

  it("hands out what a reply has to do with notes", async () => {
    const notes = { read: [], saved: "n2", mayReplace: "n1" };
    const { fetchImpl } = fakeFetch(() =>
      eventStream(`event: notes\ndata: ${JSON.stringify(notes)}\n\n` + `event: done\ndata: ${JSON.stringify(doneMessage)}\n\n`),
    );
    const events: ChatStreamEvent[] = [];

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "ingat ini: aku di Gudang" }, (event) => events.push(event));

    assert.deepEqual(events[0], { type: "notes", notes });
  });

  it("hands out the label the API sends for a connector's answer source", async () => {
    const stream =
      'event: conversation\ndata: {"conversationId":"c1","title":"Stok","userMessageId":"m1","model":"llama3.1:8b"}\n\n' +
      'event: source\ndata: {"source":"gudang","chosenBy":"picker","label":"Gudang"}\n\n' +
      `event: done\ndata: ${JSON.stringify({ ...doneMessage, answerSource: "gudang", answerSourceLabel: "Gudang" })}\n\n`;
    const { fetchImpl } = fakeFetch(() => eventStream(stream));
    const events: ChatStreamEvent[] = [];

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "Stok kardus?" }, (event) => events.push(event));

    assert.deepEqual(events[1], { type: "source", source: "gudang", chosenBy: "picker", label: "Gudang" });
  });

  it("sends an answer source only when one is named, so the model chooses otherwise", async () => {
    const { calls, fetchImpl } = fakeFetch(() => eventStream(fullStream));

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "Absensi K-001?" }, () => {});
    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "Absensi K-001?", source: "attendance" }, () => {});

    assert.deepEqual(JSON.parse(calls[0].body!), { message: "Absensi K-001?" });
    assert.deepEqual(JSON.parse(calls[1].body!), { message: "Absensi K-001?", source: "attendance" });
  });
});

describe("createChatApi sendMessage", () => {
  it("posts the message as JSON", async () => {
    const { calls, fetchImpl } = fakeFetch(() => eventStream(fullStream));

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "Halo", model: "llama3.2:3b" }, () => {});

    assert.equal(calls[0].method, "POST");
    assert.equal(calls[0].url, "http://api.test/api/chat");
    assert.equal(calls[0].contentType, "application/json");
    assert.deepEqual(JSON.parse(calls[0].body ?? ""), { message: "Halo", model: "llama3.2:3b" });
  });

  it("hands out the stream events in order, however the bytes are split", async () => {
    // Cuts fall mid-line and inside the 4-byte emoji, as real network chunks can.
    const emojiStart = new TextEncoder().encode(fullStream.slice(0, fullStream.indexOf("👋"))).length;
    const { fetchImpl } = fakeFetch(() => eventStream(fullStream, [7, 60, 61, emojiStart + 2, emojiStart + 3]));
    const events: ChatStreamEvent[] = [];

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "Halo" }, (event) => events.push(event));

    assert.deepEqual(events, [
      { type: "conversation", conversationId: "c1", title: "Halo", userMessageId: "m1", model: "llama3.2:3b" },
      { type: "delta", text: "Halo " },
      { type: "delta", text: "Budi 👋" },
      { type: "done", message: doneMessage },
    ]);
  });

  it("hands out an error event and ignores unknown events", async () => {
    const text =
      'event: conversation\ndata: {"conversationId":"c1","title":"t","userMessageId":"m1","model":"m"}\n\n' +
      'event: ping\ndata: {}\n\n' +
      'event: error\ndata: {"code":"Failed","message":"model crashed"}\n\n';
    const { fetchImpl } = fakeFetch(() => eventStream(text));
    const events: ChatStreamEvent[] = [];

    await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "x" }, (event) => events.push(event));

    assert.deepEqual(events.map((event) => event.type), ["conversation", "error"]);
    assert.deepEqual(events[1], { type: "error", code: "Failed", message: "model crashed" });
  });

  it("throws the problem when the reply cannot start", async () => {
    const problem = { status: 503, title: "The AI model is not available", code: "ModelNotFound" };
    const { fetchImpl } = fakeFetch(() => json(problem, 503, "application/problem+json"));
    const events: ChatStreamEvent[] = [];

    const error = await createChatApi(BaseUrl, fetchImpl)
      .sendMessage({ message: "x" }, (event) => events.push(event))
      .catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.code, "ModelNotFound");
    assert.deepEqual(events, []);
  });

  it("throws when the stream stops before the reply is done", async () => {
    const text = 'event: conversation\ndata: {"conversationId":"c1","title":"t","userMessageId":"m1","model":"m"}\n\nevent: delta\ndata: {"text":"Hal"}\n\n';
    const { fetchImpl } = fakeFetch(() => eventStream(text));

    const error = await createChatApi(BaseUrl, fetchImpl).sendMessage({ message: "x" }, () => {}).catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.code, "StreamEnded");
  });
});
