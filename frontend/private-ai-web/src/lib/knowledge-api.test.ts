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
