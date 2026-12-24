import type { AnswerSource, BuiltInAnswerSource } from "./api-types.ts";

export type { AnswerSource, BuiltInAnswerSource } from "./api-types.ts";

/**
 * The answer sources the model chooses from, with what each can answer. There is no dropdown: the model picks one per
 * question, and the empty chat lists these so the user knows what can be asked.
 */
export const AnswerSources: { value: BuiltInAnswerSource; label: string; description: string }[] = [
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

/** Whether the answer source is a system registered by a connector file, rather than a built-in one. */
export function isConnector(source: AnswerSource): boolean {
  return !AnswerSources.some((candidate) => candidate.value === source);
}

/**
 * The label on a reply: where its answer came from. A connector is named by the label the API sent, or by its id
 * when there is none.
 */
export function answeredFrom(source: AnswerSource, label?: string | null): string {
  const builtIn = AnswerSources.find((candidate) => candidate.value === source);
  return `Dijawab dari: ${builtIn?.label ?? label ?? source}`;
}

/**
 * The heading over a reply's lookups: the system they read. The built-in sources with tools read the HR system; a
 * connector is named by the label the API sent, or by its id. A reply without an answer source predates the picker,
 * when only the HR system had tools.
 */
export function lookupsHeading(source: AnswerSource | null, label?: string | null): string {
  return source !== null && isConnector(source) ? `Data dari ${label ?? source}` : "Data dari sistem HR";
}

/** Shown once the answer source is known, while the reply waits for its first word. */
export function waitingText(source: AnswerSource, label?: string | null): string {
  switch (source) {
    case "chat":
      return "Menunggu jawaban pertama dari model…";
    case "documents":
      return "Mencari bagian dokumen yang relevan, lalu menunggu jawaban…";
    case "attendance":
      return "Model menentukan data absensi yang perlu diambil dari sistem HR…";
    case "employees":
      return "Model menentukan data karyawan yang perlu diambil dari sistem HR…";
    default:
      return `Model menentukan data yang perlu diambil dari ${label ?? source}…`;
  }
}
