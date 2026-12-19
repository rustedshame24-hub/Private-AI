"use client";

import Link from "next/link";
import { useCallback, useEffect, useRef, useState, type DragEvent } from "react";
import type { KnowledgeDocumentDto } from "@/lib/api-types";
import { knowledgeApi } from "@/lib/api-client";
import type { ErrorText } from "@/lib/error-messages";
import { AcceptedExtensions, checkUpload, describeUploadError, isIndexing, MaxUploadBytes, statusText } from "@/lib/knowledge";
import { formatDateTime, formatFileSize } from "@/lib/format";
import { ErrorBanner } from "./error-banner";

/** While a document is being indexed, the list is asked again this often. */
const IndexingPollMs = 2_000;

type UploadState = "uploading" | "accepted" | "refused";

interface Upload {
  key: string;
  fileName: string;
  state: UploadState;
  problem: ErrorText | null;
}

const kindNames: Record<KnowledgeDocumentDto["kind"], string> = {
  pdf: "PDF",
  word: "Word",
  text: "Teks",
  markdown: "Markdown",
};

/** /pengetahuan: upload documents, follow their indexing, delete them. */
export function KnowledgePage() {
  const [documents, setDocuments] = useState<KnowledgeDocumentDto[] | null>(null);
  const [uploads, setUploads] = useState<Upload[]>([]);
  const [error, setError] = useState<unknown>(null);

  const refresh = useCallback(() => {
    knowledgeApi.listDocuments().then(setDocuments, setError);
  }, []);

  useEffect(refresh, [refresh]);

  const indexing = documents !== null && isIndexing(documents);
  useEffect(() => {
    if (!indexing) {
      return;
    }
    const timer = setInterval(refresh, IndexingPollMs);
    return () => clearInterval(timer);
  }, [indexing, refresh]);

  const update = (key: string, change: Partial<Upload>) =>
    setUploads((current) => current.map((upload) => (upload.key === key ? { ...upload, ...change } : upload)));

  // One file after another: each is read and checked by the API before the next one is sent.
  const uploadAll = async (files: File[]) => {
    const queued = files.map((file) => ({ file, key: crypto.randomUUID(), refusal: checkUpload(file) }));
    setUploads((current) => [
      ...queued.map(({ file, key, refusal }) => ({
        key,
        fileName: file.name,
        state: (refusal ? "refused" : "uploading") as UploadState,
        problem: refusal ? { title: refusal, detail: null } : null,
      })),
      ...current,
    ]);

    for (const { file, key, refusal } of queued) {
      if (refusal) {
        continue;
      }
      try {
        await knowledgeApi.uploadDocument(file);
        update(key, { state: "accepted" });
      } catch (failure) {
        update(key, { state: "refused", problem: describeUploadError(failure, file.name) });
      }
      refresh();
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

        <UploadZone onFiles={uploadAll} />
        {uploads.length > 0 && <UploadResults uploads={uploads} onClear={() => setUploads([])} />}

        {error !== null && (
          <div className="mt-6">
            <ErrorBanner error={error} onDismiss={() => setError(null)} />
          </div>
        )}

        <DocumentTable documents={documents} onDelete={remove} />
      </div>
    </main>
  );
}

function UploadZone({ onFiles }: { onFiles: (files: File[]) => void }) {
  const inputRef = useRef<HTMLInputElement>(null);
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
      <button
        type="button"
        onClick={() => inputRef.current?.click()}
        className="mt-4 rounded-md bg-accent px-4 py-2 text-[0.9375rem] font-semibold text-accent-ink hover:opacity-90"
      >
        Pilih file
      </button>
      <input
        ref={inputRef}
        type="file"
        multiple
        accept={AcceptedExtensions.join(",")}
        tabIndex={-1}
        aria-hidden="true"
        onChange={(event) => {
          onFiles(Array.from(event.target.files ?? []));
          event.target.value = ""; // so choosing the same file again still uploads it
        }}
        className="sr-only"
      />
    </div>
  );
}

const uploadNotes: Record<UploadState, string> = {
  uploading: "Mengunggah dan membaca teks…",
  accepted: "Diterima. Sedang diindeks, lihat statusnya di daftar.",
  refused: "",
};

function UploadResults({ uploads, onClear }: { uploads: Upload[]; onClear: () => void }) {
  const busy = uploads.some((upload) => upload.state === "uploading");

  return (
    <section aria-label="Hasil unggahan" className="mt-4">
      <ul className="space-y-2" aria-live="polite">
        {uploads.map((upload) => (
          <li
            key={upload.key}
            className={`rounded-md px-4 py-2.5 text-[0.9375rem] ${upload.state === "refused" ? "bg-alert-wash text-alert" : "bg-accent-wash"}`}
          >
            {upload.state === "refused" && upload.problem ? (
              <>
                <p className="font-semibold">{upload.problem.title}</p>
                {upload.problem.detail && <p className="mt-0.5 text-[0.8125rem] break-words opacity-90">{upload.problem.detail}</p>}
              </>
            ) : (
              <p>
                <span className="font-semibold break-words">{upload.fileName}</span>
                <span className="text-muted">: {uploadNotes[upload.state]}</span>
              </p>
            )}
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

function DocumentTable({ documents, onDelete }: { documents: KnowledgeDocumentDto[] | null; onDelete: (id: string) => void }) {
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
          {documents.length} dokumen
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
            <DocumentRow key={document.id} document={document} onDelete={onDelete} />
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
};

function DocumentRow({ document, onDelete }: { document: KnowledgeDocumentDto; onDelete: (id: string) => void }) {
  const [confirming, setConfirming] = useState(false);

  return (
    <tr className="border-b border-rule align-top">
      <td className="py-3 pr-4">
        <p className="font-semibold break-all">{document.fileName}</p>
        <p className="text-[0.8125rem] text-muted">{kindNames[document.kind]}</p>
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
            <span>Hapus dokumen ini?</span>
            <button type="button" onClick={() => onDelete(document.id)} className="font-semibold underline-offset-2 hover:underline">
              Ya, hapus
            </button>
            <button type="button" autoFocus onClick={() => setConfirming(false)} className="font-semibold underline-offset-2 hover:underline">
              Batal
            </button>
          </span>
        ) : (
          <button
            type="button"
            onClick={() => setConfirming(true)}
            aria-label={`Hapus dokumen ${document.fileName}`}
            className="rounded px-2 py-0.5 text-[0.8125rem] text-muted hover:text-alert"
          >
            Hapus
          </button>
        )}
      </td>
    </tr>
  );
}
