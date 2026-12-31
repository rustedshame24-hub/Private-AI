import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { describeCheckMarks, describeStep, describeTrace, describeVersions, reasonLabel } from "./review.ts";
import type { AnswerSourceDto, TraceDto } from "./api-types.ts";

const sources: AnswerSourceDto[] = [{ id: "documents", label: "Dokumen", about: "Isi dokumen", system: null }];

const trace: TraceDto = {
  traceId: "0123",
  outcome: "answered",
  failure: null,
  messageKind: "first",
  question: null,
  source: "documents",
  chosenBy: "picker",
  hintFailure: null,
  model: "llama3.1:8b-instruct-q4_K_M",
  temperature: 0.1,
  versions: { prompts: "p1", configuration: "2", fingerprint: "f1", build: "b1" },
  durationSeconds: 4.52,
  steps: [],
  refusedRewrites: [],
};

describe("describeTrace", () => {
  it("says how the source was chosen and how long it took", () => {
    assert.deepEqual(describeTrace(trace, sources), [
      "Dibaca sebagai pertanyaan baru.",
      "Sumber: Dokumen, dipilih model.",
      "Dijawab dalam 4,5 detik.",
    ]);
  });

  it("shows what a follow-up was answered as, and what was refused before", () => {
    const followUp: TraceDto = {
      ...trace,
      messageKind: "followUp",
      question: "absensi Gudang minggu lalu",
      source: "gudang",
      chosenBy: "conversation",
      refusedRewrites: [{ text: "absensi Gudang", problems: ["lostPeriod", "lostCondition"] }],
    };

    assert.deepEqual(describeTrace(followUp, sources), [
      "Dibaca sebagai lanjutan dari pertanyaan sebelumnya, dan dijawab sebagai: “absensi Gudang minggu lalu”",
      "Ditolak: “absensi Gudang”, karena periodenya hilang dan ada syarat yang hilang.",
      "Sumber: gudang, melanjutkan jawaban sebelumnya.",
      "Dijawab dalam 4,5 detik.",
    ]);
  });

  it("names the cause of a failure, and the code of one it does not know", () => {
    const failed: TraceDto = { ...trace, messageKind: null, source: null, chosenBy: null, outcome: "failed", failure: "Unavailable" };

    assert.deepEqual(describeTrace(failed, sources), ["Gagal setelah 4,5 detik: Ollama tidak menjawab."]);
    assert.deepEqual(describeTrace({ ...failed, failure: "InvalidOperationException" }, sources), [
      "Gagal setelah 4,5 detik: kesalahan tak terduga (InvalidOperationException).",
    ]);
  });

  it("says that the documents could not be looked at before the source was chosen", () => {
    const lines = describeTrace({ ...trace, hintFailure: "KnowledgeIndexUnavailable" }, sources);

    assert.equal(lines[1], "Dokumen tidak bisa dilihat dulu saat memilih sumber: indeks dokumen (Qdrant) tidak menjawab.");
  });

  it("shows words it does not know as they are", () => {
    const newer: TraceDto = { ...trace, messageKind: "baru", chosenBy: "aturan" as TraceDto["chosenBy"], outcome: "ditunda" };

    assert.deepEqual(describeTrace(newer, sources), ["baru.", "Sumber: Dokumen, aturan.", "ditunda, 4,5 detik."]);
  });
});

describe("describeStep and describeVersions", () => {
  it("gives the tokens only for a step of the model", () => {
    assert.equal(
      describeStep({ kind: "pickSource", durationSeconds: 1.2, promptTokens: 1320, completionTokens: 8 }),
      "Memilih sumber: 1,2 detik, 1.320 token dibaca dan 8 ditulis",
    );
    assert.equal(describeStep({ kind: "runTool", durationSeconds: 0.04, promptTokens: 0, completionTokens: 0 }), "Menjalankan alat: kurang dari 0,1 detik");
  });

  it("names everything an answer was made with", () => {
    assert.equal(describeVersions(trace), "Model llama3.1:8b, suhu 0,1, prompt p1, konfigurasi 2 (f1), build b1");
    assert.equal(describeVersions({ ...trace, temperature: null }), "Model llama3.1:8b, prompt p1, konfigurasi 2 (f1), build b1");
  });
});

describe("describeCheckMarks", () => {
  it("counts how often the mark was mistaken, once answers with it are rated", () => {
    assert.equal(describeCheckMarks({ marked: 0, ratedRight: 0, ratedWrong: 0 }), null);
    assert.match(describeCheckMarks({ marked: 5, ratedRight: 0, ratedWrong: 0 })!, /ada di 5 jawaban, dan belum ada yang dinilai/);
    assert.match(describeCheckMarks({ marked: 12, ratedRight: 3, ratedWrong: 1 })!, /ada di 12 jawaban\. Dari 4 yang sudah dinilai, 3 ternyata benar/);
  });
});

describe("reasonLabel", () => {
  it("is what the filter calls it", () => assert.equal(reasonLabel("needsCheck"), "Perlu dicek"));
});
