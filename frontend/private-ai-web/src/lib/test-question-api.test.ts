import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { ApiError } from "./http.ts";
import { createTestQuestionApi } from "./test-question-api.ts";

function fakeFetch(respond: () => Response) {
  const calls: { url: string; method: string; body: unknown }[] = [];
  const fetchImpl: typeof fetch = async (input, init) => {
    calls.push({ url: String(input), method: init?.method ?? "GET", body: init?.body ? JSON.parse(String(init.body)) : null });
    return respond();
  };
  return { calls, api: createTestQuestionApi("http://api.test", fetchImpl) };
}

describe("createTestQuestionApi", () => {
  it("lists as many as the API gives at once", async () => {
    const { calls, api } = fakeFetch(() => Response.json([]));

    assert.deepEqual(await api.list(), []);

    assert.deepEqual(calls, [{ url: "http://api.test/api/test-questions?limit=200", method: "GET", body: null }]);
  });

  it("sends a new question", async () => {
    const { calls, api } = fakeFetch(() => Response.json({ id: "t1" }, { status: 201 }));
    const request = { questionId: "q1", question: "Cuti?", before: null, source: "documents", mustBeNotFound: false, mustSay: ["14 hari"], mustNotSay: [] };

    await api.create(request);

    assert.deepEqual(calls, [{ url: "http://api.test/api/test-questions", method: "POST", body: request }]);
  });

  it("deletes one, and passes on that it is gone already", async () => {
    const { calls, api } = fakeFetch(() => Response.json({ code: "TestQuestionNotFound" }, { status: 404 }));

    const error = await api.remove("t1").catch((e: unknown) => e);

    assert.deepEqual([calls[0].url, calls[0].method], ["http://api.test/api/test-questions/t1", "DELETE"]);
    assert.ok(error instanceof ApiError);
    assert.equal(error.code, "TestQuestionNotFound");
  });
});
