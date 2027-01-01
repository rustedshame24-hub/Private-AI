import { useId, useState } from "react";
import type { ChangeNoteRequest, MemoryNoteDto } from "@/lib/api-types";
import { MaxNoteLength, noteKinds } from "@/lib/memory";

interface NoteFormProps {
  /** What to begin with: the note to change, or what was proposed; null for a new one. */
  note: Pick<MemoryNoteDto, "text" | "kind" | "validUntil"> | null;
  /** Resolves with whether it was saved; then the form is closed by whoever shows it. */
  onSave: (note: ChangeNoteRequest) => Promise<boolean>;
  onCancel: () => void;
}

/** Writes a note, or changes one. */
export function NoteForm({ note, onSave, onCancel }: NoteFormProps) {
  const id = useId();
  const [text, setText] = useState(note?.text ?? "");
  const [kind, setKind] = useState(note?.kind ?? "context");
  const [validUntil, setValidUntil] = useState(note?.validUntil ?? "");
  const [busy, setBusy] = useState(false);

  const save = async () => {
    setBusy(true);
    const saved = await onSave({ text: text.trim(), kind, validUntil: validUntil === "" ? null : validUntil });
    if (!saved) {
      setBusy(false);
    }
  };

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        void save();
      }}
      className="rounded-md border border-rule bg-shelf px-4 py-4"
    >
      <label htmlFor={`${id}-text`} className="block text-[0.875rem] font-semibold">
        Yang perlu diingat
      </label>
      <textarea
        id={`${id}-text`}
        autoFocus
        required
        rows={2}
        maxLength={MaxNoteLength}
        value={text}
        onChange={(event) => setText(event.target.value)}
        // What is added mostly comes after what is there. A click still puts the cursor where it is clicked.
        onFocus={({ target }) => target.setSelectionRange(target.value.length, target.value.length)}
        placeholder="Misalnya: aku di bagian Gudang, shift pagi"
        className="mt-1.5 w-full resize-y rounded-md border border-rule bg-paper px-3 py-2"
      />
      <p className="text-[0.8125rem] text-muted tabular-nums">
        {text.length} dari {MaxNoteLength} huruf. Satu hal per catatan. Jangan tulis password.
      </p>

      <fieldset className="mt-4">
        <legend className="text-[0.875rem] font-semibold">Jenis</legend>
        <div className="mt-1.5 space-y-1.5">
          {noteKinds.map(({ code, label, about }) => (
            <label key={code} className="flex items-baseline gap-2 text-[0.9375rem]">
              <input type="radio" name={`${id}-kind`} checked={kind === code} onChange={() => setKind(code)} className="accent-accent" />
              <span>
                {label} <span className="text-[0.8125rem] text-muted">· {about}</span>
              </span>
            </label>
          ))}
        </div>
      </fieldset>

      <label htmlFor={`${id}-until`} className="mt-4 block text-[0.875rem] font-semibold">
        Berlaku sampai (boleh dikosongkan)
      </label>
      <input
        id={`${id}-until`}
        type="date"
        value={validUntil}
        onChange={(event) => setValidUntil(event.target.value)}
        className="mt-1.5 rounded-md border border-rule bg-paper px-3 py-1.5"
      />

      <div className="mt-4 flex gap-4 text-[0.9375rem]">
        <button
          type="submit"
          disabled={busy || text.trim() === ""}
          className="rounded-md bg-accent px-4 py-2 font-semibold text-accent-ink hover:opacity-90 disabled:opacity-60"
        >
          Simpan
        </button>
        <button type="button" onClick={onCancel} className="font-semibold text-muted underline-offset-2 hover:underline">
          Batal
        </button>
      </div>
    </form>
  );
}
