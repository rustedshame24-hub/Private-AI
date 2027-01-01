import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { createMemoryApi } from "./memory-api.ts";
import { ApiError } from "./http.ts";

function fakeFetch(respond: () => Response) {
  const calls: { url: string; method: string; body: unknown }[] = [];
  const fetchImpl: typeof fetch = async (input, init) => {
    calls.push({ url: String(input), method: init?.method ?? "GET", body: init?.body ? JSON.parse(String(init.body)) : null });
    return respond();
  };
  return { calls, api: createMemoryApi("http://api.test", fetchImpl) };
}

const Path = "http://api.test/api/memories";

describe("createMemoryApi", () => {
  it("lists the notes with whether they are used", async () => {
    const { calls, api } = fakeFetch(() => Response.json({ isOn: false, notes: [] }));

    assert.deepEqual(await api.list(), { isOn: false, notes: [] });
    assert.deepEqual(calls, [{ url: Path, method: "GET", body: null }]);
  });

  it("saves and changes a note, and gives back what was saved", async () => {
    const { calls, api } = fakeFetch(() => Response.json({ note: { id: "n1" }, mayReplace: null }, { status: 201 }));

    const saved = await api.save({ text: "aku di Gudang", conversationId: "c1" });
    await api.change("n/1", { text: "aku di Produksi", kind: "context", validUntil: null });

    assert.equal(saved.note.id, "n1");
    assert.deepEqual(calls, [
      { url: Path, method: "POST", body: { text: "aku di Gudang", conversationId: "c1" } },
      { url: `${Path}/n%2F1`, method: "PUT", body: { text: "aku di Produksi", kind: "context", validUntil: null } },
    ]);
  });

  it("deletes one or all, and turns the memory off", async () => {
    const { calls, api } = fakeFetch(() => new Response(null, { status: 204 }));

    await api.remove("n1");
    await api.removeAll();
    await api.turn(false);

    assert.deepEqual(calls, [
      { url: `${Path}/n1`, method: "DELETE", body: null },
      { url: Path, method: "DELETE", body: null },
      { url: `${Path}/settings`, method: "PUT", body: { isOn: false } },
    ]);
  });

  it("asks for a proposal, and gives back null when there is none", async () => {
    const proposal = { id: "p1", conversationId: "c1", replyId: "m2", text: "aku alergi kacang", kind: "context" };
    const some = fakeFetch(() => Response.json(proposal));
    const none = fakeFetch(() => new Response(null, { status: 204 }));
    const { signal } = new AbortController();

    assert.deepEqual(await some.api.propose("c1", "m2", signal), proposal);
    assert.equal(await none.api.propose("c1", "m2", signal), null);
    assert.deepEqual(some.calls, [{ url: `${Path}/proposals`, method: "POST", body: { conversationId: "c1", replyId: "m2" } }]);
  });

  it("answers a proposal by saving a note, or ignores it", async () => {
    const { calls, api } = fakeFetch(() => Response.json({ note: { id: "n1" }, mayReplace: null }, { status: 201 }));

    await api.save({ text: "aku alergi kacang", kind: "context", proposalId: "p1" });
    await api.ignore("p/2");

    assert.deepEqual(calls, [
      { url: Path, method: "POST", body: { text: "aku alergi kacang", kind: "context", proposalId: "p1" } },
      { url: `${Path}/proposals/p%2F2`, method: "DELETE", body: null },
    ]);
  });

  it("passes on why a note is refused", async () => {
    const { api } = fakeFetch(() => Response.json({ title: "Invalid", errors: { text: ["No passwords."] } }, { status: 400 }));

    const error = await api.save({ text: "password: x" }).catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.deepEqual(error.fieldErrors, { text: ["No passwords."] });
  });
});
