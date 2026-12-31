import { describe, it } from "node:test";
import assert from "node:assert/strict";
import type { AnswerSourceDto, ReviewDto, TestQuestionDto } from "./api-types.ts";
import {
  MaxPhrases,
  describeExpected,
  describeMistakes,
  describeScore,
  draftFrom,
  problemWith,
  relativeDateIn,
  toRequest,
  type TestQuestionDraft,
} from "./test-question.ts";

const sources: AnswerSourceDto[] = [{ id: "attendance", label: "Absensi", about: null, system: null }];

function review(changes: { source?: string | null; messageKind?: string; answeredAs?: string | null; goesOnFrom?: string | null }): ReviewDto {
  return {
    item: {
      questionId: "q1",
      conversationId: "c1",
      replyId: "r1",
      askedAt: "2026-12-31T09:00:00Z",
      question: "kalau Gudang?",
      source: changes.source === undefined ? "attendance" : changes.source,
      reasons: ["ratedWrong"],
    },
    trace: changes.messageKind
      ? ({ messageKind: changes.messageKind, question: changes.answeredAs ?? null } as ReviewDto["trace"])
      : null,
    goesOnFrom: changes.goesOnFrom ?? null,
  };
}

const draft: TestQuestionDraft = {
  question: "Berapa hari cuti?",
  before: "",
  source: "documents",
  mustBeNotFound: false,
  mustSay: "14 hari",
  mustNotSay: "",
};

describe("draftFrom", () => {
  it("starts from the question and where it was answered from", () => {
    assert.deepEqual(draftFrom(review({}), sources), {
      question: "kalau Gudang?",
      before: "",
      source: "attendance",
      mustBeNotFound: false,
      mustSay: "",
      mustNotSay: "",
    });
  });

  it("takes along the question a follow-up goes on from", () => {
    assert.equal(draftFrom(review({ messageKind: "followUp", goesOnFrom: "absensi Produksi 1 Desember 2026" }), sources).before, "absensi Produksi 1 Desember 2026");
  });

  it("writes out the choice the user made with a letter, which means nothing without its choices", () => {
    assert.equal(draftFrom(review({ messageKind: "choice", answeredAs: "Absensi Gudang hari Senin" }), sources).question, "Absensi Gudang hari Senin");
  });

  it("leaves the source open when there was none, or it can no longer be asked", () => {
    assert.equal(draftFrom(review({ source: null }), sources).source, "");
    assert.equal(draftFrom(review({ source: "gudang" }), sources).source, "");
  });
});

describe("toRequest", () => {
  it("sends one phrase per line, without empty ones", () => {
    assert.deepEqual(toRequest("q1", { ...draft, before: " ", mustSay: "14 hari/empat belas hari\n\n  Budi ", mustNotSay: "12 hari\r\n" }), {
      questionId: "q1",
      question: "Berapa hari cuti?",
      before: null,
      source: "documents",
      mustBeNotFound: false,
      mustSay: ["14 hari/empat belas hari", "Budi"],
      mustNotSay: ["12 hari"],
    });
  });

  it("does not look for words in an answer that must say there is none, but keeps what may not be made up", () => {
    const request = toRequest("q1", { ...draft, mustBeNotFound: true, mustNotSay: "Rp" });
    assert.deepEqual([request.mustBeNotFound, request.mustSay, request.mustNotSay], [true, [], ["Rp"]]);
  });
});

describe("problemWith", () => {
  it("accepts what the API accepts, also without words", () => {
    assert.equal(problemWith(draft), null);
    assert.equal(problemWith({ ...draft, mustSay: "" }), null);
  });

  it("says what is missing or can never be found", () => {
    assert.match(problemWith({ ...draft, question: " " })!, /pertanyaannya/);
    assert.match(problemWith({ ...draft, source: "" })!, /sumber/);
    assert.match(problemWith({ ...draft, mustSay: "a\n/" })!, /huruf atau angka/);
    assert.match(problemWith({ ...draft, mustNotSay: "x".repeat(201) })!, /200 karakter/);
    assert.match(problemWith({ ...draft, mustSay: Array(MaxPhrases + 1).fill("a").join("\n") })!, /20 baris/);
  });

  it("does not look at the words that will not be sent", () => {
    assert.equal(problemWith({ ...draft, mustBeNotFound: true, mustSay: "/" }), null);
  });
});

describe("relativeDateIn", () => {
  for (const [text, found] of [
    ["siapa yang sakit kemarin?", "kemarin"],
    ["rekap Bulan Ini", "Bulan Ini"],
    ["absensi minggu lalu", "minggu lalu"],
    ["data 7 hari terakhir", "7 hari terakhir"],
    ["siapa yang sakit tanggal 2 Desember 2026?", null],
    ["cuti hari Minggu", null],
  ] as const) {
    it(`${text} -> ${found}`, () => assert.equal(relativeDateIn(text), found));
  }
});

describe("describeExpected", () => {
  const question: TestQuestionDto = {
    id: "t1",
    question: "Berapa jam?",
    before: null,
    source: "attendance",
    mustBeNotFound: false,
    mustSay: ["4 jam/empat jam", "Budi"],
    mustNotSay: ["14 jam"],
    createdAt: "2026-12-31T09:00:00Z",
    lastResult: null,
  };

  it("says in sentences what the right answer has", () => {
    assert.deepEqual(describeExpected(question, sources), [
      "Dijawab dari Absensi.",
      "Harus ada: “4 jam” atau “empat jam”, dan “Budi”.",
      "Tidak boleh ada: “14 jam”.",
    ]);
  });

  it("says so when there must be no answer", () => {
    assert.deepEqual(describeExpected({ ...question, mustBeNotFound: true, mustSay: [], mustNotSay: [] }, sources), [
      "Dijawab dari Absensi.",
      "Harus dijawab tidak ditemukan.",
    ]);
  });
});

describe("describeScore", () => {
  for (const [right, asked, said] of [
    [1, 1, "Benar"],
    [3, 3, "Benar"],
    [0, 3, "Salah"],
    [2, 3, "2 dari 3 benar"],
  ] as const) {
    it(`${right}/${asked} -> ${said}`, () =>
      assert.equal(describeScore({ run: 1, startedAt: "", right, asked, mistakes: [], answer: null }), said));
  }
});

describe("describeMistakes", () => {
  it("says nothing about a right answer", () => assert.equal(describeMistakes([], sources), null));

  it("puts everything that is wrong in one sentence", () => {
    assert.equal(
      describeMistakes([{ kind: "wrongSource", detail: "attendance" }, { kind: "missingWords", detail: "4 jam/empat jam" }], sources),
      "Jawabannya diambil dari Absensi, dan tidak menyebut “4 jam” atau “empat jam”.",
    );
  });

  it("names why there is no answer", () => {
    assert.equal(describeMistakes([{ kind: "noAnswer", detail: "Unavailable" }], sources), "Jawabannya tidak ada: Ollama tidak menjawab.");
  });
});
