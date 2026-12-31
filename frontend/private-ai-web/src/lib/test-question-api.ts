import type { CreateTestQuestionRequest, TestQuestionDto } from "./api-types.ts";
import { createHttp } from "./http.ts";

/** The most the API gives at once. */
const ListLimit = 200;

/** Calls /api/test-questions: the questions that are asked again after a change. */
export interface TestQuestionApi {
  /** Latest first. */
  list(): Promise<TestQuestionDto[]>;
  /** Also takes the answer it is made of off the list of reviews. */
  create(request: CreateTestQuestionRequest): Promise<void>;
  remove(id: string): Promise<void>;
}

export function createTestQuestionApi(baseUrl: string, fetchImpl: typeof fetch = fetch): TestQuestionApi {
  const { sendOk, getJson } = createHttp(baseUrl, fetchImpl);
  const path = "/api/test-questions";

  return {
    list: () => getJson<TestQuestionDto[]>(`${path}?limit=${ListLimit}`),

    async create(request) {
      await sendOk(path, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(request) });
    },

    async remove(id) {
      await sendOk(`${path}/${encodeURIComponent(id)}`, { method: "DELETE" });
    },
  };
}
