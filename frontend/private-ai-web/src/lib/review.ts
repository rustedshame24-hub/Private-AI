import type { AnswerSource, AnswerSourceDto, CheckMarksDto, ReviewReason, TraceDto, TraceStepDto } from "./api-types.ts";
import { formatSeconds, formatTokens, shortModelName } from "./format.ts";

/** Why an answer is on the list, in the order of the filter. */
export const reviewReasons: { code: ReviewReason; label: string }[] = [
  { code: "ratedWrong", label: "Dinilai salah" },
  { code: "notFound", label: "Tidak ditemukan" },
  { code: "toolFailed", label: "Alat gagal" },
  { code: "needsCheck", label: "Perlu dicek" },
  { code: "noAnswer", label: "Tidak terjawab" },
];

export function reasonLabel(reason: ReviewReason): string {
  return reviewReasons.find(({ code }) => code === reason)?.label ?? reason;
}

/** How far the mark "Perlu dicek" can be trusted, as the users see it; null while there is no answer with it. */
export function describeCheckMarks({ marked, ratedRight, ratedWrong }: CheckMarksDto): string | null {
  if (marked === 0) {
    return null;
  }
  const rated = ratedRight + ratedWrong;
  return rated === 0
    ? `Tanda “Perlu dicek” ada di ${marked} jawaban, dan belum ada yang dinilai. Nilai jawabannya di chat untuk tahu seberapa sering tandanya keliru.`
    : `Tanda “Perlu dicek” ada di ${marked} jawaban. Dari ${rated} yang sudah dinilai, ${ratedRight} ternyata benar, jadi di situ tandanya keliru.`;
}

/** The name to show for a source; its id when it can no longer be asked. */
export function sourceLabel(sources: AnswerSourceDto[], source: AnswerSource): string {
  return sources.find(({ id }) => id === source)?.label ?? source;
}

const chosenBy: Record<string, string> = {
  picker: "dipilih model",
  request: "diminta langsung",
  fallback: "dipakai sebagai cadangan, karena pilihan model tidak bisa dibaca",
  conversation: "melanjutkan jawaban sebelumnya",
};

const messageKinds: Record<string, string> = {
  first: "Dibaca sebagai pertanyaan baru",
  new: "Dibaca sebagai pertanyaan baru",
  followUp: "Dibaca sebagai lanjutan dari pertanyaan sebelumnya",
  otherTopic: "Dibaca sebagai topik lain",
  unclear: "Maksudnya bisa lebih dari satu, jadi ditanyakan balik",
  choice: "Dibaca sebagai pilihan dari pertanyaan balik",
};

const failures: Record<string, string> = {
  Unavailable: "Ollama tidak menjawab",
  ModelNotFound: "modelnya belum terpasang di Ollama",
  Failed: "modelnya gagal menjawab",
  Conflict: "percakapannya diubah dari tempat lain",
  EmbeddingUnavailable: "model embedding tidak menjawab",
  EmbeddingModelNotFound: "model embedding belum terpasang di Ollama",
  EmbeddingFailed: "model embedding gagal",
  KnowledgeIndexPreparing: "indeks dokumen sedang disiapkan",
  KnowledgeIndexUnavailable: "indeks dokumen (Qdrant) tidak menjawab",
  MessageTooLong: "pesannya terlalu panjang untuk dijawab dari dokumen",
};

const rewriteProblems: Record<string, string> = {
  unfinished: "masih belum lengkap",
  lostWords: "ada kata dari pesannya yang hilang",
  lostPeriod: "periodenya hilang",
  changedPeriod: "periodenya berubah",
  addedPeriod: "ada periode yang tidak disebut",
  addedCondition: "ada syarat yang tidak disebut",
  lostCondition: "ada syarat yang hilang",
  carriedForm: "bentuk jawaban sebelumnya ikut terbawa",
};

const steps: Record<string, string> = {
  search: "Mencari di dokumen",
  pickSource: "Memilih sumber",
  prepare: "Menyiapkan sumbernya",
  rewrite: "Melengkapi pertanyaan",
  chooseTool: "Memilih alat",
  runTool: "Menjalankan alat",
  answer: "Menulis jawaban",
};

/** How a question was answered, one sentence per line, in the order it happened. */
export function describeTrace(trace: TraceDto, sources: AnswerSourceDto[]): string[] {
  const lines: string[] = [];
  if (trace.messageKind) {
    const kind = messageKinds[trace.messageKind] ?? trace.messageKind;
    lines.push(trace.question ? `${kind}, dan dijawab sebagai: “${trace.question}”` : `${kind}.`);
  }
  for (const { text, problems } of trace.refusedRewrites) {
    lines.push(`Ditolak: “${text}”, karena ${problems.map((problem) => rewriteProblems[problem] ?? problem).join(" dan ")}.`);
  }
  if (trace.hintFailure) {
    lines.push(`Dokumen tidak bisa dilihat dulu saat memilih sumber: ${failureText(trace.hintFailure)}.`);
  }
  if (trace.source) {
    const how = trace.chosenBy && (chosenBy[trace.chosenBy] ?? trace.chosenBy);
    lines.push(`Sumber: ${sourceLabel(sources, trace.source)}${how ? `, ${how}` : ""}.`);
  }
  lines.push(describeOutcome(trace));
  return lines;
}

function describeOutcome({ outcome, failure, durationSeconds }: TraceDto): string {
  const time = formatSeconds(durationSeconds);
  switch (outcome) {
    case "answered":
      return `Dijawab dalam ${time}.`;
    case "notFound":
      return `Tidak ada dokumen yang menjawabnya, dan itu dikatakan aplikasi dalam ${time}.`;
    case "askedBack":
      return `Ditanyakan balik dalam ${time}.`;
    case "failed":
      return `Gagal setelah ${time}: ${failure ? failureText(failure) : "penyebabnya tidak tercatat"}.`;
    case "stopped":
      return `Dihentikan pengguna setelah ${time}.`;
    default:
      return `${outcome}, ${time}.`;
  }
}

/** A known cause in words; any other is a bug, whose code helps to find it. */
export function failureText(code: string): string {
  return failures[code] ?? `kesalahan tak terduga (${code})`;
}

/** e.g. "Memilih sumber: 1,2 detik, 320 token dibaca dan 8 ditulis". */
export function describeStep(step: TraceStepDto): string {
  const tokens =
    step.promptTokens + step.completionTokens > 0
      ? `, ${formatTokens(step.promptTokens)} token dibaca dan ${formatTokens(step.completionTokens)} ditulis`
      : "";
  return `${steps[step.kind] ?? step.kind}: ${formatSeconds(step.durationSeconds)}${tokens}`;
}

/** What it was answered with: two answers that differ here may differ because of it. */
export function describeVersions(trace: TraceDto): string {
  const { prompts, configuration, fingerprint, build } = trace.versions;
  return [
    `Model ${shortModelName(trace.model)}`,
    trace.temperature === null ? null : `suhu ${trace.temperature.toLocaleString("id-ID")}`,
    `prompt ${prompts}`,
    `konfigurasi ${configuration} (${fingerprint})`,
    `build ${build}`,
  ]
    .filter(Boolean)
    .join(", ");
}
