import type { AnswerSource } from "./api-types.ts";

export type { AnswerSource } from "./api-types.ts";

/**
 * The answer sources the model chooses from, with what each can answer. There is no dropdown: the model picks one per
 * question, and the empty chat lists these so the user knows what can be asked.
 */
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

/** Shown while the model chooses the answer source, before the API has said which. */
export const ChoosingSourceText =
  "Memilih sumber jawaban… Saat model baru dimuat ke GPU, ini bisa makan beberapa detik.";

/** The label on a reply: where its answer came from. */
export function answeredFrom(source: AnswerSource): string {
  return `Dijawab dari: ${AnswerSources.find((candidate) => candidate.value === source)!.label}`;
}

/** Shown once the answer source is known, while the reply waits for its first word. */
export function waitingText(source: AnswerSource): string {
  switch (source) {
    case "chat":
      return "Menunggu jawaban pertama dari model…";
    case "documents":
      return "Mencari bagian dokumen yang relevan, lalu menunggu jawaban…";
    case "attendance":
      return "Model menentukan data absensi yang perlu diambil dari sistem HR…";
    case "employees":
      return "Model menentukan data karyawan yang perlu diambil dari sistem HR…";
  }
}
