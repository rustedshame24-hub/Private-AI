import { useState } from "react";
import type { AnswerSourceDto, TestQuestionDto, TestQuestionResultDto } from "@/lib/api-types";
import { formatDateTime } from "@/lib/format";
import { describeExpected, describeMistakes, describeScore } from "@/lib/test-question";

interface TestQuestionListProps {
  questions: TestQuestionDto[];
  sources: AnswerSourceDto[];
  onDelete: (question: TestQuestionDto) => Promise<void>;
}

/** The questions that are asked again at every evaluation, with what the right answer has. */
export function TestQuestionList({ questions, sources, onDelete }: TestQuestionListProps) {
  return (
    <ul className="mt-4 border-t border-rule">
      {questions.map((question) => (
        <TestQuestionRow key={question.id} question={question} sources={sources} onDelete={() => onDelete(question)} />
      ))}
    </ul>
  );
}

function TestQuestionRow({ question, sources, onDelete }: { question: TestQuestionDto; sources: AnswerSourceDto[]; onDelete: () => Promise<void> }) {
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);

  const remove = async () => {
    setBusy(true);
    await onDelete();
    setBusy(false);
  };

  return (
    <li className="border-b border-rule px-1 py-3">
      <div className="flex items-start justify-between gap-4">
        <div className="min-w-0 flex-1">
          {question.before && <p className="text-[0.875rem] break-words text-muted">Setelah “{question.before}”:</p>}
          <p className="break-words whitespace-pre-wrap">{question.question}</p>
          <p className="mt-1 text-[0.875rem] break-words text-muted">{describeExpected(question, sources).join(" ")}</p>
          {question.lastResult ? (
            <LastResult result={question.lastResult} sources={sources} />
          ) : (
            <p className="mt-1 text-[0.8125rem] text-muted tabular-nums">Dibuat {formatDateTime(question.createdAt)}, belum pernah diuji</p>
          )}
        </div>
        {!confirming && (
          <button
            type="button"
            aria-label={`Hapus soal uji ${question.question}`}
            onClick={() => setConfirming(true)}
            className="rounded px-1 text-[0.875rem] text-muted underline-offset-2 hover:text-alert hover:underline"
          >
            Hapus
          </button>
        )}
      </div>
      {confirming && (
        <div className="mt-2 flex flex-wrap items-center gap-4 rounded-md bg-alert-wash px-4 py-2 text-[0.875rem]">
          <p>Hapus soal ini beserta semua hasil evaluasinya?</p>
          <button type="button" autoFocus disabled={busy} onClick={remove} className="font-semibold text-alert underline-offset-2 hover:underline">
            Ya, hapus
          </button>
          <button type="button" onClick={() => setConfirming(false)} className="text-muted underline-offset-2 hover:underline">
            Batal
          </button>
        </div>
      )}
    </li>
  );
}

/** How it went the last time, with the answer: it may be the test question that is out of date. */
function LastResult({ result, sources }: { result: TestQuestionResultDto; sources: AnswerSourceDto[] }) {
  const isRight = result.right === result.asked;
  const mistakes = describeMistakes(result.mistakes, sources);
  return (
    <div className="mt-1.5 text-[0.875rem]">
      <p className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
        <span className={`rounded px-1.5 py-0.5 text-[0.8125rem] font-semibold ${isRight ? "bg-accent-wash text-accent" : "bg-alert-wash text-alert"}`}>
          {describeScore(result)}
        </span>
        <span className="text-[0.8125rem] text-muted tabular-nums">
          Evaluasi {result.run}, {formatDateTime(result.startedAt)}
        </span>
      </p>
      {mistakes && <p className="mt-1 break-words">{mistakes}</p>}
      {result.answer && (
        <details className="mt-1">
          <summary className="cursor-pointer text-muted">Jawabannya</summary>
          <p className="mt-1 break-words whitespace-pre-wrap">{result.answer}</p>
        </details>
      )}
    </div>
  );
}
