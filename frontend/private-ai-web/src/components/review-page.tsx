"use client";

import Link from "next/link";
import { useCallback, useEffect, useRef, useState } from "react";
import { chatApi, reviewApi, testQuestionApi } from "@/lib/api-client";
import type {
  AnswerSourceDto,
  CreateTestQuestionRequest,
  ReviewDecision,
  ReviewItemDto,
  ReviewListDto,
  ReviewReason,
  TestQuestionDto,
} from "@/lib/api-types";
import { formatDateTime } from "@/lib/format";
import { describeCheckMarks, reasonLabel, reviewReasons, sourceLabel } from "@/lib/review";
import { ErrorBanner } from "./error-banner";
import { ReviewDetails } from "./review-details";
import { TestQuestionList } from "./test-question-list";

/** Value of the filter that shows every reason. */
const AllReasons = "all";

const decided: Record<ReviewDecision, string> = {
  done: "Ditandai selesai.",
  ignored: "Diabaikan.",
};

/**
 * /tinjauan: the answers that went wrong, how each was made, and what is done about it. It is for who looks after the application,
 * so the menu does not name it; it is opened by its address.
 */
export function ReviewPage() {
  const [reason, setReason] = useState<ReviewReason | null>(null);
  const [list, setList] = useState<ReviewListDto | null>(null);
  const [sources, setSources] = useState<AnswerSourceDto[]>([]);
  // One at a time, so that a citation always points at the passage of the answer that is open.
  const [openId, setOpenId] = useState<string | null>(null);
  const [notice, setNotice] = useState("");
  const [error, setError] = useState<unknown>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const [questions, setQuestions] = useState<TestQuestionDto[] | null>(null);
  const questionsHeadingRef = useRef<HTMLHeadingElement>(null);
  // The list that was asked for last: an older answer that comes in later is not shown.
  const requestRef = useRef(0);

  const refresh = useCallback(() => {
    const request = ++requestRef.current;
    return reviewApi.list(reason).then(
      (loaded) => {
        if (request === requestRef.current) {
          setList(loaded);
        }
      },
      (failure: unknown) => setError(failure),
    );
  }, [reason]);

  useEffect(() => {
    void refresh();
  }, [refresh]);
  const refreshQuestions = useCallback(() => testQuestionApi.list().then(setQuestions, setError), []);
  useEffect(() => {
    chatApi.getSources().then(setSources, setError);
    void refreshQuestions();
  }, [refreshQuestions]);

  /** Does what takes an answer off the list, and says so. */
  const settle = async (item: ReviewItemDto, act: () => Promise<void>, done: string) => {
    try {
      await act();
      setOpenId(null);
      setNotice(`${done} “${item.question}” tidak ada lagi di daftar.`);
      // The button that had the focus goes away with its answer.
      headingRef.current?.focus();
    } catch (failure) {
      setError(failure);
    }
    await refresh();
  };

  const makeTest = async (item: ReviewItemDto, request: CreateTestQuestionRequest) => {
    await settle(item, () => testQuestionApi.create(request), "Disimpan sebagai soal uji.");
    await refreshQuestions();
  };

  const deleteQuestion = async (question: TestQuestionDto) => {
    try {
      await testQuestionApi.remove(question.id);
      questionsHeadingRef.current?.focus();
    } catch (failure) {
      setError(failure);
    }
    await refreshQuestions();
  };

  const checkMarks = list && describeCheckMarks(list.checkMarks);

  return (
    <main className="min-h-dvh">
      <div className="mx-auto w-full max-w-[60rem] px-5 py-8 md:px-8">
        <Link href="/" className="text-[0.875rem] font-semibold text-accent underline-offset-2 hover:underline">
          Kembali ke chat
        </Link>
        <h1 className="mt-6 font-display text-[2.25rem] leading-[1.1] font-semibold tracking-tight md:text-[2.75rem]">Tinjauan</h1>
        <p className="mt-3 max-w-[62ch] text-[1.0625rem] leading-relaxed text-muted">
          Jawaban yang bermasalah menurut aplikasi, dan yang dulu dinilai salah. Buka satu untuk melihat bagaimana jawabannya dibuat,
          lalu tandai selesai kalau penyebabnya sudah ditangani, abaikan kalau tidak perlu tindakan, atau jadikan soal uji.
        </p>
        {checkMarks && <p className="mt-4 max-w-[70ch] rounded-md bg-accent-wash px-4 py-3 text-[0.9375rem]">{checkMarks}</p>}

        {error !== null && (
          <div className="mt-6">
            <ErrorBanner error={error} onDismiss={() => setError(null)} />
          </div>
        )}

        <div className="mt-10 flex flex-wrap items-baseline justify-between gap-3">
          <h2 ref={headingRef} tabIndex={-1} className="font-display text-[1.25rem] font-semibold tracking-tight outline-none">
            Perlu ditinjau
          </h2>
          <label className="flex items-center gap-2 text-[0.8125rem] text-muted">
            Jenis masalah
            <select
              value={reason ?? AllReasons}
              onChange={(event) => {
                setReason(reviewReasons.find(({ code }) => code === event.target.value)?.code ?? null);
                setOpenId(null);
              }}
              className="rounded-md border border-rule bg-paper px-2 py-1.5 text-[0.875rem] text-ink"
            >
              <option value={AllReasons}>Semua</option>
              {reviewReasons.map(({ code, label }) => (
                <option key={code} value={code}>
                  {label}
                </option>
              ))}
            </select>
          </label>
        </div>
        <p role="status" className="min-h-6 text-[0.875rem] text-muted">
          {notice}
        </p>

        {list === null && error === null && <p className="mt-4 text-muted">Memuat daftar…</p>}
        {list?.items.length === 0 && (
          <p className="mt-4 max-w-[60ch] text-muted">
            {reason === null
              ? "Tidak ada yang perlu ditinjau. Jawaban yang bermasalah menurut aplikasi akan muncul di sini."
              : `Tidak ada jawaban dengan masalah “${reasonLabel(reason)}”.`}
          </p>
        )}
        <ul className="mt-2 border-t border-rule empty:border-0">
          {list?.items.map((item) => (
            <ReviewRow
              key={item.questionId}
              item={item}
              sources={sources}
              open={item.questionId === openId}
              onToggle={() => setOpenId(item.questionId === openId ? null : item.questionId)}
              onDecide={(decision) => settle(item, () => reviewApi.decide(item.questionId, decision), decided[decision])}
              onMakeTest={(request) => makeTest(item, request)}
              onError={setError}
            />
          ))}
        </ul>

        <h2 ref={questionsHeadingRef} tabIndex={-1} className="mt-14 font-display text-[1.25rem] font-semibold tracking-tight outline-none">
          Soal uji
        </h2>
        <p className="mt-2 max-w-[62ch] text-[0.9375rem] text-muted">
          Jawaban salah yang dijadikan soal, supaya terlihat apakah sebuah perubahan memperbaikinya. Semuanya ditanyakan lagi dengan perintah{" "}
          <code className="rounded bg-shelf px-1 py-0.5 text-[0.875em] break-words">dotnet run --project backend/src/PrivateAI.API -- evaluate</code>.
        </p>
        {questions?.length === 0 && (
          <p className="mt-4 max-w-[60ch] text-muted">Belum ada soal uji. Buka satu jawaban di atas, lalu pilih “Jadikan soal uji”.</p>
        )}
        {questions !== null && questions.length > 0 && <TestQuestionList questions={questions} sources={sources} onDelete={deleteQuestion} />}
      </div>
    </main>
  );
}

function ReviewRow({
  item,
  sources,
  open,
  onToggle,
  onDecide,
  onMakeTest,
  onError,
}: {
  item: ReviewItemDto;
  sources: AnswerSourceDto[];
  open: boolean;
  onToggle: () => void;
  onDecide: (decision: ReviewDecision) => Promise<void>;
  onMakeTest: (request: CreateTestQuestionRequest) => Promise<void>;
  onError: (error: unknown) => void;
}) {
  const detailsId = `review-${item.questionId}`;
  return (
    <li className="border-b border-rule">
      <button
        type="button"
        aria-expanded={open}
        aria-controls={open ? detailsId : undefined}
        onClick={onToggle}
        className="flex w-full items-baseline gap-3 px-1 py-3 text-left hover:bg-shelf"
      >
        <span aria-hidden="true" className={`text-muted transition-transform motion-reduce:transition-none ${open ? "rotate-90" : ""}`}>
          ›
        </span>
        <span className="min-w-0 flex-1">
          <span className={`block break-words ${open ? "font-semibold" : "line-clamp-2"}`}>{item.question}</span>
          <span className="mt-1 flex flex-wrap items-baseline gap-x-3 gap-y-1 text-[0.8125rem] text-muted">
            {item.reasons.map((reason) => (
              <span key={reason} className="rounded bg-alert-wash px-1.5 py-0.5 font-semibold text-alert">
                {reasonLabel(reason)}
              </span>
            ))}
            {item.source && <span>{sourceLabel(sources, item.source)}</span>}
            <span className="tabular-nums">{formatDateTime(item.askedAt)}</span>
          </span>
        </span>
      </button>
      {open && (
        <div id={detailsId} className="pr-1 pb-6 pl-6">
          <ReviewDetails item={item} sources={sources} onDecide={onDecide} onMakeTest={onMakeTest} onError={onError} />
        </div>
      )}
    </li>
  );
}
