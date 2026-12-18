import { createChatApi } from "./chat-api.ts";
import { createKnowledgeApi } from "./knowledge-api.ts";
import { apiBaseUrl } from "./config.ts";

/** The API clients the UI uses. */
export const chatApi = createChatApi(apiBaseUrl);
export const knowledgeApi = createKnowledgeApi(apiBaseUrl);
