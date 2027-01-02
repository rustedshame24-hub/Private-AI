import { useEffect, useState } from "react";
import { chatApi, reviewApi } from "@/lib/api-client";
import type { AnswerSourceDto, CreateTestQuestionRequest, ReviewDecision, ReviewDto, ReviewItemDto, TraceDto } from "@/lib/api-types";
import { fromSaved, type ChatMessage } from "@/lib/chat-state";
import { describeWhatIsWrong } from "@/lib/rating";
import { describeStep, describeTrace, describeVersions } from "@/lib/review";
import { TestQuestionForm } from "./test-question-form";
import { AssistantTurn, UserTurn } from "./turns";

interface Loaded {
  review: ReviewDto;
  /** What was said before the question: a follow-up cannot be judged without it. */
  before: ChatMessage[];
  question: ChatMessage | null;
  reply: ChatMessage | null;
  /** What the user added when they rated the reply as wrong, which the chat asked for until 2027-01-02. */
  said: string | null;
}

interface ReviewDetailsProps {
  item: ReviewItemDto;
  sources: AnswerSourceDto[];
  onDecide: (decision: ReviewDecision) => Promise<void>;
  onMakeTest: (request: CreateTestQuestionRequest) => Promise<void>;
  onError: (error: unknown) => void;
}

/** One answer with everything to judge it by: what was asked and answered, what the user said about it, and how it was made. */
export function ReviewDetails({ item, sources, onDecide, onMakeTest, onError }: ReviewDetailsProps) {
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const [failed, setFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [makingTest, setMakingTest] = useState(false);
  const [cancelledTest, setCancelledTest] = useState(false);

  useEffect(() => {
    let closed = false;
    load(item).then(
      (result) => !closed && setLoaded(result),
      (error: unknown) => {
        if (!closed) {
          setFailed(true);
          onError(error);
        }
      },
    );
    return () => {
      closed = true;
    };
  }, [item, onError]);

  if (failed) {
    return <p className="text-muted">Rinciannya tidak bisa dimuat.</p>;
  }
  if (loaded === null) {
    return <p className="text-muted">Memuat rinciannya…</p>;
  }

  const { review, before, question, reply, said } = loaded;
  const { trace } = review;
  const decide = async (decision: ReviewDecision) => {
    setBusy(true);
    await onDecide(decision);
    setBusy(false);
  };
  const cancelTest = () => {
    setMakingTest(false);
    setCancelledTest(true);
  };

  return (
    <div className="space-y-6">
      {before.length > 0 && (
        <details>
          <summary className="cursor-pointer text-[0.875rem] text-muted">Percakapan sebelumnya ({before.length} pesan)</summary>
          <div className="mt-4 space-y-6 border-b border-rule pb-6">
            {before.map((message) => (
              <Turn key={message.key} message={message} sources={sources} />
            ))}
          </div>
        </details>
      )}
      {question && <Turn message={question} sources={sources} />}
      {reply && <Turn message={reply} sources={sources} />}
      {item.reasons.includes("ratedWrong") && (
        <section className="rounded-md bg-alert-wash px-4 py-3 text-[0.9375rem]">
          <h3 className="font-semibold text-alert">Dinilai salah oleh pengguna</h3>
          <p className="mt-1 break-words whitespace-pre-wrap">{said ?? "Tanpa alasan."}</p>
        </section>
      )}

      <section>
        <h3 className="font-semibold">Bagaimana jawabannya dibuat</h3>
        {trace ? <Trace trace={trace} sources={sources} /> : <p className="mt-1 text-muted">Tidak tercatat, karena ditanyakan sebelum jejak disimpan.</p>}
      </section>

      {makingTest ? (
        <TestQuestionForm review={review} sources={sources} onSave={onMakeTest} onCancel={cancelTest} />
      ) : (
        <div className="flex flex-wrap gap-3">
          <button
            type="button"
            disabled={busy}
            onClick={() => decide("done")}
            className="rounded-md bg-accent px-4 py-2 text-[0.9375rem] font-semibold text-accent-ink hover:opacity-90 disabled:opacity-60"
          >
            Selesai
          </button>
          <button
            type="button"
            disabled={busy}
            onClick={() => decide("ignored")}
            className="rounded-md border border-rule px-4 py-2 text-[0.9375rem] hover:border-accent disabled:opacity-60"
          >
            Abaikan
          </button>
          <button
            type="button"
            disabled={busy}
            // "Batal", which had the focus, is gone.
            autoFocus={cancelledTest}
            onClick={() => setMakingTest(true)}
            className="rounded-md border border-rule px-4 py-2 text-[0.9375rem] hover:border-accent disabled:opacity-60"
          >
            Jadikan soal uji
          </button>
        </div>
      )}
    </div>
  );
}

async function load(item: ReviewItemDto): Promise<Loaded> {
  const [review, conversation] = await Promise.all([reviewApi.get(item.questionId), chatApi.getConversation(item.conversationId)]);
  const messages = conversation.messages.map(fromSaved);
  const at = messages.findIndex((message) => message.key === item.questionId);
  return {
    review,
    before: messages.slice(0, Math.max(at, 0)),
    question: messages[at] ?? null,
    reply: messages.find((message) => message.key === item.replyId) ?? null,
    said: describeWhatIsWrong(conversation.messages.find((message) => message.id === item.replyId)?.rating ?? null),
  };
}

function Turn({ message, sources }: { message: ChatMessage; sources: AnswerSourceDto[] }) {
  return message.role === "user" ? (
    <UserTurn message={message} />
  ) : (
    <AssistantTurn message={message} sources={sources} onChoose={null} onFetchRows={null} onOpenConversation={null} noteActions={null} />
  );
}

function Trace({ trace, sources }: { trace: TraceDto; sources: AnswerSourceDto[] }) {
  return (
    <>
      <ul className="mt-1 space-y-1 text-[0.9375rem] leading-relaxed">
        {describeTrace(trace, sources).map((line, index) => (
          <li key={index} className="break-words">
            {line}
          </li>
        ))}
      </ul>
      <details className="mt-3 text-[0.875rem]">
        <summary className="cursor-pointer text-muted">Waktu per tahap dan versi yang dipakai</summary>
        <ol className="mt-2 list-decimal space-y-0.5 pl-5 tabular-nums">
          {trace.steps.map((step, index) => (
            <li key={index}>{describeStep(step)}</li>
          ))}
        </ol>
        <p className="mt-3 break-words text-muted">{describeVersions(trace)}.</p>
        {trace.traceId && <p className="mt-1 break-all text-muted">ID di log: {trace.traceId}</p>}
      </details>
    </>
  );
}
