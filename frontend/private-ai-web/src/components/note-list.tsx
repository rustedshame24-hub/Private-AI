import Link from "next/link";
import { useState } from "react";
import type { ChangeNoteRequest, MemoryNoteDto } from "@/lib/api-types";
import { describeDay } from "@/lib/format";
import { describeValidity, kindLabel } from "@/lib/memory";
import { NoteForm } from "./note-form";

interface NoteListProps {
  notes: MemoryNoteDto[];
  onChange: (id: string, note: ChangeNoteRequest) => Promise<boolean>;
  onDelete: (note: MemoryNoteDto) => Promise<void>;
}

/** Everything that is remembered, the note that changed last first. */
export function NoteList({ notes, onChange, onDelete }: NoteListProps) {
  return (
    <ul className="mt-4 border-t border-rule">
      {notes.map((note) => (
        <NoteRow key={note.id} note={note} onChange={(changed) => onChange(note.id, changed)} onDelete={() => onDelete(note)} />
      ))}
    </ul>
  );
}

const quietButton = "rounded px-1 text-[0.875rem] text-muted underline-offset-2 hover:underline";

function NoteRow({
  note,
  onChange,
  onDelete,
}: {
  note: MemoryNoteDto;
  onChange: (note: ChangeNoteRequest) => Promise<boolean>;
  onDelete: () => Promise<void>;
}) {
  const [mode, setMode] = useState<"shown" | "changing" | "deleting">("shown");
  const [busy, setBusy] = useState(false);
  const validity = describeValidity(note);

  if (mode === "changing") {
    return (
      <li className="border-b border-rule py-3">
        <NoteForm
          note={note}
          onSave={async (changed) => {
            const saved = await onChange(changed);
            if (saved) {
              setMode("shown");
            }
            return saved;
          }}
          onCancel={() => setMode("shown")}
        />
      </li>
    );
  }

  return (
    <li className="border-b border-rule px-1 py-3">
      <div className="flex items-start justify-between gap-4">
        <div className="min-w-0 flex-1">
          <p className={`break-words ${note.isOver ? "text-muted" : ""}`}>{note.text}</p>
          <p className="mt-1 text-[0.8125rem] break-words text-muted">
            {kindLabel(note.kind)} · {describeDay(note.changedAt)}
            {note.conversationId !== null && note.conversationTitle !== null && (
              <>
                {" · dari percakapan "}
                <Link href={`/?percakapan=${note.conversationId}`} className="text-accent underline-offset-2 hover:underline">
                  {note.conversationTitle}
                </Link>
              </>
            )}
          </p>
          {validity && (
            <p className={`mt-1 text-[0.8125rem] ${note.isOver ? "text-alert" : "text-muted"}`}>{validity}</p>
          )}
        </div>
        {mode === "shown" && (
          <p className="flex shrink-0 gap-2">
            <button type="button" aria-label={`Ubah catatan ${note.text}`} onClick={() => setMode("changing")} className={`${quietButton} hover:text-accent`}>
              Ubah
            </button>
            <button type="button" aria-label={`Hapus catatan ${note.text}`} onClick={() => setMode("deleting")} className={`${quietButton} hover:text-alert`}>
              Hapus
            </button>
          </p>
        )}
      </div>
      {mode === "deleting" && (
        <div className="mt-2 flex flex-wrap items-center gap-4 rounded-md bg-alert-wash px-4 py-2 text-[0.875rem]">
          <p>Hapus catatan ini untuk selamanya?</p>
          <button
            type="button"
            autoFocus
            disabled={busy}
            onClick={async () => {
              setBusy(true);
              await onDelete();
              setBusy(false);
            }}
            className="font-semibold text-alert underline-offset-2 hover:underline"
          >
            Ya, hapus
          </button>
          <button type="button" onClick={() => setMode("shown")} className="text-muted underline-offset-2 hover:underline">
            Batal
          </button>
        </div>
      )}
    </li>
  );
}
