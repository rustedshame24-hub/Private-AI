import Link from "next/link";
import { useEffect, useRef } from "react";
import type { ChatMessage, ChatPhase } from "@/lib/chat-state";
import type { AnswerSourceDto, LatestTablesDto, MessageChoiceDto, RateReplyRequest } from "@/lib/api-types";
import { ChoosingSourceText, DocumentsSource, listedSources } from "@/lib/answer-source";
import { shortModelName } from "@/lib/format";
import { turnsOf } from "@/lib/turn";
import type { NoteActions } from "./reply-notes";
import { AssistantTurn, UserTurn } from "./turns";

/** Every piece of a reply draws this list again. What its turns are given has to stay the same thing meanwhile (lib/turn.ts). */
interface MessageListProps {
  messages: ChatMessage[];
  phase: ChatPhase;
  /** Model that will answer the next question; named in the empty state. */
  model: string | null;
  /** Where answers can come from; empty while the list is unknown. */
  sources: AnswerSourceDto[];
  /** Ready documents in the knowledge base; null while the list is unknown. */
  readyDocuments: number | null;
  /** The user chose one of the questions a reply asks about. */
  onChoose: (choice: MessageChoiceDto) => void;
  /** The user said whether a reply is right, or took that back (null). Resolves with whether it was saved. */
  onRate: (messageId: string, rating: RateReplyRequest | null) => Promise<boolean>;
  /** The user wants the rows of a reply that were not saved. Resolves with null when they could not be looked up. */
  onFetchRows: (messageId: string) => Promise<LatestTablesDto | null>;
  /** The user wants to see a conversation a reply refers to. */
  onOpenConversation: (id: string) => void;
  noteActions: NoteActions;
}

// Only follow new text when the reader is already near the bottom; never yank them back while they scroll up.
const StickToBottomPx = 80;

/** The conversation as a transcript. */
export function MessageList({ messages, phase, model, sources, readyDocuments, onChoose, onRate, onFetchRows, onOpenConversation, noteActions }: MessageListProps) {
  const scrollerRef = useRef<HTMLDivElement>(null);
  const stickRef = useRef(true);

  useEffect(() => {
    const scroller = scrollerRef.current;
    if (scroller && stickRef.current) {
      scroller.scrollTop = scroller.scrollHeight;
    }
    // What is proposed comes after the reply, and would otherwise stay out of sight.
  }, [messages, phase, noteActions.memory]);

  const onScroll = () => {
    const scroller = scrollerRef.current;
    if (scroller) {
      stickRef.current = scroller.scrollHeight - scroller.scrollTop - scroller.clientHeight < StickToBottomPx;
    }
  };

  return (
    <div ref={scrollerRef} onScroll={onScroll} className="flex-1 overflow-y-auto">
      <div className="mx-auto w-full max-w-[46rem] px-5 py-8 md:px-8">
        {phase === "loading" && <p className="text-muted">Memuat percakapan…</p>}
        {phase !== "loading" && messages.length === 0 && (
          <EmptyState model={model} sources={listedSources(sources)} readyDocuments={readyDocuments} />
        )}
        <ol className="space-y-8" aria-busy={phase === "waiting" || phase === "streaming"}>
          {turnsOf(messages, phase).map(({ message, question, canChoose }) => (
            <li key={message.key}>
              {message.role === "user" ? (
                <UserTurn message={message} />
              ) : (
                <AssistantTurn
                  message={message}
                  sources={sources}
                  onChoose={canChoose ? onChoose : null}
                  onRate={onRate}
                  onFetchRows={onFetchRows}
                  onOpenConversation={onOpenConversation}
                  question={question}
                  noteActions={noteActions}
                />
              )}
            </li>
          ))}
        </ol>
        {phase === "waiting" && <p className="mt-8 text-[0.9375rem] text-muted">{ChoosingSourceText}</p>}
      </div>
    </div>
  );
}

function EmptyState({
  model,
  sources,
  readyDocuments,
}: {
  model: string | null;
  sources: ReturnType<typeof listedSources>;
  readyDocuments: number | null;
}) {
  return (
    <div className="pt-[8vh]">
      <h2 className="max-w-[20ch] font-display text-balance text-[2.25rem] leading-[1.1] font-semibold tracking-tight md:text-[2.75rem]">
        Semua yang Anda ketik tetap di komputer ini.
      </h2>
      <p className="mt-5 max-w-[52ch] text-[1.0625rem] leading-relaxed text-muted">
        Jawaban dibuat oleh {model ? <strong className="font-semibold text-ink">{shortModelName(model)}</strong> : "model lokal"} lewat
        Ollama di mesin ini, dan riwayatnya disimpan di PostgreSQL lokal. Tidak ada yang dikirim ke internet.
      </p>
      {sources.length > 0 && (
        <div className="mt-8 max-w-[52ch]">
          <h3 className="text-[0.9375rem] font-semibold">Tanya saja. AI memilih sendiri dari mana jawabannya diambil:</h3>
          <dl className="mt-3 space-y-2.5 text-[0.875rem] leading-relaxed">
            {sources.map((source) => (
              <div key={source.id}>
                <dt className="font-semibold text-ink">{source.label}</dt>
                <dd className="text-muted">
                  {source.id === DocumentsSource && readyDocuments === 0 ? (
                    <>
                      Belum ada dokumen yang siap.{" "}
                      <Link href="/pengetahuan" className="font-semibold text-accent underline-offset-2 hover:underline">
                        Unggah di halaman Pengetahuan
                      </Link>
                    </>
                  ) : (
                    source.about
                  )}
                </dd>
              </div>
            ))}
          </dl>
        </div>
      )}
    </div>
  );
}
