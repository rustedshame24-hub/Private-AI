import { describe, it } from "node:test";
import assert from "node:assert/strict";
import type { AnswerSourceDto } from "./api-types.ts";
import { ChoosingSourceText, answeredFrom, listedSources, lookupsHeading, systemOf, waitingAnnouncement, waitingText } from "./answer-source.ts";

// As GET /api/sources lists them; "gudang" and "kasir" are systems registered by a connector file.
const sources: AnswerSourceDto[] = [
  { id: "chat", label: "Biasa", about: "Jawaban dari model saja, tanpa data tambahan.", system: null },
  { id: "documents", label: "Dokumen", about: "Jawaban dari dokumen di halaman Pengetahuan, dengan sumbernya.", system: null },
  { id: "attendance", label: "Absensi", about: "Model mengambil data absensi dari sistem HR.", system: "sistem HR" },
  { id: "employees", label: "Karyawan", about: "Model mengambil data karyawan dari sistem HR.", system: "sistem HR" },
  { id: "gudang", label: "Gudang", about: "Stok barang.", system: "Gudang" },
  { id: "kasir", label: "Kasir", about: null, system: "Kasir" },
];

describe("answer source", () => {
  it("lists the sources that say what can be asked, in the API's order", () => {
    assert.deepEqual(
      listedSources(sources).map((source) => source.id),
      ["chat", "documents", "attendance", "employees", "gudang"],
    );
  });

  it("labels a reply with where its answer came from", () => {
    assert.equal(answeredFrom("attendance", "Absensi"), "Dijawab dari: Absensi");
    assert.equal(answeredFrom("gudang", "Gudang"), "Dijawab dari: Gudang");
    assert.equal(answeredFrom("gudang"), "Dijawab dari: gudang");
    assert.equal(answeredFrom("gudang", null), "Dijawab dari: gudang");
  });

  it("says the answer source is being chosen before the API has said which", () => {
    assert.match(ChoosingSourceText, /Memilih sumber jawaban/);
  });

  it("says what the reply is waiting for", () => {
    assert.equal(waitingText(sources, "chat"), "Menunggu jawaban pertama dari model…");
    assert.equal(waitingText(sources, "documents"), "Mencari bagian dokumen yang relevan, lalu menunggu jawaban…");
    assert.equal(waitingText(sources, "attendance"), "Model menentukan data absensi yang perlu diambil dari sistem HR…");
    assert.equal(waitingText(sources, "employees"), "Model menentukan data karyawan yang perlu diambil dari sistem HR…");
    assert.equal(waitingText(sources, "gudang"), "Model menentukan data yang perlu diambil dari Gudang…");
  });

  it("says the same to a screen reader in a few words", () => {
    assert.equal(waitingAnnouncement(sources, "chat"), "Menunggu jawaban.");
    assert.equal(waitingAnnouncement(sources, null), "Menunggu jawaban.");
    assert.equal(waitingAnnouncement(sources, "documents"), "Mencari di dokumen.");
    assert.equal(waitingAnnouncement(sources, "attendance"), "Mengambil data absensi.");
    assert.equal(waitingAnnouncement(sources, "employees"), "Mengambil data karyawan.");
    assert.equal(waitingAnnouncement(sources, "gudang"), "Mengambil data.");
  });

  it("only waits when the list of sources could not be fetched", () => {
    assert.equal(waitingText([], "attendance"), "Menunggu jawaban pertama dari model…");
    assert.equal(waitingAnnouncement([], "attendance"), "Menunggu jawaban.");
  });

  it("uses the customer's own name for a source", () => {
    const renamed = [{ ...sources[2], label: "Kehadiran" }];

    assert.equal(waitingText(renamed, "attendance"), "Model menentukan data kehadiran yang perlu diambil dari sistem HR…");
  });

  it("names the system the lookups of a reply read", () => {
    assert.equal(lookupsHeading(sources, "attendance", "Absensi"), "Data dari sistem HR");
    assert.equal(lookupsHeading(sources, "employees", "Karyawan"), "Data dari sistem HR");
    assert.equal(lookupsHeading(sources, "gudang", "Gudang"), "Data dari Gudang");
    assert.equal(lookupsHeading(sources, null), "Data yang diambil"); // replies saved before the answer source was kept
  });

  it("names that system for a picture of a chart, and none when it is not known", () => {
    assert.equal(systemOf(sources, "employees", "Karyawan"), "sistem HR");
    assert.equal(systemOf([], "gudang", "Gudang"), "Gudang");
    assert.equal(systemOf(sources, null), null);
  });

  it("names a source that can no longer be asked by its label", () => {
    assert.equal(lookupsHeading([], "attendance", "Absensi"), "Data dari Absensi");
    assert.equal(lookupsHeading([], "dilepas", null), "Data dari dilepas");
  });
});
