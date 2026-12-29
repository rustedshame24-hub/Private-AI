import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { textAroundChoices } from "./choices.ts";

const choices = [
  { letter: "A", question: "Siapa yang sakit di Produksi minggu lalu?" },
  { letter: "B", question: "Siapa yang sakit minggu lalu, dari semua karyawan?" },
];

describe("textAroundChoices", () => {
  it("takes the choices out of the text they are written in", () => {
    const content =
      "Maksudnya yang mana?\nA. Siapa yang sakit di Produksi minggu lalu?\nB. Siapa yang sakit minggu lalu, dari semua karyawan?\n\n" +
      "Ketik A atau B, atau tulis pertanyaan lain.";

    assert.deepEqual(textAroundChoices(content, choices), {
      before: "Maksudnya yang mana?",
      after: "Ketik A atau B, atau tulis pertanyaan lain.",
    });
  });

  it("shows a text without the choices as it is", () => {
    assert.deepEqual(textAroundChoices("Maksudnya yang mana?", choices), { before: "Maksudnya yang mana?", after: "" });
    assert.deepEqual(textAroundChoices("Halo!", []), { before: "Halo!", after: "" });
  });
});
