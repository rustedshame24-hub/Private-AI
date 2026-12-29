"use client";

import Link from "next/link";
import { useCallback, useEffect, useRef, useState, type DragEvent, type ReactNode } from "react";
import type { KnowledgeDocumentDto, KnowledgeIndexDto } from "@/lib/api-types";
import { knowledgeApi } from "@/lib/api-client";
import type { ErrorText } from "@/lib/error-messages";
import {
  AcceptedExtensions,
  canGetNewVersion,
  checkUpload,
  countText,
  deleteQuestion,
  describeIndex,
  describeUploadError,
  isIndexing,
  MaxUploadBytes,
  sameNameQuestion,
  statusText,
  versionText,
  type SameNameQuestion,
} from "@/lib/knowledge";
import type { UploadChoice } from "@/lib/knowledge-api";
import { formatDateTime, formatFileSize } from "@/lib/format";
import { ErrorBanner } from "./error-banner";

/** While a document or the whole index is being made, the list is asked again this often. */
const IndexingPollMs = 2_000;

interface Upload {
  key: string;
  file: File;
  /** What the user said the file is; null when nothing had to be said. */
  choice: UploadChoice | null;
  progress: UploadProgress;
}

type UploadProgress =
  | { state: "uploading" }
  | { state: "accepted" }
  /** The name is taken: the file waits until the user says what it is. */
  | { state: "asking"; question: SameNameQuestion }
  | { state: "refused"; problem: ErrorText };

const kindNames: Record<KnowledgeDocumentDto["kind"], string> = {
  pdf: "PDF",
  word: "Word",
  text: "Teks",
  markdown: "Markdown",
};

/** /pengetahuan: upload documents and newer versions of them, follow their indexing, delete them. */
export function KnowledgePage() {
  const [documents, setDocuments] = useState<KnowledgeDocumentDto[] | null>(null);
  const [index, setIndex] = useState<KnowledgeIndexDto | null>(null);
  const [uploads, setUploads] = useState<Upload[]>([]);
  const [error, setError] = useState<unknown>(null);

  const refresh = useCallback(() => {
    knowledgeApi.listDocuments().then(setDocuments, setError);
    knowledgeApi.getIndex().then(setIndex, setError);
  }, []);

  useEffect(refresh, [refresh]);

  const indexing = (documents !== null && isIndexing(documents)) || (index !== null && index.state !== "ready");
  useEffect(() => {
    if (!indexing) {
      return;
    }
    const timer = setInterval(refresh, IndexingPollMs);
    return () => clearInterval(timer);
  }, [indexing, refresh]);

  const update = (key: string, change: Partial<Upload>) =>
    setUploads((current) => current.map((upload) => (upload.key === key ? { ...upload, ...change } : upload)));

  const send = async (key: string, file: File, choice: UploadChoice | null) => {
    update(key, { choice, progress: { state: "uploading" } });
    try {
      await knowledgeApi.uploadDocument(file, choice);
      update(key, { progress: { state: "accepted" } });
    } catch (failure) {
      const question = sameNameQuestion(failure);
      update(key, {
        progress: question ? { state: "asking", question } : { state: "refused", problem: describeUploadError(failure, file.name) },
      });
    }
    refresh();
  };

  // One file after another: each is read and checked by the API before the next one is sent.
  const uploadAll = async (files: File[], choice: UploadChoice | null = null) => {
    const queued = files.map((file): Upload => {
      const refusal = checkUpload(file);
      const progress: UploadProgress = refusal
        ? { state: "refused", problem: { title: `“${file.name}”: ${refusal}`, detail: null } }
        : { state: "uploading" };
      return { key: crypto.randomUUID(), file, choice, progress };
    });
    setUploads((current) => [...queued, ...current]);

    for (const { key, file, progress } of queued) {
      if (progress.state === "uploading") {
        await send(key, file, choice);
      }
    }
  };

  const remove = async (id: string) => {
    try {
      await knowledgeApi.deleteDocument(id);
    } catch (failure) {
      setError(failure);
    } finally {
      refresh();
    }
  };

  return (
    <main className="min-h-dvh">
      <div className="mx-auto w-full max-w-[60rem] px-5 py-8 md:px-8">
        <Link href="/" className="text-[0.875rem] font-semibold text-accent underline-offset-2 hover:underline">
          Kembali ke chat
        </Link>
        <h1 className="mt-6 font-display text-[2.25rem] leading-[1.1] font-semibold tracking-tight md:text-[2.75rem]">Pengetahuan</h1>
        <p className="mt-3 max-w-[62ch] text-[1.0625rem] leading-relaxed text-muted">
          Dokumen di sini dipakai saat sumber jawaban <strong className="font-semibold text-ink">Dokumen</strong> dipilih di chat.
          Teksnya disimpan di PostgreSQL dan indeks pencariannya di Qdrant, keduanya di komputer ini.
        </p>

        <IndexNotice index={index} />
        <UploadZone onFiles={(files) => uploadAll(files)} />
        {uploads.length > 0 && (
          <UploadResults
            uploads={uploads}
            onAnswer={(upload, choice) => send(upload.key, upload.file, choice)}
            onCancel={(upload) => setUploads((current) => current.filter((other) => other.key !== upload.key))}
            onClear={() => setUploads([])}
          />
        )}

        {error !== null && (
          <div className="mt-6">
            <ErrorBanner error={error} onDismiss={() => setError(null)} />
          </div>
        )}

        <DocumentTable documents={documents} onNewVersion={(id, files) => uploadAll(files, { replaces: id })} onDelete={remove} />
      </div>
    </main>
  );
}

/** Shown only while the search index is being made, or cannot be. */
function IndexNotice({ index }: { index: KnowledgeIndexDto | null }) {
  const notice = index && describeIndex(index);
  return (
    <div role="status">
      {notice && (
        <div className="mt-6 rounded-md bg-accent-wash px-4 py-3 text-[0.9375rem]">
          <p className="font-semibold">{notice.title}</p>
          {notice.detail && <p className="mt-0.5 text-[0.8125rem] break-words text-muted">{notice.detail}</p>}
        </div>
      )}
    </div>
  );
}

/** A button that opens the browser's file picker. */
function FileButton({
  children,
  className,
  label,
  multiple = false,
  onFiles,
}: {
  children: ReactNode;
  className: string;
  /** What a screen reader says, when the text of the button is not enough. */
  label?: string;
  multiple?: boolean;
  onFiles: (files: File[]) => void;
}) {
  const inputRef = useRef<HTMLInputElement>(null);

  return (
    <>
      <button type="button" onClick={() => inputRef.current?.click()} aria-label={label} className={className}>
        {children}
      </button>
      <input
        ref={inputRef}
        type="file"
        multiple={multiple}
        accept={AcceptedExtensions.join(",")}
        tabIndex={-1}
        aria-hidden="true"
        onChange={(event) => {
          onFiles(Array.from(event.target.files ?? []));
          event.target.value = ""; // so choosing the same file again still uploads it
        }}
        className="sr-only"
      />
    </>
  );
}

function UploadZone({ onFiles }: { onFiles: (files: File[]) => void }) {
  const [dragging, setDragging] = useState(false);

  const onDragOver = (event: DragEvent) => {
    event.preventDefault();
    setDragging(true);
  };

  const onDrop = (event: DragEvent) => {
    event.preventDefault();
    setDragging(false);
    onFiles(Array.from(event.dataTransfer.files));
  };

  return (
    <div
      onDragOver={onDragOver}
      onDragLeave={() => setDragging(false)}
      onDrop={onDrop}
      className={`mt-8 rounded-md border-2 border-dashed px-6 py-8 transition-colors motion-reduce:transition-none ${
        dragging ? "border-accent bg-accent-wash" : "border-rule bg-shelf"
      }`}
    >
      <p className="font-display text-[1.25rem] font-semibold tracking-tight">Tarik file ke sini untuk mengunggah</p>
      <p className="mt-1 text-[0.9375rem] text-muted">
        PDF, Word (DOCX), teks, atau Markdown, maksimal {formatFileSize(MaxUploadBytes)} per file. Teksnya dibaca dulu, lalu diindeks
        di latar belakang.
      </p>
      <FileButton
        multiple
        onFiles={onFiles}
        className="mt-4 rounded-md bg-accent px-4 py-2 text-[0.9375rem] font-semibold text-accent-ink hover:opacity-90"
      >
        Pilih file
      </FileButton>
    </div>
  );
}

function UploadResults({
  uploads,
  onAnswer,
  onCancel,
  onClear,
}: {
  uploads: Upload[];
  onAnswer: (upload: Upload, choice: UploadChoice) => void;
  onCancel: (upload: Upload) => void;
  onClear: () => void;
}) {
  const busy = uploads.some(({ progress }) => progress.state === "uploading" || progress.state === "asking");

  return (
    <section aria-label="Hasil unggahan" className="mt-4">
      <ul className="space-y-2" aria-live="polite">
        {uploads.map((upload) => (
          <li
            key={upload.key}
            className={`rounded-md px-4 py-2.5 text-[0.9375rem] ${upload.progress.state === "refused" ? "bg-alert-wash text-alert" : "bg-accent-wash"}`}
          >
            <UploadResult upload={upload} onAnswer={(choice) => onAnswer(upload, choice)} onCancel={() => onCancel(upload)} />
          </li>
        ))}
      </ul>
      {!busy && (
        <button type="button" onClick={onClear} className="mt-2 text-[0.8125rem] text-muted underline-offset-2 hover:underline">
          Sembunyikan hasil unggahan
        </button>
      )}
    </section>
  );
}

function UploadResult({
  upload: { file, choice, progress },
  onAnswer,
  onCancel,
}: {
  upload: Upload;
  onAnswer: (choice: UploadChoice) => void;
  onCancel: () => void;
}) {
  switch (progress.state) {
    case "refused":
      return (
        <>
          <p className="font-semibold break-words">{progress.problem.title}</p>
          {progress.problem.detail && <p className="mt-0.5 text-[0.8125rem] break-words opacity-90">{progress.problem.detail}</p>}
        </>
      );
    case "asking":
      return (
        <>
          <p className="font-semibold break-words">{progress.question.title}</p>
          <p className="mt-0.5">{progress.question.detail}</p>
          <p className="mt-2 flex flex-wrap gap-x-4 gap-y-2">
            {progress.question.canReplace && (
              <button type="button" onClick={() => onAnswer({ replaces: progress.question.documentId })} className={answerButton}>
                Versi baru
              </button>
            )}
            <button type="button" onClick={() => onAnswer({ keepBoth: true })} className={answerButton}>
              Dokumen lain
            </button>
            <button type="button" onClick={onCancel} className={answerButton}>
              Batal unggah
            </button>
          </p>
        </>
      );
    default:
      return (
        <p>
          <span className="font-semibold break-words">{file.name}</span>
          <span className="text-muted">: {progressNote(progress.state, choice)}</span>
        </p>
      );
  }
}

const answerButton = "font-semibold text-accent underline-offset-2 hover:underline";

function progressNote(state: "uploading" | "accepted", choice: UploadChoice | null): string {
  if (state === "uploading") {
    return "Mengunggah dan membaca teks…";
  }
  return choice && "replaces" in choice
    ? "Diterima sebagai versi baru. Versi lama tetap dipakai sampai versi ini siap."
    : "Diterima. Sedang diindeks, lihat statusnya di daftar.";
}

function DocumentTable({
  documents,
  onNewVersion,
  onDelete,
}: {
  documents: KnowledgeDocumentDto[] | null;
  onNewVersion: (id: string, files: File[]) => void;
  onDelete: (id: string) => void;
}) {
  if (documents === null) {
    return <p className="mt-10 text-muted">Memuat daftar dokumen…</p>;
  }

  if (documents.length === 0) {
    return (
      <p className="mt-10 max-w-[60ch] text-muted">
        Belum ada dokumen. Unggah satu, misalnya SOP atau kebijakan perusahaan versi dummy, lalu tanyakan isinya di chat dengan sumber
        jawaban Dokumen.
      </p>
    );
  }

  return (
    <div className="mt-10 overflow-x-auto">
      <table className="w-full border-collapse text-left text-[0.9375rem]">
        <caption className="mb-3 text-left font-display text-[1.25rem] font-semibold tracking-tight">
          {countText(documents)}
        </caption>
        <thead>
          <tr className="border-b border-rule text-[0.8125rem] text-muted">
            <th scope="col" className="py-2 pr-4 font-normal">
              Dokumen
            </th>
            <th scope="col" className="py-2 pr-4 font-normal">
              Ukuran
            </th>
            <th scope="col" className="py-2 pr-4 font-normal">
              Status
            </th>
            <th scope="col" className="py-2 pr-4 font-normal">
              Diunggah
            </th>
            <th scope="col" className="py-2 font-normal">
              <span className="sr-only">Tindakan</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {documents.map((document) => (
            <DocumentRow
              key={document.id}
              document={document}
              onNewVersion={canGetNewVersion(document, documents) ? (files) => onNewVersion(document.id, files) : null}
              onDelete={() => onDelete(document.id)}
            />
          ))}
        </tbody>
      </table>
    </div>
  );
}

const statusColors: Record<KnowledgeDocumentDto["status"], string> = {
  processing: "text-accent",
  ready: "text-ink",
  failed: "text-alert",
  replaced: "text-muted",
};

const rowButton = "rounded px-2 py-0.5 text-[0.8125rem] text-muted";

function DocumentRow({
  document,
  onNewVersion,
  onDelete,
}: {
  document: KnowledgeDocumentDto;
  /** Null when the document cannot get a newer version now. */
  onNewVersion: ((files: File[]) => void) | null;
  onDelete: () => void;
}) {
  const [confirming, setConfirming] = useState(false);
  const version = versionText(document);

  return (
    <tr className="border-b border-rule align-top">
      <td className="py-3 pr-4">
        <p className={`font-semibold break-all ${document.status === "replaced" ? "text-muted" : ""}`}>{document.fileName}</p>
        <p className="text-[0.8125rem] text-muted">
          {kindNames[document.kind]}
          {version && `, ${version}`}
        </p>
      </td>
      <td className="py-3 pr-4 whitespace-nowrap tabular-nums">{formatFileSize(document.sizeBytes)}</td>
      <td className={`py-3 pr-4 ${statusColors[document.status]}`}>
        <p className="whitespace-nowrap">{statusText(document)}</p>
        {document.failureReason && <p className="mt-0.5 max-w-[32ch] text-[0.8125rem] break-words">{document.failureReason}</p>}
      </td>
      <td className="py-3 pr-4 whitespace-nowrap text-muted tabular-nums">{formatDateTime(document.uploadedAt)}</td>
      <td className="py-3 pr-1 text-right whitespace-nowrap">
        {confirming ? (
          <span className="inline-flex items-baseline gap-3 text-[0.8125rem] text-alert">
            <span className="max-w-[28ch] text-left whitespace-normal">{deleteQuestion(document)}</span>
            <button type="button" onClick={onDelete} className="font-semibold underline-offset-2 hover:underline">
              Ya, hapus
            </button>
            <button type="button" autoFocus onClick={() => setConfirming(false)} className="font-semibold underline-offset-2 hover:underline">
              Batal
            </button>
          </span>
        ) : (
          <>
            {onNewVersion && (
              <FileButton onFiles={onNewVersion} label={`Unggah versi baru ${document.fileName}`} className={`${rowButton} hover:text-accent`}>
                Versi baru
              </FileButton>
            )}
            <button
              type="button"
              onClick={() => setConfirming(true)}
              aria-label={`Hapus dokumen ${document.fileName}`}
              className={`${rowButton} hover:text-alert`}
            >
              Hapus
            </button>
          </>
        )}
      </td>
    </tr>
  );
}
