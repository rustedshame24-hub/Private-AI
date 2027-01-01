import Link from "next/link";
import { useRef, useState } from "react";
import type { ChangeNoteRequest, MemoriesDto, MemoryNoteDto, MemoryProposalDto, NoteSavedDto, NotesOfReplyDto } from "@/lib/api-types";
import { describeDay } from "@/lib/format";
import { findNote, notesLeft } from "@/lib/memory";

/** What can be done with notes under a reply. */
export interface NoteActions {
  /** Null while the notes are not known. */
  memory: MemoriesDto | null;
  /** Deletes a note. Resolves with whether that worked; a failure is shown elsewhere. */
  onForget: (id: string) => Promise<boolean>;
  /** Saves a note that belongs to the conversation on screen; resolves like onForget. */
  onRemember: (text: string) => Promise<boolean>;
  /** Makes a note of a proposal. Resolves with what was saved, or null when that failed, which is shown elsewhere. */
  onSaveProposal: (proposal: MemoryProposalDto, note: ChangeNoteRequest) => Promise<NoteSavedDto | null>;
  /** Resolves like onForget. */
  onIgnoreProposal: (proposal: MemoryProposalDto) => Promise<boolean>;
}

/** What a reply has to do with the notes of the user: those the model read, those asked for, or the one that was saved. */
export function ReplyNotes({ notes, actions }: { notes: NotesOfReplyDto; actions: NoteActions | null }) {
  const memory = actions?.memory ?? null;
  if (notes.read.length > 0) {
    return <NotesRead notes={notes} memory={memory} />;
  }
  if (notes.listed && notes.listed.length > 0) {
    return (
      <div className="mt-2 text-[0.9375rem]">
        <NoteTexts ids={notes.listed} memory={memory} />
      </div>
    );
  }
  return notes.saved !== null && actions !== null && memory !== null ? (
    <NoteSaved notes={{ ...notes, saved: notes.saved }} memory={memory} onForget={actions.onForget} />
  ) : null;
}

const linkStyle = "font-semibold text-accent underline-offset-2 hover:underline";

/** The notes the model was given. That it read them does not mean that it used them. */
function NotesRead({ notes, memory }: { notes: NotesOfReplyDto; memory: MemoriesDto | null }) {
  return (
    <details className="mt-3 text-[0.875rem]">
      <summary className="cursor-pointer text-[0.8125rem] text-muted">Catatan yang ikut dibaca ({notes.read.length})</summary>
      <NoteTexts ids={notes.read} memory={memory} />
    </details>
  );
}

function NoteTexts({ ids, memory }: { ids: string[]; memory: MemoriesDto | null }) {
  const { found, deleted } = memory === null ? { found: [], deleted: 0 } : notesLeft(memory, ids);
  return (
    <>
      <ul className="mt-1 space-y-0.5 border-l-2 border-rule pl-3">
        {found.map((note) => (
          <li key={note.id} className="break-words">
            {note.text} <span className="text-muted">· {describeDay(note.changedAt)}</span>
          </li>
        ))}
        {deleted > 0 && <li className="text-muted">{deleted} catatan sudah dihapus</li>}
      </ul>
      <p className="mt-1 text-[0.8125rem]">
        <Link href="/ingatan" className={linkStyle}>
          Lihat semua di Ingatan
        </Link>
      </p>
    </>
  );
}

/** Under "Tersimpan di Ingatan": take it back, or let it replace the earlier note about the same. */
function NoteSaved({
  notes,
  memory,
  onForget,
}: {
  notes: NotesOfReplyDto & { saved: string };
  memory: MemoriesDto;
  onForget: (id: string) => Promise<boolean>;
}) {
  const [busy, setBusy] = useState(false);
  const statusRef = useRef<HTMLParagraphElement>(null);
  const saved = findNote(memory, notes.saved);
  const earlier = findNote(memory, notes.mayReplace);

  const forget = async (note: MemoryNoteDto) => {
    setBusy(true);
    if (await onForget(note.id)) {
      // The button that had the focus goes away with its note.
      statusRef.current?.focus();
    }
    setBusy(false);
  };

  const status = saved === null ? "Catatan ini sudah dihapus." : notes.mayReplace !== null && earlier === null ? "Catatan yang lama sudah dihapus." : "";
  return (
    <div className="mt-3 space-y-2 text-[0.875rem]">
      {saved && earlier && (
        <div className="rounded-md border border-rule bg-shelf px-3 py-2">
          <p className="break-words">
            <span className="text-muted">Yang lama ({describeDay(earlier.changedAt)}):</span> {earlier.text}
          </p>
          <NoteButton busy={busy} onClick={() => forget(earlier)}>
            Ganti yang lama
          </NoteButton>
        </div>
      )}
      <p ref={statusRef} tabIndex={-1} role="status" className="text-muted outline-none">
        {status}
      </p>
      {saved && (
        <p className="flex flex-wrap gap-4">
          <NoteButton busy={busy} onClick={() => forget(saved)}>
            Batalkan
          </NoteButton>
          <Link href="/ingatan" className={linkStyle}>
            Lihat semua di Ingatan
          </Link>
        </p>
      )}
    </div>
  );
}

function NoteButton({ busy, onClick, children }: { busy: boolean; onClick: () => void; children: string }) {
  return (
    <button
      type="button"
      // Not "disabled": that would take the focus away from whoever pressed it with the keyboard.
      aria-disabled={busy}
      onClick={() => !busy && onClick()}
      className={linkStyle}
    >
      {children}
    </button>
  );
}
