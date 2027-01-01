import { useState } from "react";
import type { ChangeNoteRequest, MemoryProposalDto } from "@/lib/api-types";
import { kindLabel } from "@/lib/memory";
import { NoteForm } from "./note-form";

interface ProposalCardProps {
  proposal: MemoryProposalDto;
  /** Makes a note of it, in the words of the user. Resolves with whether it was saved; a failure is shown elsewhere. */
  onSave: (note: ChangeNoteRequest) => Promise<boolean>;
  /** Resolves like onSave. */
  onIgnore: () => Promise<boolean>;
}

/** Asks whether something the user said should be remembered. Only they can make a note of it. */
export function ProposalCard({ proposal, onSave, onIgnore }: ProposalCardProps) {
  const [changing, setChanging] = useState(false);
  const [busy, setBusy] = useState(false);
  const asItIs: ChangeNoteRequest = { text: proposal.text, kind: proposal.kind, validUntil: null };

  // The card is taken away once it is answered, so it only has to come to itself after a failure.
  const answer = async (send: () => Promise<boolean>) => {
    setBusy(true);
    if (!(await send())) {
      setBusy(false);
    }
  };

  if (changing) {
    return <NoteForm note={asItIs} onSave={onSave} onCancel={() => setChanging(false)} />;
  }
  return (
    <section aria-label="Usulan untuk diingat" className="rounded-md border border-rule bg-shelf px-4 py-3 text-[0.9375rem]">
      <p className="text-[0.8125rem] text-muted">Ingat ini untuk percakapan berikutnya?</p>
      <p className="mt-1 break-words">
        “{proposal.text}” <span className="text-[0.8125rem] text-muted">· {kindLabel(proposal.kind)}</span>
      </p>
      <p className="mt-2 flex flex-wrap gap-4 text-[0.875rem] font-semibold">
        <CardButton busy={busy} className="text-accent" onClick={() => answer(() => onSave(asItIs))}>
          Simpan
        </CardButton>
        <CardButton busy={busy} className="text-accent" onClick={() => setChanging(true)}>
          Ubah dulu
        </CardButton>
        <CardButton busy={busy} className="text-muted" onClick={() => answer(onIgnore)}>
          Abaikan
        </CardButton>
      </p>
    </section>
  );
}

function CardButton({ busy, className, onClick, children }: { busy: boolean; className: string; onClick: () => void; children: string }) {
  return (
    <button
      type="button"
      // Not "disabled": that would take the focus away from whoever pressed it with the keyboard.
      aria-disabled={busy}
      onClick={() => !busy && onClick()}
      className={`underline-offset-2 hover:underline ${className}`}
    >
      {children}
    </button>
  );
}
