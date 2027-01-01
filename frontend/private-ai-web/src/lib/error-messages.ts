import { ApiError, StreamEndedCode, UnreachableStatus } from "./chat-api.ts";

/** What to show the user: a plain Indonesian sentence, plus the technical detail for whoever debugs it. */
export interface ErrorText {
  title: string;
  detail: string | null;
}

const HttpNotFound = 404;
const HttpBadRequest = 400;

const embeddingDown =
  "Model embedding (bge-m3) di Ollama tidak bisa dipakai, jadi dokumen dan percakapan lama tidak bisa dicari. Cek container-nya dengan: docker compose ps";

// Keyed by the "code" the API puts in its problem details and "error" events.
const titleByCode: Record<string, string> = {
  Unavailable: "Ollama tidak menjawab. Cek container-nya dengan: docker compose ps",
  ModelNotFound: "Model ini belum terpasang di Ollama.",
  Failed: "Model gagal menjawab. Coba kirim lagi.",
  Conflict: "Percakapan ini baru saja diubah dari tempat lain. Muat ulang percakapannya, lalu coba lagi.",
  [StreamEndedCode]: "Sambungan ke API terputus sebelum jawaban selesai. Jawaban ini tidak disimpan.",
  EmbeddingUnavailable: embeddingDown,
  EmbeddingModelNotFound: embeddingDown,
  EmbeddingFailed: embeddingDown,
  KnowledgeIndexPreparing: "Indeks dokumen sedang disiapkan, jadi dokumen belum bisa dicari. Coba lagi sebentar lagi.",
  NothingToReview: "Jawaban ini tidak perlu ditinjau lagi. Mungkin percakapannya sudah dihapus, atau jawabannya sudah dinilai benar.",
  NoteNotFound: "Catatan ini sudah tidak ada. Mungkin sudah dihapus dari tempat lain.",
  ProposalNotFound: "Usulan ini sudah tidak ada. Mungkin percakapannya sudah dihapus.",
  TestQuestionNotFound: "Soal uji ini sudah tidak ada. Mungkin sudah dihapus dari tempat lain.",
  KnowledgeIndexUnavailable: "Indeks pencarian (Qdrant) tidak menjawab. Cek container-nya dengan: docker compose ps",
};

export function describeError(error: unknown): ErrorText {
  if (!(error instanceof ApiError)) {
    return { title: "Terjadi kesalahan tak terduga.", detail: error instanceof Error ? error.message : String(error) };
  }

  const byCode = error.code ? titleByCode[error.code] : undefined;
  if (byCode) {
    return { title: byCode, detail: error.detail };
  }

  if (error.status === UnreachableStatus) {
    return {
      title: "API tidak bisa dihubungi. Jalankan dulu: dotnet run --project backend/src/PrivateAI.API",
      detail: error.detail,
    };
  }

  if (error.status === HttpNotFound) {
    return { title: "Percakapan tidak ditemukan. Mungkin sudah dihapus.", detail: error.detail };
  }

  const fieldErrors = Object.values(error.fieldErrors).flat();
  // Only a note has a "text".
  if (error.status === HttpBadRequest && error.fieldErrors.text) {
    return {
      title: "Catatan ini tidak disimpan. Password, token, dan kunci ditolak, dan paling banyak ada 200 catatan.",
      detail: fieldErrors.join(" "),
    };
  }

  if (error.status === HttpBadRequest && fieldErrors.length > 0) {
    return { title: "Pesan tidak bisa dikirim.", detail: fieldErrors.join(" ") };
  }

  return { title: `Permintaan ke API gagal (HTTP ${error.status}).`, detail: error.detail };
}
