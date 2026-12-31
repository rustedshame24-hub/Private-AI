import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { createReviewApi } from "./review-api.ts";
import { ApiError } from "./http.ts";

function fakeFetch(respond: () => Response) {
  const calls: { url: string; method: string; body: unknown }[] = [];
  const fetchImpl: typeof fetch = async (input, init) => {
    calls.push({ url: String(input), method: init?.method ?? "GET", body: init?.body ?? null });
    return respond();
  };
  return { calls, api: createReviewApi("http://api.test", fetchImpl) };
}

const list = { items: [], checkMarks: { marked: 0, ratedRight: 0, ratedWrong: 0 } };

describe("createReviewApi", () => {
  it("lists all answers to look at, or those with one reason", async () => {
    const { calls, api } = fakeFetch(() => Response.json(list));

    assert.deepEqual(await api.list(null), list);
    await api.list("needsCheck");

    assert.deepEqual(calls.map(({ url }) => url), ["http://api.test/api/reviews", "http://api.test/api/reviews?reason=needsCheck"]);
  });

  it("sends a decision", async () => {
    const { calls, api } = fakeFetch(() => new Response(null, { status: 204 }));

    await api.decide("q1", "ignored");

    assert.deepEqual(calls, [{ url: "http://api.test/api/reviews/q1/decision", method: "PUT", body: '{"decision":"ignored"}' }]);
  });

  it("passes on why there is nothing to look at", async () => {
    const { api } = fakeFetch(() => Response.json({ title: "Nothing to review", code: "NothingToReview" }, { status: 404 }));

    const error = await api.get("q1").catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.code, "NothingToReview");
  });
});
