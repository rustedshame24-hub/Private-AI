import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { splitCitations } from "./citations.ts";

describe("splitCitations", () => {
  it("separates citation markers from the text around them", () => {
    assert.deepEqual(splitCitations("Cuti 12 hari [1], lembur 4 jam [2].", 2), [
      { text: "Cuti 12 hari " },
      { text: "[1]", citation: 1 },
      { text: ", lembur 4 jam " },
      { text: "[2]", citation: 2 },
      { text: "." },
    ]);
  });

  it("leaves numbers without a matching source as plain text", () => {
    assert.deepEqual(splitCitations("Lihat [3] dan [0].", 2), [{ text: "Lihat [3] dan [0]." }]);
  });

  it("returns the text unchanged when there are no sources", () => {
    assert.deepEqual(splitCitations("Halo [1]", 0), [{ text: "Halo [1]" }]);
    assert.deepEqual(splitCitations("", 2), []);
  });

  it("finds markers written next to each other", () => {
    assert.deepEqual(splitCitations("[1][2]", 2), [
      { text: "[1]", citation: 1 },
      { text: "[2]", citation: 2 },
    ]);
  });
});
