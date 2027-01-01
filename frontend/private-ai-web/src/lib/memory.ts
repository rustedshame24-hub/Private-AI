import type { MemoriesDto, MemoryNoteDto, NoteKind, NotesOfReplyDto } from "./api-types.ts";
import { describeDay } from "./format.ts";

/** Longest note the API accepts (MemoryNote.MaxTextLength). */
export const MaxNoteLength = 300;

/** Of a question that is quoted in a note, so that what is right about it still fits. */
const MaxQuotedLength = 120;

/** The kinds of notes, in the order to show them. */
export const noteKinds: { code: NoteKind; label: string; about: string }[] = [
  { code: "context", label: "Tentang Anda", about: "dipakai kalau berkaitan dengan pertanyaannya" },
  { code: "decision", label: "Keputusan", about: "dipakai kalau berkaitan dengan pertanyaannya" },
  { code: "preference", label: "Cara menjawab", about: "dipakai di setiap pertanyaan, paling banyak tiga yang terbaru" },
];

export function kindLabel(kind: NoteKind): string {
  return noteKinds.find(({ code }) => code === kind)?.label ?? kind;
}

/** How long a note holds, e.g. "Berlaku sampai 31 Jul 2027"; null when until it is deleted. */
export function describeValidity(note: Pick<MemoryNoteDto, "validUntil" | "isOver">): string | null {
  if (note.validUntil === null) {
    return null;
  }
  // Without a time it would be read as midnight in Greenwich, which is another day west of it.
  const day = describeDay(`${note.validUntil}T00:00:00`);
  return note.isOver ? `Sudah lewat (${day}), tidak dipakai lagi` : `Berlaku sampai ${day}`;
}

/** Next to the link to the page: "3 catatan", or "mati". */
export function describeMemory(memory: MemoriesDto): string {
  return memory.isOn ? `${memory.notes.length} catatan` : "mati";
}

/** Whether a reply only says what was done with a note, so that there is no answer to rate. */
export function isAside(notes: NotesOfReplyDto | null): boolean {
  return notes !== null && notes.read.length === 0;
}

/** The notes a reply was given that still exist, and how many do not. */
export function notesRead(memory: MemoriesDto, notes: NotesOfReplyDto): { found: MemoryNoteDto[]; deleted: number } {
  const found = notes.read.map((id) => findNote(memory, id)).filter((note) => note !== null);
  return { found, deleted: notes.read.length - found.length };
}

export function findNote(memory: MemoriesDto, id: string | null): MemoryNoteDto | null {
  return memory.notes.find((note) => note.id === id) ?? null;
}

/** What else goes when a conversation is deleted; null when nothing. Without the list, only that there may be something. */
export function describeNotesToGo(memory: MemoriesDto | null, conversationId: string): string | null {
  if (memory === null) {
    return "Catatan di Ingatan yang berasal dari sini ikut terhapus.";
  }
  const count = memory.notes.filter((note) => note.conversationId === conversationId).length;
  return count === 0 ? null : `${count} catatan di Ingatan yang berasal dari sini ikut terhapus.`;
}

/**
 * What to remember of a correction: with its question, as "14 hari" says nothing by itself. Null when it is too long for a note.
 */
export function noteOfCorrection(question: string, correction: string): string | null {
  const asked = question.replace(/\s+/g, " ").trim();
  const quoted = asked.length > MaxQuotedLength ? `${asked.slice(0, MaxQuotedLength)}…` : asked;
  const note = `Yang benar untuk "${quoted}": ${correction.replace(/\s+/g, " ").trim()}`;
  return note.length > MaxNoteLength ? null : note;
}
