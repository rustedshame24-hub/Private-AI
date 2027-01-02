import { describe, it } from "node:test";
import assert from "node:assert/strict";
import {
  describeCheck,
  describeDay,
  describeSource,
  describeSourceVersion,
  describeStats,
  formatDateTime,
  formatFileSize,
  formatSpeed,
  groupByDay,
  keyNumberOf,
  shortModelName,
  shownLookups,
} from "./format.ts";
import type { ToolCallDto } from "./api-types.ts";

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

describe("describeSource", () => {
  it("names the file and the page of a PDF passage", () => {
    assert.equal(describeSource({ fileName: "kebijakan-cuti.pdf", pageNumber: 3 }), "kebijakan-cuti.pdf, hlm. 3");
  });

  it("names only the file when it has no pages", () => {
    assert.equal(describeSource({ fileName: "sop-mold.md", pageNumber: null }), "sop-mold.md");
  });
});

describe("describeSourceVersion", () => {
  const uploadedAt = "2026-12-18T05:00:00Z";

  it("says when an ordinary document was uploaded", () => {
    assert.equal(describeSourceVersion({ version: 1, uploadedAt }), "diunggah 18 Des 2026");
  });

  it("names the version of a document that has more than one", () => {
    assert.equal(describeSourceVersion({ version: 2, uploadedAt }), "versi 2, diunggah 18 Des 2026");
  });

  it("says nothing for a reply saved before it was kept", () => {
    assert.equal(describeSourceVersion({ version: null, uploadedAt: null }), null);
  });
});

describe("describeDay", () => {
  it("names the day with its year, as an earlier conversation may be old", () => {
    assert.equal(describeDay("2027-01-03T12:00:00Z"), "3 Jan 2027");
  });
});

describe("describeCheck", () => {
  it("names the numbers that are not in the passages, as the reply writes them", () => {
    assert.equal(describeCheck({ numbers: ["1.540"], citations: [] }), "Perlu dicek: 1.540 tidak ada di sumbernya.");
    assert.equal(describeCheck({ numbers: ["14", "tiga"], citations: [] }), "Perlu dicek: 14 dan tiga tidak ada di sumbernya.");
  });

  it("names citations without a source", () => {
    assert.equal(describeCheck({ numbers: [], citations: [4] }), "Perlu dicek: [4] tidak menunjuk ke sumber mana pun.");
    assert.equal(
      describeCheck({ numbers: ["14"], citations: [3, 4] }),
      "Perlu dicek: 14 tidak ada di sumbernya, dan [3] dan [4] tidak menunjuk ke sumber mana pun.",
    );
  });

  it("says nothing when there is nothing to look at or the reply was not checked", () => {
    assert.equal(describeCheck({ numbers: [], citations: [] }), null);
    assert.equal(describeCheck(null), null);
  });
});

describe("shownLookups", () => {
  const call = (description: string | null): ToolCallDto => ({
    name: "cari_kiriman",
    arguments: {},
    succeeded: true,
    recordCount: 0,
    chart: null,
    description,
    from: null,
    to: null,
    keyNumber: null,
    table: null, canFetchRows: false,
  });

  it("keeps what was looked up, in the API's words and order", () => {
    const calls = [call("Kiriman, status terlambat: 3 kiriman"), call("Jumlah kiriman per kota: 12 kiriman")];

    assert.deepEqual(shownLookups(calls), calls);
  });

  it("leaves out a call that looked nothing up, such as one that says what can be asked", () => {
    assert.deepEqual(shownLookups([call(null)]), []);
  });

  it("is empty for a reply without tools", () => {
    assert.deepEqual(shownLookups(null), []);
  });
});

describe("keyNumberOf", () => {
  const call = (value: string | null): ToolCallDto => ({
    name: "hitung_kiriman", arguments: {}, succeeded: true, recordCount: 42, chart: null, description: "Jumlah kiriman: 42 kiriman", from: null, to: null,
    keyNumber: value === null ? null : { value, unit: "kiriman" }, table: null, canFetchRows: false,
  });

  it("is the number of the only lookup", () => {
    assert.deepEqual(keyNumberOf([call("42")]), { value: "42", unit: "kiriman" });
  });

  it("is none for a lookup without one, for several lookups and for no lookup", () => {
    assert.deepEqual([keyNumberOf([call(null)]), keyNumberOf([call("42"), call("7")]), keyNumberOf([])], [null, null, null]);
  });
});

describe("formatFileSize", () => {
  it("uses bytes, KB or MB with an Indonesian decimal comma", () => {
    assert.equal(formatFileSize(512), "512 B");
    assert.equal(formatFileSize(48213), "47 KB");
    assert.equal(formatFileSize(3565158), "3,4 MB");
  });
});

describe("formatDateTime", () => {
  it("shows the date with a short month and the local time", () => {
    // Built in local time, so the test gives the same answer in any time zone.
    assert.equal(formatDateTime(new Date(2026, 11, 18, 9, 5).toISOString()), "18 Des 2026 09.05");
  });
});
