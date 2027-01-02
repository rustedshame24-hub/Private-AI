import type { AnswerSource, AnswerSourceDto } from "./api-types.ts";

/**
 * The answer sources come from the API (GET /api/sources), so the UI names none of them. The exceptions are documents,
 * which have a page of their own here, and plain chat below.
 */
export const DocumentsSource: AnswerSource = "documents";

/** The model by itself: the only source whose mistakes a note can put right. */
export const PlainChatSource: AnswerSource = "chat";

/** Shown while the model chooses the answer source, before the API has said which. */
export const ChoosingSourceText =
  "Memilih sumber jawaban… Saat model baru dimuat ke GPU, ini bisa makan beberapa detik.";

/** The sources the empty chat lists, so the user knows what can be asked. There is no dropdown: the model picks one per question. */
export function listedSources(sources: AnswerSourceDto[]): (AnswerSourceDto & { about: string })[] {
  return sources.filter((source): source is AnswerSourceDto & { about: string } => source.about !== null);
}

/** The label on a reply: where its answer came from, or the source's id when the API sent no label. */
export function answeredFrom(source: AnswerSource, label?: string | null): string {
  return `Dijawab dari: ${label ?? source}`;
}

/**
 * The system a reply's data comes from. A source that can no longer be asked is not in the list, so it is named by its label. Null
 * for a reply saved before the answer source was kept.
 */
export function systemOf(sources: AnswerSourceDto[], source: AnswerSource | null, label?: string | null): string | null {
  return source === null ? null : (find(sources, source)?.system ?? label ?? source);
}

/** The heading over a reply's lookups. */
export function lookupsHeading(sources: AnswerSourceDto[], source: AnswerSource | null, label?: string | null): string {
  const system = systemOf(sources, source, label);
  return system === null ? "Data yang diambil" : `Data dari ${system}`;
}

/** Shown once the answer source is known, while the reply waits for its first word. */
export function waitingText(sources: AnswerSourceDto[], source: AnswerSource): string {
  if (source === DocumentsSource) {
    return "Mencari bagian dokumen yang relevan, lalu menunggu jawaban…";
  }
  const info = find(sources, source);
  return info?.system
    ? `Model menentukan ${dataOf(info)} yang perlu diambil dari ${info.system}…`
    : "Menunggu jawaban pertama dari model…";
}

/** The same for a screen reader, in a few words. */
export function waitingAnnouncement(sources: AnswerSourceDto[], source: AnswerSource | null): string {
  if (source === DocumentsSource) {
    return "Mencari di dokumen.";
  }
  const info = source === null ? undefined : find(sources, source);
  return info?.system ? `Mengambil ${dataOf(info)}.` : "Menunggu jawaban.";
}

/** "data" with the source's name, or just "data" when the source is named after its system: that is said after it already. */
function dataOf(source: AnswerSourceDto): string {
  return source.label === source.system ? "data" : `data ${source.label.toLowerCase()}`;
}

function find(sources: AnswerSourceDto[], id: AnswerSource): AnswerSourceDto | undefined {
  return sources.find((source) => source.id === id);
}
