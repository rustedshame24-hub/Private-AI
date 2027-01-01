import type { MemoriesDto, MemoryNoteDto, MemoryProposalDto, MemoryProposalsDto, NoteKind, NotesOfReplyDto } from "./api-types.ts";
import { PlainChatSource } from "./answer-source.ts";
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

/** Those of the notes that still exist, and how many do not. */
export function notesLeft(memory: MemoriesDto, ids: string[]): { found: MemoryNoteDto[]; deleted: number } {
  const found = ids.map((id) => findNote(memory, id)).filter((note) => note !== null);
  return { found, deleted: ids.length - found.length };
}

export function findNote(memory: MemoriesDto, id: string | null): MemoryNoteDto | null {
  return memory.notes.find((note) => note.id === id) ?? null;
}

/** Whether the API may have something to propose after a reply: only when the model answered by itself. Saves asking it otherwise. */
export function mayPropose(
  memory: MemoriesDto | null,
  reply: { answerSource?: string | null; notes?: NotesOfReplyDto | null; choices?: unknown[] | null },
): boolean {
  return memory?.isOn !== false && reply.answerSource === PlainChatSource && !reply.choices && !isAside(reply.notes ?? null);
}

/** What is known, with a proposal that was just made. */
export function withProposal(memory: MemoriesDto, proposal: MemoryProposalDto): MemoriesDto {
  const others = memory.proposals.open.filter(({ id }) => id !== proposal.id);
  return { ...memory, proposals: { ...memory.proposals, open: [...others, proposal] } };
}

export function proposalFor(memory: MemoriesDto | null, replyId: string): MemoryProposalDto | null {
  return memory?.proposals.open.find((proposal) => proposal.replyId === replyId) ?? null;
}

/** How good the proposals were: "Dari 12 usulan yang Anda jawab, 9 disimpan dan 3 diabaikan."; null before the user decided on any. */
export function describeProposals({ saved, ignored }: MemoryProposalsDto): string | null {
  const decided = saved + ignored;
  return decided === 0 ? null : `Dari ${decided} usulan yang Anda jawab, ${saved} disimpan dan ${ignored} diabaikan.`;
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
