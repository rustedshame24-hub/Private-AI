import { useRef, useState } from "react";
import type { ChangeNoteRequest, MemoryProposalDto, NotesOfReplyDto } from "@/lib/api-types";
import { proposalFor } from "@/lib/memory";
import { ProposalCard } from "./proposal-card";
import { ReplyNotes, type NoteActions } from "./reply-notes";

/** Under a reply: something the user said before it that may be worth remembering, and what became of it while it is on screen. */
export function ReplyProposal({ replyId, actions }: { replyId: string; actions: NoteActions }) {
  const [saved, setSaved] = useState<NotesOfReplyDto | null>(null);
  const [notice, setNotice] = useState("");
  const noticeRef = useRef<HTMLParagraphElement>(null);
  const proposal = proposalFor(actions.memory, replyId);

  const say = (text: string) => {
    setNotice(text);
    // The button that had the focus goes away with the card.
    noticeRef.current?.focus();
  };

  const save = async (answered: MemoryProposalDto, note: ChangeNoteRequest) => {
    const result = await actions.onSaveProposal(answered, note);
    if (result !== null) {
      setSaved({ read: [], saved: result.note.id, mayReplace: result.mayReplace?.id ?? null, listed: null });
      say(`Tersimpan di Ingatan: “${result.note.text}”.${result.mayReplace ? " Ada catatan lama yang mirip. Selama keduanya ada, yang baru ini yang dipakai." : ""}`);
    }
    return result !== null;
  };

  const ignore = async (answered: MemoryProposalDto) => {
    const ignored = await actions.onIgnoreProposal(answered);
    if (ignored) {
      say("Tidak disimpan, dan tidak akan ditanyakan lagi.");
    }
    return ignored;
  };

  return (
    <div className="mt-4 text-[0.875rem]">
      {proposal && <ProposalCard proposal={proposal} onSave={(note) => save(proposal, note)} onIgnore={() => ignore(proposal)} />}
      <p ref={noticeRef} tabIndex={-1} role="status" className="break-words text-muted outline-none">
        {notice}
      </p>
      {saved && <ReplyNotes notes={saved} actions={actions} />}
    </div>
  );
}
