import Link from "next/link";
import { useEffect, useRef } from "react";
import { canChoose, type ChatMessage, type ChatPhase, type MessageState } from "@/lib/chat-state";
import type { AnswerSourceDto, MessageChoiceDto, MessageSourceDto, RateReplyRequest, ToolCallDto } from "@/lib/api-types";
import { ChoosingSourceText, DocumentsSource, answeredFrom, listedSources, lookupsHeading, waitingText } from "@/lib/answer-source";
import { textAroundChoices } from "@/lib/choices";
import { splitCitations } from "@/lib/citations";
import {
  describeCheck,
  describeLookup,
  describeSource,
  describeSourceVersion,
  describeStats,
  formatSpeed,
  hrLookups,
  shortModelName,
} from "@/lib/format";
import { canRate } from "@/lib/rating";
import { ChartView } from "./chart-view";
import { ReplyRating } from "./reply-rating";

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
export function MessageList({ messages, phase, model, sources, readyDocuments, onChoose, onRate }: MessageListProps) {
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
        {phase !== "loading" && messages.length === 0 && (
          <EmptyState model={model} sources={listedSources(sources)} readyDocuments={readyDocuments} />
        )}
        <ol className="space-y-8" aria-busy={phase === "waiting" || phase === "streaming"}>
          {messages.map((message) => (
            <li key={message.key}>
              {message.role === "user" ? (
                <UserTurn message={message} />
              ) : (
                <AssistantTurn
                  message={message}
                  sources={sources}
                  onChoose={canChoose(messages, message, phase) ? onChoose : null}
                  onRate={(rating) => onRate(message.key, rating)}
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

function UserTurn({ message }: { message: ChatMessage }) {
  return (
    <div className="border-l-[3px] border-accent pl-4">
      <p className="text-[0.8125rem] font-semibold text-muted">Anda</p>
      <p className="mt-1 text-base leading-relaxed break-words whitespace-pre-wrap">{message.content}</p>
      <StateNote state={message.state} />
    </div>
  );
}

function AssistantTurn({
  message,
  sources,
  onChoose,
  onRate,
}: {
  message: ChatMessage;
  sources: AnswerSourceDto[];
  /** Null when the choices of this reply can no longer be chosen. */
  onChoose: ((choice: MessageChoiceDto) => void) | null;
  onRate: (rating: RateReplyRequest | null) => Promise<boolean>;
}) {
  const streaming = message.state === "streaming";
  const lookups = hrLookups(message.toolCalls ?? []);
  // Nothing to show yet: say what the reply is waiting for, from the answer source the API chose.
  const waiting = streaming && message.content === "" && lookups.length === 0;
  const check = describeCheck(message.check);

  return (
    <div className="pl-[calc(3px+1rem)]">
      <p className="text-[0.8125rem] font-semibold text-muted">
        <span title={message.model ?? undefined}>{message.model ? shortModelName(message.model) : "Asisten"}</span>
        {message.answerSource && <span className="font-normal"> · {answeredFrom(message.answerSource, message.answerSourceLabel)}</span>}
      </p>
      {lookups.length > 0 && (
        <ToolCallList
          heading={lookupsHeading(sources, message.answerSource, message.answerSourceLabel)}
          toolCalls={lookups}
        />
      )}
      {message.toolCalls?.map((call, index) => (call.chart ? <ChartView key={index} chart={call.chart} call={call} /> : null))}
      {waiting && (
        <p className="mt-1 text-[0.9375rem] text-muted">
          {message.answerSource ? waitingText(sources, message.answerSource) : ChoosingSourceText}
        </p>
      )}
      {message.choices ? (
        <ChoiceList content={message.content} choices={message.choices} onChoose={onChoose} />
      ) : (
        <ReplyText message={message} streaming={streaming} />
      )}
      {check && <p className="mt-3 rounded-md bg-alert-wash px-3 py-2 text-[0.875rem] leading-relaxed text-alert">{check}</p>}
      {message.sources && message.sources.length > 0 && !streaming && <SourceList messageKey={message.key} sources={message.sources} />}
      {/* The application writes some replies itself, such as "tidak ditemukan": no model, so no speed. */}
      {message.stats && message.stats.completionTokens > 0 && (
        <p className="mt-3 flex flex-wrap items-baseline gap-x-3 gap-y-1">
          <span className="font-display text-[0.9375rem] font-semibold text-accent tabular-nums">{formatSpeed(message.stats)}</span>
          <span className="text-[0.8125rem] text-muted tabular-nums">{describeStats(message.stats)}</span>
        </p>
      )}
      {canRate(message) && <ReplyRating rating={message.rating} onRate={onRate} />}
      <StateNote state={message.state} />
    </div>
  );
}

/** The reply, with its citations as links to the passages below it. */
function ReplyText({ message, streaming }: { message: ChatMessage; streaming: boolean }) {
  return (
    <p className={`mt-1 text-base leading-relaxed break-words whitespace-pre-wrap ${streaming ? "reply-caret" : ""}`}>
      {splitCitations(message.content, message.sources?.length ?? 0).map((part, index) =>
        part.citation === undefined ? (
          part.text
        ) : (
          <a
            key={index}
            href={`#${sourceId(message.key, part.citation)}`}
            onClick={() => openSource(sourceId(message.key, part.citation!))}
            className="font-display font-semibold text-accent underline-offset-2 hover:underline"
          >
            {part.text}
          </a>
        ),
      )}
    </p>
  );
}

/** A reply that asks which question was meant: each one is a button while it can be chosen, and plain text after that. */
function ChoiceList({
  content,
  choices,
  onChoose,
}: {
  content: string;
  choices: MessageChoiceDto[];
  onChoose: ((choice: MessageChoiceDto) => void) | null;
}) {
  const text = textAroundChoices(content, choices);
  return (
    <div className="mt-1 text-base leading-relaxed break-words">
      <p className="whitespace-pre-wrap">{text.before}</p>
      <ul className={onChoose ? "my-3 space-y-2" : "my-1"}>
        {choices.map((choice) => (
          <li key={choice.letter}>
            {onChoose ? (
              <button
                type="button"
                onClick={() => onChoose(choice)}
                className="flex w-full gap-3 rounded-md border border-rule px-3 py-2 text-left hover:border-accent hover:bg-accent-wash"
              >
                <span className="font-display font-semibold text-accent">{choice.letter}.</span>
                <span className="min-w-0">{choice.question}</span>
              </button>
            ) : (
              `${choice.letter}. ${choice.question}`
            )}
          </li>
        ))}
      </ul>
      {text.after !== "" && <p className="text-[0.9375rem] whitespace-pre-wrap text-muted">{text.after}</p>}
    </div>
  );
}

/** The lookups the model made, in order, before the reply text that is based on them. */
function ToolCallList({ heading, toolCalls }: { heading: string; toolCalls: ToolCallDto[] }) {
  return (
    <div className="mt-2 mb-3">
      <p className="text-[0.8125rem] text-muted">{heading}</p>
      <ul className="mt-1 space-y-0.5 border-l-2 border-accent-wash pl-3 text-[0.875rem] tabular-nums">
        {toolCalls.map((call, index) => (
          <li key={index} className={call.succeeded ? "text-ink" : "text-alert"}>
            {describeLookup(call)}
          </li>
        ))}
      </ul>
    </div>
  );
}

/** The passages the reply was given, numbered as cited; each opens to show its text. */
function SourceList({ messageKey, sources }: { messageKey: string; sources: MessageSourceDto[] }) {
  return (
    <section aria-label="Sumber" className="mt-4">
      <h3 className="text-[0.8125rem] text-muted">Sumber</h3>
      <ol className="mt-1 space-y-1">
        {sources.map((source) => {
          const version = describeSourceVersion(source);
          return (
            <li key={source.number} id={sourceId(messageKey, source.number)} className="scroll-mt-6">
              <details>
                <summary className="flex cursor-pointer gap-2 text-[0.875rem] marker:text-muted">
                  <span className="font-display font-semibold text-accent tabular-nums">[{source.number}]</span>
                  <span className="min-w-0 break-words">
                    {describeSource(source)}
                    {version && <span className="text-muted"> · {version}</span>}
                  </span>
                </summary>
                <blockquote className="mt-1 mb-2 ml-6 border-l-2 border-rule pl-3 text-[0.875rem] leading-relaxed break-words whitespace-pre-wrap text-muted">
                  {source.text}
                </blockquote>
              </details>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

function sourceId(messageKey: string, number: number): string {
  return `source-${messageKey}-${number}`;
}

/** A citation link jumps to its source; this also unfolds it so the passage is visible. */
function openSource(id: string) {
  document.getElementById(id)?.querySelector("details")?.setAttribute("open", "");
}

function StateNote({ state }: { state: MessageState }) {
  const note = notes[state];
  return note ? <p className="mt-2 text-[0.8125rem] text-alert">{note}</p> : null;
}
