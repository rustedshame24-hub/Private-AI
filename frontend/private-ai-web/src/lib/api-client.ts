import { createChatApi } from "./chat-api.ts";
import { createKnowledgeApi } from "./knowledge-api.ts";
import { createMemoryApi } from "./memory-api.ts";
import { createReviewApi } from "./review-api.ts";
import { createTestQuestionApi } from "./test-question-api.ts";
import { apiBaseUrl } from "./config.ts";

/** The API clients the UI uses. */
export const chatApi = createChatApi(apiBaseUrl);
export const knowledgeApi = createKnowledgeApi(apiBaseUrl);
export const memoryApi = createMemoryApi(apiBaseUrl);
export const reviewApi = createReviewApi(apiBaseUrl);
export const testQuestionApi = createTestQuestionApi(apiBaseUrl);
