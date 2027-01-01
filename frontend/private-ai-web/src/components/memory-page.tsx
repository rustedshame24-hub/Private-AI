"use client";

import Link from "next/link";
import { useCallback, useEffect, useRef, useState } from "react";
import { memoryApi } from "@/lib/api-client";
import type { ChangeNoteRequest, MemoriesDto, MemoryNoteDto, MemoryProposalDto } from "@/lib/api-types";
import { describeDay } from "@/lib/format";
import { describeProposals } from "@/lib/memory";
import { ErrorBanner } from "./error-banner";
import { NoteForm } from "./note-form";
import { NoteList } from "./note-list";
import { ProposalCard } from "./proposal-card";

/** /ingatan: what is remembered in every conversation, with everything that can be done about it. */
export function MemoryPage() {
  const [memory, setMemory] = useState<MemoriesDto | null>(null);
  const [adding, setAdding] = useState(false);
  // An earlier note about nearly the same as the one that was just saved.
  const [earlier, setEarlier] = useState<MemoryNoteDto | null>(null);
  const [notice, setNotice] = useState("");
  const [error, setError] = useState<unknown>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);

  const refresh = useCallback(() => memoryApi.list().then(setMemory, setError), []);
  useEffect(() => {
    void refresh();
  }, [refresh]);

  /** Does something with the notes, says so, and reads them again. Resolves with whether it worked. */
  const act = async (action: () => Promise<void>, done: string) => {
    let worked = true;
    try {
      await action();
      setError(null);
      setNotice(done);
      // What had the focus is often gone afterwards: a form, or the buttons of a deleted note.
      headingRef.current?.focus();
    } catch (failure) {
      setError(failure);
      worked = false;
    }
    await refresh();
    return worked;
  };

  const add = (note: ChangeNoteRequest) =>
    act(async () => {
      const saved = await memoryApi.save(note);
      setEarlier(saved.mayReplace);
      setAdding(false);
    }, "Tersimpan.");

  const saveProposal = (proposal: MemoryProposalDto, note: ChangeNoteRequest) =>
    act(async () => {
      const saved = await memoryApi.save({ ...note, proposalId: proposal.id });
      setEarlier(saved.mayReplace);
    }, "Usulan tersimpan sebagai catatan.");

  const change = (id: string, note: ChangeNoteRequest) =>
    act(async () => {
      await memoryApi.change(id, note);
    }, "Perubahan tersimpan.");

  const remove = async (note: MemoryNoteDto) => {
    await act(() => memoryApi.remove(note.id), "Catatan dihapus.");
    setEarlier((shown) => (shown?.id === note.id ? null : shown));
  };

  const described = memory && describeProposals(memory.proposals);
  return (
    <main className="min-h-dvh">
      <div className="mx-auto w-full max-w-[60rem] px-5 py-8 md:px-8">
        <Link href="/" className="text-[0.875rem] font-semibold text-accent underline-offset-2 hover:underline">
          Kembali ke chat
        </Link>
        <h1 className="mt-6 font-display text-[2.25rem] leading-[1.1] font-semibold tracking-tight md:text-[2.75rem]">Ingatan</h1>
        <p className="mt-3 max-w-[62ch] text-[1.0625rem] leading-relaxed text-muted">
          Yang Anda minta atau setujui untuk diingat, dan dipakai di semua percakapan. Tulis di sini, atau di chat: “Ingat ini: aku di bagian Gudang”. Hanya Anda
          yang bisa melihatnya.
        </p>

        {error !== null && (
          <div className="mt-6">
            <ErrorBanner error={error} onDismiss={() => setError(null)} />
          </div>
        )}
        {memory === null && error === null && <p className="mt-8 text-muted">Memuat catatan…</p>}

        {memory !== null && (
          <>
            <MemorySwitch
              isOn={memory.isOn}
              onTurn={(isOn) => act(() => memoryApi.turn(isOn), isOn ? "Ingatan menyala." : "Ingatan mati.")}
            />

            <div className="mt-10 flex flex-wrap items-baseline justify-between gap-3">
              <h2 ref={headingRef} tabIndex={-1} className="font-display text-[1.25rem] font-semibold tracking-tight outline-none">
                {memory.notes.length === 0 ? "Catatan" : `Catatan (${memory.notes.length})`}
              </h2>
              {!adding && memory.isOn && (
                <button type="button" onClick={() => setAdding(true)} className="rounded-md bg-accent px-4 py-2 text-[0.9375rem] font-semibold text-accent-ink hover:opacity-90">
                  Tulis catatan
                </button>
              )}
            </div>
            <p role="status" className="min-h-6 text-[0.875rem] text-muted">
              {notice}
            </p>

            {adding && <NoteForm note={null} onSave={add} onCancel={() => setAdding(false)} />}
            {earlier && <MayReplace earlier={earlier} onReplace={() => remove(earlier)} onKeep={() => setEarlier(null)} />}

            {memory.proposals.open.length > 0 && (
              <section aria-labelledby="proposals-heading" className="mt-4 mb-8">
                <h3 id="proposals-heading" className="text-[0.9375rem] font-semibold">
                  Usulan yang belum dijawab ({memory.proposals.open.length})
                </h3>
                <ul className="mt-2 space-y-2">
                  {memory.proposals.open.map((proposal) => (
                    <li key={proposal.id}>
                      <ProposalCard
                        proposal={proposal}
                        onSave={(note) => saveProposal(proposal, note)}
                        onIgnore={() => act(() => memoryApi.ignore(proposal.id), "Usulan diabaikan, dan tidak akan ditanyakan lagi.")}
                      />
                    </li>
                  ))}
                </ul>
              </section>
            )}

            {memory.notes.length === 0 ? (
              <p className="mt-4 max-w-[60ch] text-muted">Belum ada catatan.</p>
            ) : (
              <>
                <NoteList notes={memory.notes} onChange={change} onDelete={remove} />
                <p className="mt-4 max-w-[70ch] text-[0.875rem] leading-relaxed text-muted">
                  Untuk satu pertanyaan dibaca paling banyak lima catatan: yang berkaitan dengan pertanyaannya, dan tiga “Cara menjawab” yang
                  terbaru. Kalau dua catatan bertentangan, yang terbaru yang berlaku. Kalau bertentangan dengan dokumen, dokumennya yang
                  dipakai. Pertanyaan ke sistem perusahaan tidak memakai catatan.
                </p>
              </>
            )}
            {described && (
              <p className="mt-4 max-w-[70ch] text-[0.875rem] leading-relaxed text-muted">
                {described} Usulan dibuat dari cerita Anda di jawaban Biasa, dan tidak pernah tersimpan sendiri.
              </p>
            )}
            {(memory.notes.length > 0 || memory.proposals.open.length > 0 || described) && (
              <DeleteAll count={memory.notes.length} onDelete={() => act(() => memoryApi.removeAll(), "Semua catatan dan usulan dihapus.")} />
            )}
          </>
        )}
      </div>
    </main>
  );
}

function MemorySwitch({ isOn, onTurn }: { isOn: boolean; onTurn: (isOn: boolean) => Promise<boolean> }) {
  const [busy, setBusy] = useState(false);
  return (
    <div className="mt-8 rounded-md border border-rule px-4 py-3">
      <label className="flex items-center gap-3">
        <input
          type="checkbox"
          role="switch"
          checked={isOn}
          aria-disabled={busy}
          onChange={async () => {
            if (!busy) {
              setBusy(true);
              await onTurn(!isOn);
              setBusy(false);
            }
          }}
          className="size-4 accent-accent"
        />
        <span className="font-semibold">{isOn ? "Ingatan menyala" : "Ingatan mati"}</span>
      </label>
      <p className="mt-1 max-w-[70ch] pl-7 text-[0.875rem] text-muted">
        {isOn
          ? "Catatan dipakai di jawaban, percakapan lama bisa ditanyakan, dan yang layak diingat diusulkan."
          : "Catatan tidak dipakai, percakapan lama tidak dicari, “Ingat ini” tidak menyimpan apa pun, dan tidak ada usulan. Yang sudah ada tetap tersimpan sampai Anda hapus."}
      </p>
    </div>
  );
}

/** Code cannot tell whether two notes about the same replace each other, so the user says. */
function MayReplace({ earlier, onReplace, onKeep }: { earlier: MemoryNoteDto; onReplace: () => void; onKeep: () => void }) {
  return (
    <div className="mt-2 rounded-md border border-rule bg-shelf px-4 py-3 text-[0.9375rem]">
      <p className="break-words">
        Ada catatan lama yang mirip ({describeDay(earlier.changedAt)}): “{earlier.text}”. Ganti dengan yang baru?
      </p>
      <p className="mt-2 flex flex-wrap gap-4 font-semibold">
        <button type="button" onClick={onReplace} className="text-accent underline-offset-2 hover:underline">
          Ganti yang lama
        </button>
        <button type="button" onClick={onKeep} className="text-muted underline-offset-2 hover:underline">
          Simpan keduanya
        </button>
      </p>
    </div>
  );
}

function DeleteAll({ count, onDelete }: { count: number; onDelete: () => Promise<boolean> }) {
  const [confirming, setConfirming] = useState(false);
  if (!confirming) {
    return (
      <button type="button" onClick={() => setConfirming(true)} className="mt-8 text-[0.875rem] font-semibold text-alert underline-offset-2 hover:underline">
        Hapus semua
      </button>
    );
  }
  return (
    <div className="mt-8 flex flex-wrap items-center gap-4 rounded-md bg-alert-wash px-4 py-3 text-[0.9375rem]">
      <p>Hapus {count} catatan dan semua usulan untuk selamanya?</p>
      <button type="button" onClick={onDelete} className="font-semibold text-alert underline-offset-2 hover:underline">
        Ya, hapus semua
      </button>
      <button type="button" autoFocus onClick={() => setConfirming(false)} className="text-muted underline-offset-2 hover:underline">
        Batal
      </button>
    </div>
  );
}
