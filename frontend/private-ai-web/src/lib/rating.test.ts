import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { canRate, describeWhatIsWrong } from "./rating.ts";
import type { MessageRatingDto } from "./api-types.ts";

const wrong: MessageRatingDto = { verdict: "wrong", reason: null, correction: null, ratedAt: "2026-12-31T02:00:00Z" };

describe("canRate", () => {
  it("is for saved answers only", () => {
    assert.equal(canRate({ role: "assistant", state: "saved", choices: null, notes: null }), true);
    assert.equal(canRate({ role: "user", state: "saved", choices: null, notes: null }), false);
    assert.equal(canRate({ role: "assistant", state: "streaming", choices: null, notes: null }), false);
    assert.equal(canRate({ role: "assistant", state: "stopped", choices: null, notes: null }), false);
  });

  it("is not for a reply that asks which question was meant", () => {
    assert.equal(canRate({ role: "assistant", state: "saved", choices: [{ letter: "A", question: "Cuti tahunan?" }], notes: null }), false);
  });

  it("is for an answer that used notes, and not for a reply that only saved one", () => {
    const reply = { role: "assistant", state: "saved", choices: null } as const;
    assert.equal(canRate({ ...reply, notes: { read: ["n1"], saved: null, mayReplace: null, listed: null } }), true);
    assert.equal(canRate({ ...reply, notes: { read: [], saved: "n1", mayReplace: null, listed: null } }), false);
  });
});

describe("describeWhatIsWrong", () => {
  it("says what the user added, and nothing when they added nothing", () => {
    assert.equal(describeWhatIsWrong(null), null);
    assert.equal(describeWhatIsWrong({ ...wrong, verdict: "right" }), null);
    assert.equal(describeWhatIsWrong(wrong), null);
    assert.equal(describeWhatIsWrong({ ...wrong, reason: "wrongData" }), "Angka atau datanya salah.");
    assert.equal(describeWhatIsWrong({ ...wrong, correction: "14 hari." }), "Yang benar: 14 hari.");
    assert.equal(
      describeWhatIsWrong({ ...wrong, reason: "wrongSource", correction: "Lihat SOP cuti." }),
      "Sumbernya salah. Yang benar: Lihat SOP cuti.",
    );
  });
});
