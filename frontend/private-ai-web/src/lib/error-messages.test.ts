import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { describeError } from "./error-messages.ts";
import { ApiError, StreamEndedCode, UnreachableStatus } from "./chat-api.ts";

describe("describeError", () => {
  it("tells how to start the API when it cannot be reached", () => {
    const text = describeError(new ApiError(UnreachableStatus, "The API could not be reached.", null, "Failed to fetch"));

    assert.match(text.title, /API tidak bisa dihubungi/);
    assert.match(text.title, /dotnet run/);
    assert.equal(text.detail, "Failed to fetch");
  });

  it("points to the Ollama container when the model is unavailable", () => {
    const text = describeError(new ApiError(503, "The AI model is not available", "Unavailable", "Connection refused"));

    assert.match(text.title, /Ollama tidak menjawab/);
    assert.equal(text.detail, "Connection refused");
  });

  it("keeps the server detail with the install command when the model is missing", () => {
    const detail = "Model 'x' is not installed. Install it with: ollama pull x";

    const text = describeError(new ApiError(503, "The AI model is not available", "ModelNotFound", detail));

    assert.match(text.title, /belum terpasang/);
    assert.equal(text.detail, detail);
  });

  it("suggests sending again when the model failed", () => {
    assert.match(describeError(new ApiError(502, "The AI model failed", "Failed")).title, /gagal menjawab/);
  });

  it("asks to reload after a conflict", () => {
    assert.match(describeError(new ApiError(409, "changed", "Conflict")).title, /Muat ulang/);
  });

  it("says a reply that broke off was not saved", () => {
    assert.match(describeError(new ApiError(200, "closed", StreamEndedCode)).title, /terputus.*tidak disimpan/);
  });

  it("says a conversation that is gone may have been deleted", () => {
    assert.match(describeError(new ApiError(404, "Conversation not found")).title, /tidak ditemukan/);
  });

  it("lists the server's field errors for invalid input", () => {
    const error = new ApiError(400, "One or more validation errors occurred.", null, null, {
      message: ["Message must not be empty."],
      model: ["Model 'x' is not allowed."],
    });

    const text = describeError(error);

    assert.match(text.title, /tidak bisa dikirim/);
    assert.equal(text.detail, "Message must not be empty. Model 'x' is not allowed.");
  });

  it("says why a note may be refused", () => {
    const text = describeError(new ApiError(400, "Invalid", null, null, { text: ["This looks like a password."] }));

    assert.match(text.title, /Catatan ini tidak disimpan\. Password/);
    assert.equal(text.detail, "This looks like a password.");
  });

  it("points to the embedding model when the documents cannot be searched", () => {
    const text = describeError(new ApiError(503, "The embedding model is not available", "EmbeddingUnavailable", "Connection refused"));

    assert.match(text.title, /dokumen dan percakapan lama tidak bisa dicari/);
    assert.equal(text.detail, "Connection refused");
    assert.match(describeError(new ApiError(503, "x", "EmbeddingModelNotFound")).title, /tidak bisa dicari/);
    assert.match(describeError(new ApiError(502, "x", "EmbeddingFailed")).title, /tidak bisa dicari/);
  });

  it("points to the Qdrant container when the search index is down", () => {
    assert.match(describeError(new ApiError(503, "x", "KnowledgeIndexUnavailable")).title, /Qdrant/);
    assert.match(describeError(new ApiError(503, "x", "KnowledgeIndexPreparing")).title, /sedang disiapkan/);
  });

  it("shows the status of any other API failure", () => {
    const text = describeError(new ApiError(500, "HTTP 500"));

    assert.match(text.title, /HTTP 500/);
  });

  it("describes errors that did not come from the API", () => {
    const text = describeError(new Error("boom"));

    assert.match(text.title, /tak terduga/);
    assert.equal(text.detail, "boom");
  });
});
