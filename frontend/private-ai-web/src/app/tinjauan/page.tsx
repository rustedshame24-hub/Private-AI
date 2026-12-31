import type { Metadata } from "next";
import { ReviewPage } from "@/components/review-page";

export const metadata: Metadata = {
  title: "Tinjauan – Private AI",
  description: "Jawaban yang salah atau bermasalah, dan cara jawabannya dibuat.",
};

export default function Reviews() {
  return <ReviewPage />;
}
