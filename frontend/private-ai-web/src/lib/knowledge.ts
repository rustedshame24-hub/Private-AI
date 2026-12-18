import type { KnowledgeDocumentDto } from "./api-types.ts";
import { describeError, type ErrorText } from "./error-messages.ts";
import { ApiError } from "./http.ts";
import { formatFileSize } from "./format.ts";

/** Same as Knowledge:MaxUploadBytes in the API's appsettings.json. The API checks again; this only answers sooner. */
export const MaxUploadBytes = 20 * 1024 * 1024;

/** The formats the API reads (DocumentFileTypes.cs). */
export const AcceptedExtensions = [".pdf", ".docx", ".txt", ".md", ".markdown"];

const HttpBadRequest = 400;
const HttpForbidden = 403;
const HttpPayloadTooLarge = 413;
const HttpUnsupportedMediaType = 415;

const unsupportedType = "Jenis file tidak didukung. Pilih PDF, DOCX, TXT, atau Markdown.";
const tooBig = `File terlalu besar. Maksimal ${formatFileSize(MaxUploadBytes)}.`;

/** Why the file cannot be uploaded, or null when it may be sent. */
export function checkUpload(file: { name: string; size: number }): string | null {
  const dot = file.name.lastIndexOf(".");
  const extension = dot === -1 ? "" : file.name.slice(dot).toLowerCase();
  if (!AcceptedExtensions.includes(extension)) {
    return unsupportedType;
  }
  if (file.size === 0) {
    return "File kosong.";
  }
  return file.size > MaxUploadBytes ? tooBig : null;
}

/** True while a document is still being indexed, so the list should be refreshed until it is done. */
export function isIndexing(documents: KnowledgeDocumentDto[]): boolean {
  return documents.some((document) => document.status === "processing");
}

export function statusText(document: KnowledgeDocumentDto): string {
  switch (document.status) {
    case "processing":
      return "Diproses…";
    case "ready":
      return `Siap, ${document.chunkCount} potongan`;
    case "failed":
      return "Gagal";
  }
}

/** Upload failures in plain Indonesian; anything not specific to uploads gets the general message. */
export function describeUploadError(error: unknown, fileName: string): ErrorText {
  if (!(error instanceof ApiError)) {
    return describeError(error);
  }

  if (error.code === "DuplicateDocument") {
    const existing = typeof error.extensions.fileName === "string" ? error.extensions.fileName : "dokumen lain";
    return {
      title: existing === fileName ? `“${fileName}” sudah ada di pengetahuan.` : `“${fileName}” sudah ada di pengetahuan sebagai “${existing}”.`,
      detail: "Isinya sama persis. Hapus dokumen itu dulu kalau ingin mengunggahnya lagi.",
    };
  }
  if (error.code === "UnreadableDocument") {
    return { title: `“${fileName}” tidak bisa dibaca.`, detail: error.detail };
  }
  if (error.status === HttpPayloadTooLarge) {
    return { title: tooBig, detail: error.detail };
  }
  if (error.status === HttpUnsupportedMediaType) {
    return { title: unsupportedType, detail: error.detail };
  }
  if (error.status === HttpForbidden) {
    return {
      title: "Upload ditolak: alamat halaman ini tidak terdaftar di Cors:AllowedOrigins milik API.",
      detail: error.detail,
    };
  }

  const reasons = Object.values(error.fieldErrors).flat();
  if (error.status === HttpBadRequest && reasons.length > 0) {
    return { title: `“${fileName}” ditolak.`, detail: reasons.join(" ") };
  }

  return describeError(error);
}
