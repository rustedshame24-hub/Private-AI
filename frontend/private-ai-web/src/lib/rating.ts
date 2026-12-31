import type { MessageRatingDto, RatingReason } from "./api-types.ts";
import type { ChatMessage } from "./chat-state.ts";

/** Longest correction the API accepts (MessageRating.MaxCorrectionLength). */
export const MaxCorrectionLength = 2_000;

/** What can be wrong with a reply, in the order to show them. */
export const ratingReasons: { code: RatingReason; label: string }[] = [
  { code: "wrongSource", label: "Sumbernya salah" },
  { code: "wrongData", label: "Angka atau datanya salah" },
  { code: "notAnswered", label: "Tidak menjawab pertanyaan" },
  { code: "other", label: "Lainnya" },
];

/** Whether the user can say if a message is right: only a reply that is saved, and not one that asks which question was meant. */
export function canRate(message: Pick<ChatMessage, "role" | "state" | "choices">): boolean {
  return message.role === "assistant" && message.state === "saved" && message.choices === null;
}

/** What the user added to "Salah", e.g. "Sumbernya salah. Yang benar: 14 hari."; null when nothing. */
export function describeWhatIsWrong(rating: MessageRatingDto | null): string | null {
  if (rating?.verdict !== "wrong") {
    return null;
  }
  const reason = ratingReasons.find(({ code }) => code === rating.reason);
  const said = [reason && `${reason.label}.`, rating.correction && `Yang benar: ${rating.correction}`].filter(Boolean);
  return said.length === 0 ? null : said.join(" ");
}
