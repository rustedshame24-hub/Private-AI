import type { KnowledgeDocumentDto, SendMessageRequest } from "./api-types.ts";

/**
 * Where the reply gets its facts: the model alone, the uploaded documents, or the HR system's attendance or employee
 * data. Exactly one at a time, because the API refuses two together: attendance and employees each have their own
 * tools, so their questions never mix.
 */
export type AnswerSource = "chat" | "documents" | "attendance" | "employees";

export const AnswerSources: { value: AnswerSource; label: string; description: string }[] = [
  { value: "chat", label: "Biasa", description: "Jawaban dari model saja, tanpa data tambahan." },
  { value: "documents", label: "Dokumen", description: "Jawaban dari dokumen di halaman Pengetahuan, dengan sumbernya." },
  {
    value: "attendance",
    label: "Absensi",
    description:
      "Model mengambil data absensi dari sistem HR: jam masuk dan pulang, hadir, sakit, cuti. Bisa juga grafik: pie per status atau departemen, atau batang per karyawan, departemen, atau tanggal.",
  },
  {
    value: "employees",
    label: "Karyawan",
    description:
      "Model mengambil data karyawan dari sistem HR (diperbarui sekali sehari): NIK, departemen, pendidikan, lulusan, kota, umur, masa kerja, alamat, ulang tahun. Bisa jumlah, persen, dan rata-rata per departemen, kota, pendidikan, umur, atau masa kerja, juga sebagai grafik pie atau batang.",
  },
];

/** The request flag for the choice: none, useKnowledge, useAttendance or useEmployees (never two). */
export function requestFlags(
  source: AnswerSource,
): Pick<SendMessageRequest, "useKnowledge" | "useAttendance" | "useEmployees"> {
  switch (source) {
    case "chat":
      return {};
    case "documents":
      return { useKnowledge: true };
    case "attendance":
      return { useAttendance: true };
    case "employees":
      return { useEmployees: true };
  }
}

/** Documents when at least one is ready to search; otherwise plain chat. HR data is always chosen by hand. */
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
    case "employees":
      return "Model menentukan data karyawan yang perlu diambil dari sistem HR…";
  }
}
