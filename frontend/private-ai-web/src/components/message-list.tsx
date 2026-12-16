import { useEffect, useRef } from "react";
import type { ChatMessage, ChatPhase, MessageState } from "@/lib/chat-state";
import { describeStats, formatSpeed, shortModelName } from "@/lib/format";

interface MessageListProps {
  messages: ChatMessage[];
  phase: ChatPhase;
  /** Model that will answer the next question; named in the empty state. */
  model: string | null;
}

// Only follow new text when the reader is already near the bottom; never yank them back while they scroll up.
const StickToBottomPx = 80;

const notes: Partial<Record<MessageState, string>> = {
  // Whether the question itself was stored depends on where it failed (API down: no; model down: yes),
  // so the note only states what is certain; the error banner says why.
  unanswered: "Belum dijawab.",
  interrupted: "Jawaban terputus dan tidak disimpan.",
  stopped: "Dihentikan. Jawaban ini tidak disimpan.",
};

/** The conversation as a transcript. Message text is rendered as plain text, never as HTML (prevents XSS). */
export function MessageList({ messages, phase, model }: MessageListProps) {
  const scrollerRef = useRef<HTMLDivElement>(null);
  const stickRef = useRef(true);

  useEffect(() => {
    const scroller = scrollerRef.current;
    if (scroller && stickRef.current) {
      scroller.scrollTop = scroller.scrollHeight;
    }
  }, [messages, phase]);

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
        {phase !== "loading" && messages.length === 0 && <EmptyState model={model} />}
        <ol className="space-y-8" aria-busy={phase === "waiting" || phase === "streaming"}>
          {messages.map((message) => (
            <li key={message.key}>{message.role === "user" ? <UserTurn message={message} /> : <AssistantTurn message={message} />}</li>
          ))}
        </ol>
        {phase === "waiting" && (
          <p className="mt-8 text-[0.9375rem] text-muted">
            Menunggu jawaban pertama dari model… Saat model baru dimuat ke GPU, ini bisa makan beberapa detik.
          </p>
        )}
      </div>
    </div>
  );
}

function EmptyState({ model }: { model: string | null }) {
  return (
    <div className="pt-[12vh]">
      <h2 className="max-w-[20ch] font-display text-balance text-[2.25rem] leading-[1.1] font-semibold tracking-tight md:text-[2.75rem]">
        Semua yang Anda ketik tetap di komputer ini.
      </h2>
      <p className="mt-5 max-w-[52ch] text-[1.0625rem] leading-relaxed text-muted">
        Jawaban dibuat oleh {model ? <strong className="font-semibold text-ink">{shortModelName(model)}</strong> : "model lokal"} lewat
        Ollama di mesin ini, dan riwayatnya disimpan di PostgreSQL lokal. Tidak ada yang dikirim ke internet.
      </p>
    </div>
  );
}

function UserTurn({ message }: { message: ChatMessage }) {
  return (
    <div className="border-l-[3px] border-accent pl-4">
      <p className="text-[0.8125rem] font-semibold text-muted">Anda</p>
      <p className="mt-1 text-base leading-relaxed break-words whitespace-pre-wrap">{message.content}</p>
      <StateNote state={message.state} />
    </div>
  );
}

function AssistantTurn({ message }: { message: ChatMessage }) {
  const streaming = message.state === "streaming";

  return (
    <div className="pl-[calc(3px+1rem)]">
      <p className="text-[0.8125rem] font-semibold text-muted" title={message.model ?? undefined}>
        {message.model ? shortModelName(message.model) : "Asisten"}
      </p>
      <p className={`mt-1 text-base leading-relaxed break-words whitespace-pre-wrap ${streaming ? "reply-caret" : ""}`}>
        {message.content}
      </p>
      {message.stats && (
        <p className="mt-3 flex flex-wrap items-baseline gap-x-3 gap-y-1">
          <span className="font-display text-[0.9375rem] font-semibold text-accent tabular-nums">{formatSpeed(message.stats)}</span>
          <span className="text-[0.8125rem] text-muted tabular-nums">{describeStats(message.stats)}</span>
        </p>
      )}
      <StateNote state={message.state} />
    </div>
  );
}

function StateNote({ state }: { state: MessageState }) {
  const note = notes[state];
  return note ? <p className="mt-2 text-[0.8125rem] text-alert">{note}</p> : null;
}
