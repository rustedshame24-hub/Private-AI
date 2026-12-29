import type { KnowledgeDocumentDto, KnowledgeIndexDto } from "./api-types.ts";
import { describeError, type ErrorText } from "./error-messages.ts";
import { ApiError } from "./http.ts";
import { formatDateTime, formatFileSize } from "./format.ts";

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
    case "replaced":
      return "Diganti, tidak dicari lagi";
  }
}

/** How many documents are listed, with the replaced ones apart: "3 dokumen, 1 versi lama". */
export function countText(documents: KnowledgeDocumentDto[]): string {
  const replaced = documents.filter((document) => document.status === "replaced").length;
  const current = `${documents.length - replaced} dokumen`;
  return replaced === 0 ? current : `${current}, ${replaced} versi lama`;
}

/** Its version, for a document that has more than one: an ordinary document has no need of "versi 1". */
export function versionText(document: KnowledgeDocumentDto): string | null {
  return document.version > 1 || document.status === "replaced" ? `versi ${document.version}` : null;
}

/** Whether a newer version may be uploaded: only for a document in force, and one at a time. */
export function canGetNewVersion(document: KnowledgeDocumentDto, documents: KnowledgeDocumentDto[]): boolean {
  return document.status === "ready" && !documents.some((other) => other.replacesId === document.id && other.status === "processing");
}

/** Deleting the newest version does not bring the older one back, which the user should know before doing it. */
export function deleteQuestion(document: KnowledgeDocumentDto): string {
  return document.version > 1 && document.status === "ready"
    ? `Hapus versi ${document.version}? Versi lamanya tetap tidak dicari.`
    : "Hapus dokumen ini?";
}

/** What the user is asked when a file has the name of a document that is already there. */
export interface SameNameQuestion {
  /** The document with that name. */
  documentId: string;
  title: string;
  detail: string;
  /** False while that document is still being processed: only a document that is ready can get a newer version. */
  canReplace: boolean;
}

/** The question for an upload that was refused only because of its name; null for any other failure. */
export function sameNameQuestion(error: unknown): SameNameQuestion | null {
  if (!(error instanceof ApiError) || error.code !== "SameFileName") {
    return null;
  }
  const { documentId, fileName, status, version, uploadedAt } = error.extensions;
  const canReplace = status === "ready";
  return {
    documentId: String(documentId),
    title: `“${String(fileName)}” sudah ada: versi ${String(version)}, diunggah ${formatDateTime(String(uploadedAt))}.`,
    detail: canReplace
      ? "File ini versi barunya, atau dokumen lain yang namanya kebetulan sama?"
      : "Dokumen itu masih diproses. Kalau file ini versi barunya, unggah lagi setelah dokumen itu siap.",
    canReplace,
  };
}

/** What to say about the search index; null when it is in order. */
export function describeIndex(index: KnowledgeIndexDto): ErrorText | null {
  if (index.state === "ready") {
    return null;
  }
  const meanwhile = index.searchable
    ? "Sementara itu dokumen tetap bisa dicari dengan indeks yang lama."
    : "Dokumen belum bisa dicari sampai indeksnya selesai.";
  if (index.state === "waiting") {
    return { title: `Indeks pencarian belum bisa dibuat, dan dicoba lagi otomatis. ${meanwhile}`, detail: index.problem };
  }
  const progress = index.documentsTotal > 0 ? `: ${index.documentsDone} dari ${index.documentsTotal} dokumen` : "";
  return { title: `Indeks pencarian sedang dibuat${progress}.`, detail: meanwhile };
}

/** Upload failures in plain Indonesian; anything not specific to uploads gets the general message. */
export function describeUploadError(error: unknown, fileName: string): ErrorText {
  if (!(error instanceof ApiError)) {
    return describeError(error);
  }

  if (error.code === "DuplicateDocument") {
    const existing = typeof error.extensions.fileName === "string" ? error.extensions.fileName : "dokumen lain";
    if (error.extensions.status === "replaced") {
      return {
        title: `Isi “${fileName}” sama dengan versi lama “${existing}” yang sudah diganti.`,
        detail: "Kalau versi itu memang mau dipakai lagi, hapus dulu dari daftar, lalu unggah filenya.",
      };
    }
    return {
      title: existing === fileName ? `“${fileName}” sudah ada di pengetahuan.` : `“${fileName}” sudah ada di pengetahuan sebagai “${existing}”.`,
      detail: "Isinya sama persis. Hapus dokumen itu dulu kalau ingin mengunggahnya lagi.",
    };
  }
  if (error.code === "DocumentNotReplaceable") {
    return {
      title: `“${fileName}” tidak bisa dijadikan versi baru.`,
      detail: "Dokumen yang mau diganti sudah dihapus atau diganti, atau versi barunya masih diproses. Lihat statusnya di daftar.",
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
