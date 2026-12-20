import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { AnswerSources, defaultAnswerSource, requestFlags, waitingText } from "./answer-source.ts";
import type { DocumentStatus, KnowledgeDocumentDto } from "./api-types.ts";

function documentWith(status: DocumentStatus): KnowledgeDocumentDto {
  return {
    id: status,
    fileName: `${status}.pdf`,
    kind: "pdf",
    sizeBytes: 1000,
    status,
    failureReason: null,
    chunkCount: 1,
    uploadedAt: "2026-12-18T02:00:00Z",
    processedAt: null,
  };
}

describe("answer source", () => {
  it("offers plain chat, documents, attendance and employees, in that order", () => {
    assert.deepEqual(
      AnswerSources.map((source) => [source.value, source.label]),
      [
        ["chat", "Biasa"],
        ["documents", "Dokumen"],
        ["attendance", "Absensi"],
        ["employees", "Karyawan"],
      ],
    );
  });

  it("tells what attendance can do, charts included, so nobody has to ask the model", () => {
    // Measured: asked "ada pilihan chart apa aja?", llama3.1:8b said it could not know.
    const attendance = AnswerSources.find((source) => source.value === "attendance")!;

    assert.equal(
      attendance.description,
      "Model mengambil data absensi dari sistem HR: jam masuk dan pulang, hadir, sakit, cuti. Bisa juga grafik: pie per status atau departemen, atau batang per karyawan, departemen, atau tanggal.",
    );
  });

  it("tells what employee data can be asked, apart from attendance", () => {
    const employees = AnswerSources.find((source) => source.value === "employees")!;

    assert.equal(
      employees.description,
      "Model mengambil data karyawan dari sistem HR (diperbarui sekali sehari): NIK, departemen, pendidikan, lulusan, kota, umur, masa kerja, alamat, ulang tahun. Bisa jumlah, persen, dan rata-rata per departemen, kota, pendidikan, umur, atau masa kerja, juga sebagai grafik pie atau batang.",
    );
  });

  it("turns each choice into exactly the request flag the API expects, never two", () => {
    assert.deepEqual(requestFlags("chat"), {});
    assert.deepEqual(requestFlags("documents"), { useKnowledge: true });
    assert.deepEqual(requestFlags("attendance"), { useAttendance: true });
    assert.deepEqual(requestFlags("employees"), { useEmployees: true });
  });

  it("starts on documents when at least one document is ready", () => {
    assert.equal(defaultAnswerSource([documentWith("processing"), documentWith("ready")]), "documents");
  });

  it("starts on plain chat when no document is ready, or the list is not known", () => {
    assert.equal(defaultAnswerSource([documentWith("processing"), documentWith("failed")]), "chat");
    assert.equal(defaultAnswerSource([]), "chat");
    assert.equal(defaultAnswerSource(null), "chat");
  });

  it("says what the reply is waiting for", () => {
    assert.match(waitingText("chat"), /Menunggu jawaban/);
    assert.match(waitingText("documents"), /dokumen/);
    assert.match(waitingText("attendance"), /data absensi/);
    assert.match(waitingText("employees"), /data karyawan/);
  });
});
