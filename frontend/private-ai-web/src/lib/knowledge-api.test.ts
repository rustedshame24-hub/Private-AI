import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { createKnowledgeApi } from "./knowledge-api.ts";
import { ApiError } from "./http.ts";

const BaseUrl = "http://api.test";

interface Call {
  url: string;
  method: string;
  body: BodyInit | null | undefined;
}

function fakeFetch(respond: () => Response) {
  const calls: Call[] = [];
  const fetchImpl: typeof fetch = async (input, init) => {
    calls.push({ url: String(input), method: init?.method ?? "GET", body: init?.body });
    return respond();
  };
  return { calls, fetchImpl };
}

function json(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}

const document = {
  id: "d1",
  fileName: "kebijakan-cuti.pdf",
  kind: "pdf",
  sizeBytes: 48213,
  status: "processing",
  failureReason: null,
  chunkCount: 0,
  uploadedAt: "2026-12-18T02:00:00Z",
  processedAt: null,
  version: 1,
  replacesId: null,
};

describe("createKnowledgeApi", () => {
  it("lists the documents", async () => {
    const { calls, fetchImpl } = fakeFetch(() => json([document]));

    const documents = await createKnowledgeApi(BaseUrl, fetchImpl).listDocuments();

    assert.deepEqual(documents, [document]);
    assert.equal(calls[0].url, "http://api.test/api/knowledge/documents");
  });

  it("uploads one file as multipart form data in the field 'file'", async () => {
    const { calls, fetchImpl } = fakeFetch(() => json(document, 202));
    const file = new File(["isi"], "kebijakan-cuti.pdf", { type: "application/pdf" });

    const accepted = await createKnowledgeApi(BaseUrl, fetchImpl).uploadDocument(file);

    assert.deepEqual(accepted, document);
    assert.equal(calls[0].method, "POST");
    assert.equal(calls[0].url, "http://api.test/api/knowledge/documents");
    const form = calls[0].body;
    assert.ok(form instanceof FormData);
    const sent = form.get("file");
    assert.ok(sent instanceof File);
    assert.equal(sent.name, "kebijakan-cuti.pdf");
    assert.deepEqual([...form.keys()], ["file"]);
  });

  it("sends what the user said the file is in the field of that name", async () => {
    for (const [choice, field, value] of [
      [{ replaces: "d1" }, "replaces", "d1"],
      [{ keepBoth: true as const }, "keepBoth", "true"],
    ] as const) {
      const { calls, fetchImpl } = fakeFetch(() => json(document, 202));

      await createKnowledgeApi(BaseUrl, fetchImpl).uploadDocument(new File(["isi"], "cuti.pdf"), choice);

      const form = calls[0].body;
      assert.ok(form instanceof FormData);
      assert.deepEqual([...form.keys()], ["file", field]);
      assert.equal(form.get(field), value);
    }
  });

  it("asks how the search index is", async () => {
    const index = { state: "building", searchable: true, documentsDone: 1, documentsTotal: 2, problem: null };
    const { calls, fetchImpl } = fakeFetch(() => json(index));

    assert.deepEqual(await createKnowledgeApi(BaseUrl, fetchImpl).getIndex(), index);
    assert.equal(calls[0].url, "http://api.test/api/knowledge/index");
  });

  it("deletes a document, escaping the id", async () => {
    const { calls, fetchImpl } = fakeFetch(() => new Response(null, { status: 204 }));

    await createKnowledgeApi(BaseUrl, fetchImpl).deleteDocument("a/b");

    assert.equal(calls[0].method, "DELETE");
    assert.equal(calls[0].url, "http://api.test/api/knowledge/documents/a%2Fb");
  });

  it("keeps the extra fields of a problem, such as the file a duplicate matches", async () => {
    const problem = { status: 409, title: "This file is already in the knowledge base", code: "DuplicateDocument", fileName: "lama.pdf" };
    const { fetchImpl } = fakeFetch(() => json(problem, 409));

    const error = await createKnowledgeApi(BaseUrl, fetchImpl)
      .uploadDocument(new File(["x"], "baru.pdf"))
      .catch((e: unknown) => e);

    assert.ok(error instanceof ApiError);
    assert.equal(error.code, "DuplicateDocument");
    assert.equal(error.extensions.fileName, "lama.pdf");
  });
});
