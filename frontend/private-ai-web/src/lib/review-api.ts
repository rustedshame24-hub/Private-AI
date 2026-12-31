import type { ReviewDecision, ReviewDto, ReviewListDto, ReviewReason } from "./api-types.ts";
import { createHttp } from "./http.ts";

/** Calls /api/reviews: the answers that went wrong. */
export interface ReviewApi {
  /** Those still to be looked at, latest question first; with a reason, only those with it. */
  list(reason: ReviewReason | null): Promise<ReviewListDto>;
  get(questionId: string): Promise<ReviewDto>;
  /** Takes an answer off the list. */
  decide(questionId: string, decision: ReviewDecision): Promise<void>;
}

export function createReviewApi(baseUrl: string, fetchImpl: typeof fetch = fetch): ReviewApi {
  const { sendOk, getJson } = createHttp(baseUrl, fetchImpl);
  const reviewsPath = "/api/reviews";

  return {
    list: (reason) => getJson<ReviewListDto>(reason === null ? reviewsPath : `${reviewsPath}?reason=${encodeURIComponent(reason)}`),
    get: (questionId) => getJson<ReviewDto>(`${reviewsPath}/${encodeURIComponent(questionId)}`),

    async decide(questionId, decision) {
      await sendOk(`${reviewsPath}/${encodeURIComponent(questionId)}/decision`, {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ decision }),
      });
    },
  };
}
