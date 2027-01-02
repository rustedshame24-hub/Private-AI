import { memo, type ReactNode } from "react";
import type { AnswerSourceDto, EarlierConversationDto, KeyNumberDto, LatestTablesDto, MessageChoiceDto, MessageSourceDto, RateReplyRequest, ToolCallDto } from "@/lib/api-types";
import { ChoosingSourceText, PlainChatSource, answeredFrom, lookupsHeading, systemOf, waitingText } from "@/lib/answer-source";
import type { ChatMessage, MessageState } from "@/lib/chat-state";
import { textAroundChoices } from "@/lib/choices";
import {
  describeCheck,
  describeDay,
  describeSource,
  describeSourceVersion,
  describeStats,
  formatSpeed,
  keyNumberOf,
  shortModelName,
  shownLookups,
} from "@/lib/format";
import { noteOfCorrection } from "@/lib/memory";
import { canRate } from "@/lib/rating";
import { ChartView } from "./chart-view";
import { LatestTables } from "./latest-tables";
import { ReplyMarkdown } from "./reply-markdown";
import { ReplyNotes, type NoteActions } from "./reply-notes";
import { ReplyProposal } from "./reply-proposal";
import { ReplyRating } from "./reply-rating";
import { TableView } from "./table-view";

// One turn of a conversation, as the chat and the review page show it. What the user typed is rendered as plain text, and a
// reply as markdown that can neither load nor run anything (lib/markdown.ts).

const notes: Partial<Record<MessageState, string>> = {
  // Whether the question itself was stored depends on where it failed (API down: no; model down: yes),
  // so the note only states what is certain; the error banner says why.
  unanswered: "Belum dijawab.",
  interrupted: "Jawaban terputus dan tidak disimpan.",
  stopped: "Dihentikan. Jawaban ini tidak disimpan.",
};

export const UserTurn = memo(function UserTurn({ message }: { message: ChatMessage }) {
  return (
    <div className="border-l-[3px] border-accent pl-4">
      <p className="text-[0.8125rem] font-semibold text-muted">Anda</p>
      <p className="mt-1 text-base leading-relaxed break-words whitespace-pre-wrap">{message.content}</p>
      <StateNote state={message.state} />
    </div>
  );
});

export const AssistantTurn = memo(function AssistantTurn({
  message,
  sources,
  onChoose,
  onRate,
  onFetchRows,
  onOpenConversation,
  question,
  noteActions,
}: {
  message: ChatMessage;
  sources: AnswerSourceDto[];
  /** Null when the choices of this reply can no longer be chosen. */
  onChoose: ((choice: MessageChoiceDto) => void) | null;
  /** Null where replies are only shown. */
  onRate: ((messageId: string, rating: RateReplyRequest | null) => Promise<boolean>) | null;
  /** Looks up again the rows a reply was answered from, or null when that fails. Null where only what was saved is shown. */
  onFetchRows: ((messageId: string) => Promise<LatestTablesDto | null>) | null;
  /** Null where conversations cannot be opened. */
  onOpenConversation: ((id: string) => void) | null;
  /** What the user asked; null when that is not known. */
  question: string | null;
  /** Null where notes are only counted. */
  noteActions: NoteActions | null;
}) {
  const streaming = message.state === "streaming";
  const lookups = shownLookups(message.toolCalls);
  const keyNumber = keyNumberOf(lookups);
  // Nothing to show yet: say what the reply is waiting for, from the answer source the API chose.
  const waiting = streaming && message.content === "" && lookups.length === 0;
  const check = describeCheck(message.check);
  // The application writes some replies itself, such as "tidak ditemukan": no model, so no speed.
  const byModel = (message.stats?.completionTokens ?? 0) > 0;
  // What is wrong in a document or a system is put right there, not by a note.
  const noteOf =
    noteActions && question !== null && message.answerSource === PlainChatSource
      ? (correction: string) => noteOfCorrection(question, correction)
      : null;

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
      {keyNumber && <KeyNumber number={keyNumber} />}
      {lookups.map((call, index) =>
        call.chart ? (
          <ChartView
            key={index}
            chart={call.chart}
            call={call}
            system={systemOf(sources, message.answerSource, message.answerSourceLabel)}
          />
        ) : null,
      )}
      {lookups.map((call, index) => (call.table ? <TableView key={index} table={call.table} call={call} /> : null))}
      {onFetchRows && message.toolCalls?.some((call) => call.canFetchRows) && (
        <LatestTables calls={message.toolCalls} onFetch={() => onFetchRows(message.key)} />
      )}
      {waiting && (
        <p className="mt-1 text-[0.9375rem] text-muted">
          {message.answerSource ? waitingText(sources, message.answerSource) : ChoosingSourceText}
        </p>
      )}
      {message.choices ? (
        <ChoiceList content={message.content} choices={message.choices} onChoose={onChoose} />
      ) : (
        <ReplyText message={message} streaming={streaming} onOpenConversation={onOpenConversation} />
      )}
      {check && <p className="mt-3 rounded-md bg-alert-wash px-3 py-2 text-[0.875rem] leading-relaxed text-alert">{check}</p>}
      {message.sources && message.sources.length > 0 && !streaming && <SourceList messageKey={message.key} sources={message.sources} />}
      {/* A reply of the application itself names them in its text already. */}
      {message.earlierConversations && message.earlierConversations.length > 0 && byModel && (
        <EarlierConversationList conversations={message.earlierConversations} onOpen={onOpenConversation} />
      )}
      {message.notes && !streaming && <ReplyNotes notes={message.notes} actions={noteActions} />}
      {message.stats && byModel && (
        <p className="mt-3 flex flex-wrap items-baseline gap-x-3 gap-y-1">
          <span className="font-display text-[0.9375rem] font-semibold text-accent tabular-nums">{formatSpeed(message.stats)}</span>
          <span className="text-[0.8125rem] text-muted tabular-nums">{describeStats(message.stats)}</span>
        </p>
      )}
      {onRate && canRate(message) && (
        <ReplyRating
          rating={message.rating}
          onRate={(rating) => onRate(message.key, rating)}
          noteOf={noteOf}
          onRemember={noteActions?.onRemember ?? null}
        />
      )}
      {noteActions && message.state === "saved" && <ReplyProposal replyId={message.key} actions={noteActions} />}
      <StateNote state={message.state} />
    </div>
  );
});

const citationStyle = "font-display font-semibold text-accent underline-offset-2 hover:underline";

/** The reply, with its citations as links to the passages below it, or to the conversations they name. */
function ReplyText({
  message,
  streaming,
  onOpenConversation,
}: {
  message: ChatMessage;
  streaming: boolean;
  onOpenConversation: ((id: string) => void) | null;
}) {
  const conversations = message.earlierConversations ?? [];
  return (
    <ReplyMarkdown
      text={message.content}
      citable={message.sources?.length ?? conversations.length}
      streaming={streaming}
      drawCitation={(number, mark) =>
        conversations.length > 0 ? (
          <OpenConversation conversation={conversations[number - 1]} onOpen={onOpenConversation} className={citationStyle}>
            {mark}
          </OpenConversation>
        ) : (
          <a
            href={`#${sourceId(message.key, number)}`}
            onClick={() => openSource(sourceId(message.key, number))}
            className={citationStyle}
          >
            {mark}
          </a>
        )
      }
    />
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
            {call.description}
          </li>
        ))}
      </ul>
    </div>
  );
}

/** The answer at a glance: counted by code, so it is there before the model writes it and whatever it writes. */
function KeyNumber({ number }: { number: KeyNumberDto }) {
  return (
    <p className="mt-3 mb-4 text-[2.5rem] leading-none font-semibold">
      {number.value}
      {number.unit && <span className="ml-2 text-base font-normal text-muted">{number.unit}</span>}
    </p>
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

/** The conversations the reply was given, numbered as cited; each opens that conversation. */
function EarlierConversationList({
  conversations,
  onOpen,
}: {
  conversations: EarlierConversationDto[];
  onOpen: ((id: string) => void) | null;
}) {
  return (
    <section aria-label="Percakapan lama" className="mt-4">
      <h3 className="text-[0.8125rem] text-muted">Percakapan lama</h3>
      <ol className="mt-1 space-y-1">
        {conversations.map((conversation) => (
          <li key={conversation.number} className="flex gap-2 text-[0.875rem]">
            <span className="font-display font-semibold text-accent tabular-nums">[{conversation.number}]</span>
            <span className="min-w-0 break-words">
              <OpenConversation conversation={conversation} onOpen={onOpen} className="text-left underline-offset-2 hover:underline">
                {conversation.title}
              </OpenConversation>
              <span className="text-muted"> · {describeDay(conversation.at)}</span>
            </span>
          </li>
        ))}
      </ol>
    </section>
  );
}

/** Opens a conversation, or is plain text where that is not possible. Whether it still exists is only known after trying. */
function OpenConversation({
  conversation,
  onOpen,
  className,
  children,
}: {
  conversation: EarlierConversationDto;
  onOpen: ((id: string) => void) | null;
  className: string;
  children: ReactNode;
}) {
  return onOpen ? (
    <button type="button" onClick={() => onOpen(conversation.conversationId)} title={`Buka: ${conversation.title}`} className={className}>
      {children}
    </button>
  ) : (
    children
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
