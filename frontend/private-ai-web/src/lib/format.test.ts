import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { describeStats, formatSpeed, groupByDay, shortModelName } from "./format.ts";

const stats = { promptTokens: 86, completionTokens: 32, durationSeconds: 1.6234, tokensPerSecond: 19.8 };

describe("formatting reply stats", () => {
  it("shows the speed with an Indonesian decimal comma", () => {
    assert.equal(formatSpeed(stats), "19,8 token/detik");
  });

  it("describes the reply size, time and context in one sentence", () => {
    assert.equal(describeStats(stats), "32 token dalam 1,6 detik, dari 86 token konteks");
  });

  it("uses thousand separators for big numbers", () => {
    assert.equal(describeStats({ ...stats, promptTokens: 3072 }), "32 token dalam 1,6 detik, dari 3.072 token konteks");
  });
});

describe("groupByDay", () => {
  // Local times, so the test gives the same answer in any time zone.
  const now = new Date(2026, 11, 17, 9, 30);
  const at = (day: number, hour = 12) => new Date(2026, 11, day, hour).toISOString();
  const item = (id: string, updatedAt: string) => ({ id, updatedAt });

  it("puts conversations under today, yesterday, the last 7 days and older, keeping their order", () => {
    const groups = groupByDay(
      [item("a", at(17, 8)), item("b", at(17, 0)), item("c", at(16, 23)), item("d", at(11)), item("e", at(10)), item("f", at(1))],
      now,
    );

    assert.deepEqual(
      groups.map((g) => [g.label, g.items.map((i) => i.id)]),
      [
        ["Hari ini", ["a", "b"]],
        ["Kemarin", ["c"]],
        ["7 hari terakhir", ["d"]],
        ["Lebih lama", ["e", "f"]],
      ],
    );
  });

  it("leaves out empty groups", () => {
    const groups = groupByDay([item("a", at(17))], now);

    assert.deepEqual(groups.map((g) => g.label), ["Hari ini"]);
  });
});

describe("shortModelName", () => {
  it("drops the build details after the size", () => {
    assert.equal(shortModelName("llama3.1:8b-instruct-q4_K_M"), "llama3.1:8b");
  });

  it("keeps names that have no build details", () => {
    assert.equal(shortModelName("qwen2.5:7b"), "qwen2.5:7b");
    assert.equal(shortModelName("mistral"), "mistral");
  });
});
