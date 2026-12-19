import type { KnowledgeDocumentDto, SendMessageRequest } from "./api-types.ts";

/**
 * Where the reply gets its facts: the model alone, the uploaded documents, or the HR system's attendance data.
 * Exactly one at a time, because the API refuses documents and attendance together.
 */
export type AnswerSource = "chat" | "documents" | "attendance";

export const AnswerSources: { value: AnswerSource; label: string; description: string }[] = [
  { value: "chat", label: "Biasa", description: "Jawaban dari model saja, tanpa data tambahan." },
  { value: "documents", label: "Dokumen", description: "Jawaban dari dokumen di halaman Pengetahuan, dengan sumbernya." },
  {
    value: "attendance",
    label: "Absensi",
    description:
      "Model mengambil data absensi dari sistem HR. Bisa juga grafik: pie per status atau departemen, atau batang per karyawan, departemen, atau tanggal.",
  },
];

/** The request flag for the choice: none, useKnowledge or useAttendance (never both). */
export function requestFlags(source: AnswerSource): Pick<SendMessageRequest, "useKnowledge" | "useAttendance"> {
  switch (source) {
    case "chat":
      return {};
    case "documents":
      return { useKnowledge: true };
    case "attendance":
      return { useAttendance: true };
  }
}

/** Documents when at least one is ready to search; otherwise plain chat. Attendance is always chosen by hand. */
export function defaultAnswerSource(documents: KnowledgeDocumentDto[] | null): AnswerSource {
  return documents?.some((document) => document.status === "ready") ? "documents" : "chat";
}

/** Shown while the question waits for the first word of the reply. */
export function waitingText(source: AnswerSource): string {
  switch (source) {
    case "chat":
      return "Menunggu jawaban pertama dari model… Saat model baru dimuat ke GPU, ini bisa makan beberapa detik.";
    case "documents":
      return "Mencari bagian dokumen yang relevan, lalu menunggu jawaban…";
    case "attendance":
      return "Model menentukan data absensi yang perlu diambil dari sistem HR…";
  }
}
