import type { MessageRatingDto, RatingReason } from "./api-types.ts";

/** What users said was wrong with a reply, while the chat asked for it. */
const ratingReasons: { code: RatingReason; label: string }[] = [
  { code: "wrongSource", label: "Sumbernya salah" },
  { code: "wrongData", label: "Angka atau datanya salah" },
  { code: "notAnswered", label: "Tidak menjawab pertanyaan" },
  { code: "other", label: "Lainnya" },
];

/** What the user added to "Salah", e.g. "Sumbernya salah. Yang benar: 14 hari."; null when nothing. */
export function describeWhatIsWrong(rating: MessageRatingDto | null): string | null {
  if (rating?.verdict !== "wrong") {
    return null;
  }
  const reason = ratingReasons.find(({ code }) => code === rating.reason);
  const said = [reason && `${reason.label}.`, rating.correction && `Yang benar: ${rating.correction}`].filter(Boolean);
  return said.length === 0 ? null : said.join(" ");
}
