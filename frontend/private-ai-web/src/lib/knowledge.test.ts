import { describe, it } from "node:test";
import assert from "node:assert/strict";
import {
  canGetNewVersion,
  checkUpload,
  countText,
  deleteQuestion,
  describeIndex,
  describeUploadError,
  isIndexing,
  MaxUploadBytes,
  sameNameQuestion,
  statusText,
  versionText,
} from "./knowledge.ts";
import { ApiError, UnreachableStatus } from "./http.ts";
import type { DocumentStatus, KnowledgeDocumentDto, KnowledgeIndexDto } from "./api-types.ts";

function documentWith(status: DocumentStatus, chunkCount = 0, version = 1): KnowledgeDocumentDto {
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
    version,
    replacesId: null,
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
    assert.match(statusText(documentWith("replaced")), /Diganti/);
  });

  it("counts the replaced versions apart from the documents", () => {
    assert.equal(countText([documentWith("ready"), documentWith("processing")]), "2 dokumen");
    assert.equal(countText([documentWith("ready", 1, 2), documentWith("replaced")]), "1 dokumen, 1 versi lama");
  });
});

describe("versions", () => {
  it("are named only for a document that has more than one", () => {
    assert.equal(versionText(documentWith("ready")), null);
    assert.equal(versionText(documentWith("ready", 1, 2)), "versi 2");
    assert.equal(versionText(documentWith("replaced")), "versi 1");
  });

  it("can be added to a document in force, one at a time", () => {
    const ready = documentWith("ready");
    const next = (status: DocumentStatus) => ({ ...documentWith(status, 0, 2), id: "d2", replacesId: ready.id });

    assert.equal(canGetNewVersion(ready, [ready]), true);
    assert.equal(canGetNewVersion(ready, [ready, next("processing")]), false);
    assert.equal(canGetNewVersion(ready, [ready, next("failed")]), true);
    for (const status of ["processing", "failed", "replaced"] as const) {
      assert.equal(canGetNewVersion(documentWith(status), []), false, status);
    }
  });

  it("are deleted with a warning that the older one stays out of use", () => {
    assert.equal(deleteQuestion(documentWith("ready")), "Hapus dokumen ini?");
    assert.match(deleteQuestion(documentWith("ready", 1, 2)), /Versi lamanya tetap tidak dicari/);
    assert.equal(deleteQuestion(documentWith("replaced", 0, 2)), "Hapus dokumen ini?");
  });
});

describe("sameNameQuestion", () => {
  const sameName = (status: string) =>
    new ApiError(409, "same name", "SameFileName", null, {}, {
      documentId: "d1",
      fileName: "lembur.pdf",
      status,
      version: 2,
      uploadedAt: "2026-12-18T02:00:00Z",
    });

  it("asks what the file is, and tells which document has the name", () => {
    const question = sameNameQuestion(sameName("ready"))!;

    assert.equal(question.documentId, "d1");
    assert.equal(question.canReplace, true);
    assert.match(question.title, /lembur\.pdf.*versi 2, diunggah 18 Des 2026/);
    assert.match(question.detail, /versi barunya, atau dokumen lain/);
  });

  it("does not offer a newer version of a document that is still being processed", () => {
    const question = sameNameQuestion(sameName("processing"))!;

    assert.equal(question.canReplace, false);
    assert.match(question.detail, /masih diproses/);
  });

  it("is only for a name that is taken", () => {
    assert.equal(sameNameQuestion(new ApiError(409, "duplicate", "DuplicateDocument")), null);
    assert.equal(sameNameQuestion(new Error("anything")), null);
  });
});

describe("describeIndex", () => {
  const index = (change: Partial<KnowledgeIndexDto>): KnowledgeIndexDto => ({
    state: "building",
    searchable: true,
    documentsDone: 3,
    documentsTotal: 12,
    problem: null,
    ...change,
  });

  it("says nothing when the index is in order", () => {
    assert.equal(describeIndex(index({ state: "ready" })), null);
  });

  it("tells how far a new index is and whether the older one answers meanwhile", () => {
    const notice = describeIndex(index({}))!;
    assert.match(notice.title, /3 dari 12 dokumen/);
    assert.match(notice.detail!, /tetap bisa dicari/);
    assert.match(describeIndex(index({ searchable: false }))!.detail!, /belum bisa dicari/);
    assert.equal(describeIndex(index({ documentsTotal: 0 }))!.title, "Indeks pencarian sedang dibuat.");
  });

  it("gives the reason while it waits to be tried again", () => {
    const notice = describeIndex(index({ state: "waiting", problem: "Qdrant is not reachable." }))!;
    assert.match(notice.title, /dicoba lagi otomatis/);
    assert.equal(notice.detail, "Qdrant is not reachable.");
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

  it("tells that the file is a version that was replaced, so old rules do not come back by mistake", () => {
    const error = new ApiError(409, "duplicate", "DuplicateDocument", null, {}, { fileName: "lama.pdf", status: "replaced" });

    const text = describeUploadError(error, "baru.pdf");

    assert.match(text.title, /baru\.pdf.*versi lama.*lama\.pdf.*diganti/);
    assert.match(text.detail!, /hapus dulu/);
  });

  it("explains a document that cannot get a newer version", () => {
    const text = describeUploadError(new ApiError(409, "not ready", "DocumentNotReplaceable"), "baru.pdf");

    assert.match(text.title, /baru\.pdf.*versi baru/);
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
