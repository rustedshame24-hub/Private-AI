import type { ChangeNoteRequest, MemoriesDto, MemoryNoteDto, MemoryProposalDto, NoteSavedDto, SaveNoteRequest } from "./api-types.ts";
import { createHttp } from "./http.ts";

const NoContent = 204;

/** Calls /api/memories: what the user wants to be remembered. */
export interface MemoryApi {
  /** Every note, and whether notes and earlier conversations are used. */
  list(): Promise<MemoriesDto>;
  save(note: SaveNoteRequest): Promise<NoteSavedDto>;
  change(id: string, note: ChangeNoteRequest): Promise<MemoryNoteDto>;
  /** Deletes a note for good. */
  remove(id: string): Promise<void>;
  removeAll(): Promise<void>;
  /** Uses what is remembered or not; nothing is deleted. */
  turn(isOn: boolean): Promise<void>;
  /** Asks whether the user just said something worth remembering, for a reply that was just finished. Null is the usual answer. */
  propose(conversationId: string, replyId: string, signal: AbortSignal): Promise<MemoryProposalDto | null>;
  /** The user does not want this to be remembered, nor to be asked again. */
  ignore(proposalId: string): Promise<void>;
}

export function createMemoryApi(baseUrl: string, fetchImpl: typeof fetch = fetch): MemoryApi {
  const { sendOk, getJson } = createHttp(baseUrl, fetchImpl);
  const memoriesPath = "/api/memories";
  const proposalsPath = `${memoriesPath}/proposals`;
  const notePath = (id: string) => `${memoriesPath}/${encodeURIComponent(id)}`;
  const withBody = (method: "POST" | "PUT", body: unknown): RequestInit => ({
    method,
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });

  return {
    list: () => getJson<MemoriesDto>(memoriesPath),
    save: async (note) => (await (await sendOk(memoriesPath, withBody("POST", note))).json()) as NoteSavedDto,
    change: async (id, note) => (await (await sendOk(notePath(id), withBody("PUT", note))).json()) as MemoryNoteDto,

    async remove(id) {
      await sendOk(notePath(id), { method: "DELETE" });
    },

    async removeAll() {
      await sendOk(memoriesPath, { method: "DELETE" });
    },

    async turn(isOn) {
      await sendOk(`${memoriesPath}/settings`, withBody("PUT", { isOn }));
    },

    async propose(conversationId, replyId, signal) {
      const response = await sendOk(proposalsPath, { ...withBody("POST", { conversationId, replyId }), signal });
      return response.status === NoContent ? null : ((await response.json()) as MemoryProposalDto);
    },

    async ignore(proposalId) {
      await sendOk(`${proposalsPath}/${encodeURIComponent(proposalId)}`, { method: "DELETE" });
    },
  };
}
