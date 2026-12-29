import type { KnowledgeDocumentDto, KnowledgeIndexDto } from "./api-types.ts";
import { createHttp } from "./http.ts";

/** The form field the API reads the file from. */
const FileField = "file";

/**
 * What a file is next to a document that is already there: a newer version of it, or a document of its own that may have the
 * same name.
 */
export type UploadChoice = { replaces: string } | { keepBoth: true };

/** Calls /api/knowledge: the documents the AI may answer from. */
export interface KnowledgeApi {
  /** Newest upload first. */
  listDocuments(): Promise<KnowledgeDocumentDto[]>;
  /**
   * Resolves when the text is extracted and stored (status "processing"); indexing goes on in the background. Without a choice,
   * a file with the name of a document in force is refused with code SameFileName.
   */
  uploadDocument(file: File, choice?: UploadChoice | null): Promise<KnowledgeDocumentDto>;
  deleteDocument(id: string): Promise<void>;
  getIndex(): Promise<KnowledgeIndexDto>;
}

export function createKnowledgeApi(baseUrl: string, fetchImpl: typeof fetch = fetch): KnowledgeApi {
  const { sendOk, getJson } = createHttp(baseUrl, fetchImpl);
  const documentsPath = "/api/knowledge/documents";

  return {
    listDocuments: () => getJson<KnowledgeDocumentDto[]>(documentsPath),

    async uploadDocument(file, choice = null) {
      // No Content-Type header: the browser sets multipart/form-data with its boundary itself.
      const form = new FormData();
      form.append(FileField, file, file.name);
      for (const [field, value] of Object.entries(choice ?? {})) {
        form.append(field, String(value)); // the fields of the form have the names of the choice
      }
      const response = await sendOk(documentsPath, { method: "POST", body: form });
      return (await response.json()) as KnowledgeDocumentDto;
    },

    async deleteDocument(id) {
      await sendOk(`${documentsPath}/${encodeURIComponent(id)}`, { method: "DELETE" });
    },

    getIndex: () => getJson<KnowledgeIndexDto>("/api/knowledge/index"),
  };
}
