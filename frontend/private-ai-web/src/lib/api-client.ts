import { createChatApi } from "./chat-api.ts";
import { apiBaseUrl } from "./config.ts";

/** The one API client the UI uses. */
export const chatApi = createChatApi(apiBaseUrl);
