import { useState } from "react";
import Link from "next/link";
import type { ConversationSummary, MemoriesDto } from "@/lib/api-types";
import { groupByDay } from "@/lib/format";
import { describeMemory, describeNotesToGo } from "@/lib/memory";
import type { ServiceHealth } from "@/hooks/use-service-health";
import { ServiceStatus } from "./service-status";

export interface ConversationList {
  items: ConversationSummary[];
  /** When the list was fetched; "today" and "yesterday" are counted from here. */
  fetchedAt: Date;
}

interface ConversationSidebarProps {
  list: ConversationList | null;
  activeId: string | null;
  health: ServiceHealth;
  /** Documents ready to answer from; null while unknown. */
  readyDocuments: number | null;
  /** What is remembered; null while unknown. */
  memory: MemoriesDto | null;
  open: boolean;
  onClose: () => void;
  onNewChat: () => void;
  onOpen: (id: string) => void;
  onDelete: (id: string) => void;
}

/** History of conversations, grouped by day, with "new chat" on top and service status at the bottom. */
export function ConversationSidebar({
  list,
  activeId,
  health,
  readyDocuments,
  memory,
  open,
  onClose,
  onNewChat,
  onOpen,
  onDelete,
}: ConversationSidebarProps) {
  const groups = list ? groupByDay(list.items, list.fetchedAt) : [];

  return (
    <>
      {/* On small screens the sidebar slides over the chat; tapping outside closes it. */}
      {open && <div aria-hidden="true" onClick={onClose} className="fixed inset-0 z-20 bg-ink/30 md:hidden" />}
      <aside
        aria-label="Riwayat percakapan"
        className={`fixed inset-y-0 left-0 z-30 flex w-72 flex-col border-r border-rule bg-shelf transition-transform motion-reduce:transition-none md:static md:translate-x-0 ${
          open ? "translate-x-0" : "-translate-x-full"
        }`}
      >
        <div className="flex items-center justify-between px-5 pt-5 pb-4">
          <p className="font-display text-[1.375rem] leading-none font-semibold tracking-tight">Private AI</p>
          <button type="button" onClick={onClose} className="rounded px-2 py-1 text-[0.8125rem] text-muted md:hidden">
            Tutup
          </button>
        </div>

        <div className="px-4">
          <button
            type="button"
            onClick={onNewChat}
            className="w-full rounded-md bg-accent px-4 py-2.5 text-left text-[0.9375rem] font-semibold text-accent-ink hover:opacity-90"
          >
            Percakapan baru
          </button>
          <Link
            href="/pengetahuan"
            className="mt-2 flex items-baseline justify-between gap-3 rounded-md border border-rule px-4 py-2 text-[0.9375rem] hover:bg-paper"
          >
            <span>Pengetahuan</span>
            {readyDocuments !== null && (
              <span className="text-[0.8125rem] text-muted tabular-nums">{readyDocuments} dokumen siap</span>
            )}
          </Link>
          <Link
            href="/ingatan"
            className="mt-2 flex items-baseline justify-between gap-3 rounded-md border border-rule px-4 py-2 text-[0.9375rem] hover:bg-paper"
          >
            <span>Ingatan</span>
            {memory !== null && <span className="text-[0.8125rem] text-muted tabular-nums">{describeMemory(memory)}</span>}
          </Link>
          <Link href="/tinjauan" className="mt-2 block rounded-md border border-rule px-4 py-2 text-[0.9375rem] hover:bg-paper">
            Tinjauan
          </Link>
        </div>

        <nav aria-label="Daftar percakapan" className="mt-4 flex-1 overflow-y-auto px-2 pb-4">
          {list && list.items.length === 0 && (
            <p className="px-3 py-2 text-[0.8125rem] text-muted">Belum ada percakapan. Pesan pertama Anda akan muncul di sini.</p>
          )}
          {groups.map((group) => (
            <section key={group.label} aria-label={group.label} className="mt-3 first:mt-0">
              <h2 className="px-3 pb-1 text-[0.8125rem] text-muted">{group.label}</h2>
              <ul>
                {group.items.map((conversation) => (
                  <ConversationItem
                    key={conversation.id}
                    conversation={conversation}
                    active={conversation.id === activeId}
                    memory={memory}
                    onOpen={onOpen}
                    onDelete={onDelete}
                  />
                ))}
              </ul>
            </section>
          ))}
        </nav>

        <div className="border-t border-rule px-5 py-4">
          <ServiceStatus health={health} />
        </div>
      </aside>
    </>
  );
}

interface ConversationItemProps {
  conversation: ConversationSummary;
  active: boolean;
  memory: MemoriesDto | null;
  onOpen: (id: string) => void;
  onDelete: (id: string) => void;
}

function ConversationItem({ conversation, active, memory, onOpen, onDelete }: ConversationItemProps) {
  const [confirming, setConfirming] = useState(false);

  if (confirming) {
    const notesToGo = describeNotesToGo(memory, conversation.id);
    return (
      <li className="rounded-md bg-alert-wash px-3 py-2 text-alert">
        <p className="truncate text-[0.875rem]">Hapus “{conversation.title}”?</p>
        {notesToGo && <p className="mt-1 text-[0.8125rem]">{notesToGo}</p>}
        <div className="mt-1.5 flex gap-3 text-[0.8125rem] font-semibold">
          <button type="button" onClick={() => onDelete(conversation.id)} className="underline-offset-2 hover:underline">
            Hapus
          </button>
          <button type="button" autoFocus onClick={() => setConfirming(false)} className="underline-offset-2 hover:underline">
            Batal
          </button>
        </div>
      </li>
    );
  }

  return (
    <li className="group relative">
      <button
        type="button"
        onClick={() => onOpen(conversation.id)}
        aria-current={active ? "page" : undefined}
        className={`w-full truncate rounded-md border-l-[3px] py-2 pr-16 pl-3 text-left text-[0.9375rem] hover:bg-paper ${
          active ? "border-accent bg-paper font-semibold" : "border-transparent"
        }`}
      >
        {conversation.title}
      </button>
      <button
        type="button"
        onClick={() => setConfirming(true)}
        aria-label={`Hapus percakapan ${conversation.title}`}
        className={`absolute top-1/2 right-2 -translate-y-1/2 rounded px-2 py-0.5 text-[0.8125rem] text-muted hover:text-alert focus:opacity-100 group-hover:opacity-100 pointer-coarse:opacity-100 ${
          active ? "opacity-100" : "opacity-0"
        }`}
      >
        Hapus
      </button>
    </li>
  );
}
