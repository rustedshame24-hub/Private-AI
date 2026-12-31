import type { AnswerSourceDto, CreateTestQuestionRequest, MistakeDto, ReviewDto, TestQuestionDto, TestQuestionResultDto } from "./api-types.ts";
import { failureText, sourceLabel } from "./review.ts";

/** What the API accepts (TestQuestion.cs). */
export const MaxQuestionLength = 8_000;
export const MaxPhrases = 20;
const MaxPhraseLength = 200;

/** What is typed in the form. The words are one per line. */
export interface TestQuestionDraft {
  question: string;
  before: string;
  /** An id, or "" while none is chosen. */
  source: string;
  mustBeNotFound: boolean;
  mustSay: string;
  mustNotSay: string;
}

/** The form as it opens: what was asked, and where it was answered from. */
export function draftFrom({ item, trace, goesOnFrom }: ReviewDto, sources: AnswerSourceDto[]): TestQuestionDraft {
  return {
    question: trace?.messageKind === "choice" && trace.question ? trace.question : item.question,
    before: goesOnFrom ?? "",
    source: sources.some(({ id }) => id === item.source) ? item.source! : "",
    mustBeNotFound: false,
    mustSay: "",
    mustNotSay: "",
  };
}

/** Why the form cannot be saved yet; null when it can. */
export function problemWith(draft: TestQuestionDraft): string | null {
  if (draft.question.trim() === "") {
    return "Tulis pertanyaannya dulu.";
  }
  if (draft.source === "") {
    return "Pilih sumber yang benar.";
  }
  for (const phrases of [mustSayOf(draft), linesOf(draft.mustNotSay)]) {
    if (phrases.length > MaxPhrases) {
      return `Paling banyak ${MaxPhrases} baris di setiap kolom.`;
    }
    if (phrases.some((phrase) => phrase.length > MaxPhraseLength)) {
      return `Setiap baris paling panjang ${MaxPhraseLength} karakter.`;
    }
    if (phrases.some((phrase) => !/[\p{L}\p{N}]/u.test(phrase))) {
      return "Setiap baris harus berisi huruf atau angka.";
    }
  }
  return null;
}

export function toRequest(questionId: string, draft: TestQuestionDraft): CreateTestQuestionRequest {
  return {
    questionId,
    question: draft.question.trim(),
    before: draft.before.trim() || null,
    source: draft.source,
    mustBeNotFound: draft.mustBeNotFound,
    mustSay: mustSayOf(draft),
    mustNotSay: linesOf(draft.mustNotSay),
  };
}

const relativeDate =
  /\b(?:kemarin|besok|lusa|hari ini|(?:minggu|bulan|tahun) (?:ini|lalu|kemarin|depan)|\d+ (?:hari|minggu|bulan|tahun) (?:terakhir|ke belakang))\b/i;

/** The first words that mean another date later on, so that the right answer changes; null when there are none. */
export function relativeDateIn(text: string): string | null {
  return relativeDate.exec(text)?.[0] ?? null;
}

/** What the right answer has, one sentence per line. */
export function describeExpected(question: TestQuestionDto, sources: AnswerSourceDto[]): string[] {
  return [
    `Dijawab dari ${sourceLabel(sources, question.source)}.`,
    question.mustBeNotFound && "Harus dijawab tidak ditemukan.",
    question.mustSay.length > 0 && `Harus ada: ${listed(question.mustSay)}.`,
    question.mustNotSay.length > 0 && `Tidak boleh ada: ${listed(question.mustNotSay)}.`,
  ].filter((line) => line !== false);
}

/** e.g. "Salah", or "2 dari 3 benar" when it was asked more than once and not always answered the same. */
export function describeScore({ right, asked }: TestQuestionResultDto): string {
  if (right === asked) {
    return "Benar";
  }
  return right === 0 ? "Salah" : `${right} dari ${asked} benar`;
}

/** What was wrong with the answer, in one sentence; null when nothing was. */
export function describeMistakes(mistakes: MistakeDto[], sources: AnswerSourceDto[]): string | null {
  if (mistakes.length === 0) {
    return null;
  }
  const said = mistakes.map((mistake) => describeMistake(mistake, sources)).join(", dan ");
  return `Jawabannya ${said}.`;
}

function describeMistake({ kind, detail }: MistakeDto, sources: AnswerSourceDto[]): string {
  switch (kind) {
    case "wrongSource":
      return detail ? `diambil dari ${sourceLabel(sources, detail)}` : "tidak punya sumber";
    case "missingWords":
      return `tidak menyebut ${quoted(detail ?? "")}`;
    case "forbiddenWords":
      return `menyebut ${quoted(detail ?? "")}`;
    case "notFound":
      return "tidak ditemukan, padahal ada";
    case "shouldBeNotFound":
      return "tidak mengatakan bahwa datanya tidak ditemukan";
    case "askedBack":
      return "berupa pertanyaan balik";
    case "noAnswer":
      return `tidak ada: ${failureText(detail ?? "")}`;
  }
}

/** e.g. "“4 jam” atau “empat jam”, dan “Budi”". */
function listed(phrases: string[]): string {
  return phrases.map(quoted).join(", dan ");
}

/** "a/b" as "“a” atau “b”". */
export function quoted(phrase: string): string {
  return phrase
    .split("/")
    .map((either) => either.trim())
    .filter(Boolean)
    .map((either) => `“${either}”`)
    .join(" atau ");
}

function mustSayOf(draft: TestQuestionDraft): string[] {
  return draft.mustBeNotFound ? [] : linesOf(draft.mustSay);
}

function linesOf(text: string): string[] {
  return text
    .split("\n")
    .map((line) => line.trim())
    .filter(Boolean);
}
