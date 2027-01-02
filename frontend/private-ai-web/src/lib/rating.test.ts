import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { describeWhatIsWrong } from "./rating.ts";
import type { MessageRatingDto } from "./api-types.ts";

const wrong: MessageRatingDto = { verdict: "wrong", reason: null, correction: null, ratedAt: "2026-12-31T02:00:00Z" };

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
