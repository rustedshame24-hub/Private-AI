import type { KnowledgeDocumentDto } from "./api-types.ts";
import { createHttp } from "./http.ts";

/** The form field the API reads the file from. */
const FileField = "file";

/** Calls /api/knowledge: the documents the AI may answer from. */
export interface KnowledgeApi {
  /** Newest upload first. */
  listDocuments(): Promise<KnowledgeDocumentDto[]>;
  /** Resolves when the text is extracted and stored (status "processing"); indexing goes on in the background. */
  uploadDocument(file: File): Promise<KnowledgeDocumentDto>;
  deleteDocument(id: string): Promise<void>;
}

export function createKnowledgeApi(baseUrl: string, fetchImpl: typeof fetch = fetch): KnowledgeApi {
  const { sendOk, getJson } = createHttp(baseUrl, fetchImpl);
  const documentsPath = "/api/knowledge/documents";

  return {
    listDocuments: () => getJson<KnowledgeDocumentDto[]>(documentsPath),

    async uploadDocument(file) {
      // No Content-Type header: the browser sets multipart/form-data with its boundary itself.
      const form = new FormData();
      form.append(FileField, file, file.name);
      const response = await sendOk(documentsPath, { method: "POST", body: form });
      return (await response.json()) as KnowledgeDocumentDto;
    },

    async deleteDocument(id) {
      await sendOk(`${documentsPath}/${encodeURIComponent(id)}`, { method: "DELETE" });
    },
  };
}
