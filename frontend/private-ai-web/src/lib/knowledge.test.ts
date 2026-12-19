import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { checkUpload, describeUploadError, isIndexing, MaxUploadBytes, statusText } from "./knowledge.ts";
import { ApiError, UnreachableStatus } from "./http.ts";
import type { DocumentStatus, KnowledgeDocumentDto } from "./api-types.ts";

function documentWith(status: DocumentStatus, chunkCount = 0): KnowledgeDocumentDto {
  return {
    id: "d1",
    fileName: "cuti.pdf",
    kind: "pdf",
    sizeBytes: 1000,
    status,
    failureReason: null,
    chunkCount,
    uploadedAt: "2026-12-18T02:00:00Z",
    processedAt: null,
  };
}

describe("checkUpload", () => {
  it("accepts the formats the API reads, in any letter case", () => {
    for (const name of ["a.pdf", "b.DOCX", "c.txt", "d.md", "e.markdown"]) {
      assert.equal(checkUpload({ name, size: 10 }), null, name);
    }
  });

  it("refuses other formats before uploading", () => {
    assert.match(checkUpload({ name: "data.xlsx", size: 10 })!, /PDF, DOCX, TXT/);
    assert.match(checkUpload({ name: "tanpa-ekstensi", size: 10 })!, /PDF, DOCX, TXT/);
  });

  it("refuses empty files and files over the API's limit", () => {
    assert.match(checkUpload({ name: "a.pdf", size: 0 })!, /kosong/);
    assert.match(checkUpload({ name: "a.pdf", size: MaxUploadBytes + 1 })!, /20 MB/);
    assert.equal(checkUpload({ name: "a.pdf", size: MaxUploadBytes }), null);
  });
});

describe("document status", () => {
  it("is indexing while any document is still being processed", () => {
    assert.equal(isIndexing([documentWith("ready"), documentWith("processing")]), true);
    assert.equal(isIndexing([documentWith("ready"), documentWith("failed")]), false);
  });

  it("is described in Indonesian, with the number of passages when ready", () => {
    assert.match(statusText(documentWith("processing")), /Diproses/);
    assert.equal(statusText(documentWith("ready", 12)), "Siap, 12 potongan");
    assert.equal(statusText(documentWith("failed")), "Gagal");
  });
});

describe("describeUploadError", () => {
  it("names the document a duplicate matches and how to upload it again", () => {
    const error = new ApiError(409, "duplicate", "DuplicateDocument", null, {}, { fileName: "lama.pdf" });

    const text = describeUploadError(error, "baru.pdf");

    assert.match(text.title, /baru\.pdf/);
    assert.match(text.title, /lama\.pdf/);
    assert.match(text.detail!, /Hapus/);
  });

  it("does not repeat the name when the duplicate has the same name", () => {
    const error = new ApiError(409, "duplicate", "DuplicateDocument", null, {}, { fileName: "cuti.pdf" });

    assert.equal(describeUploadError(error, "cuti.pdf").title, "“cuti.pdf” sudah ada di pengetahuan.");
  });

  it("keeps the server's reason for a file it cannot read", () => {
    const error = new ApiError(422, "The document cannot be read", "UnreadableDocument", "The PDF has no text layer.");

    const text = describeUploadError(error, "scan.pdf");

    assert.match(text.title, /scan\.pdf.*tidak bisa dibaca/);
    assert.equal(text.detail, "The PDF has no text layer.");
  });

  it("explains a file that is too big or of the wrong type", () => {
    assert.match(describeUploadError(new ApiError(413, "too big"), "a.pdf").title, /20 MB/);
    assert.match(describeUploadError(new ApiError(415, "type"), "a.pdf").title, /tidak didukung/);
  });

  it("lists the server's reasons for a refused file", () => {
    const error = new ApiError(400, "invalid", null, null, { file: ["File is empty."] });

    const text = describeUploadError(error, "a.pdf");

    assert.match(text.title, /ditolak/);
    assert.equal(text.detail, "File is empty.");
  });

  it("points to the allowed origins when the API refuses the page", () => {
    assert.match(describeUploadError(new ApiError(403, "Forbidden"), "a.pdf").title, /Cors:AllowedOrigins/);
  });

  it("falls back to the general messages, e.g. for an API that is not running", () => {
    assert.match(describeUploadError(new ApiError(UnreachableStatus, "unreachable"), "a.pdf").title, /dotnet run/);
  });
});
