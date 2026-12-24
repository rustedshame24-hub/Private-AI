import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { AnswerSources, ChoosingSourceText, answeredFrom, isConnector, lookupsHeading, waitingText } from "./answer-source.ts";

describe("answer source", () => {
  it("describes plain chat, documents, attendance and employees, in that order", () => {
    assert.deepEqual(
      AnswerSources.map((source) => [source.value, source.label]),
      [
        ["chat", "Biasa"],
        ["documents", "Dokumen"],
        ["attendance", "Absensi"],
        ["employees", "Karyawan"],
      ],
    );
  });

  it("tells what attendance can do, charts included, so nobody has to ask the model", () => {
    // Measured: asked "ada pilihan chart apa aja?", llama3.1:8b said it could not know.
    const attendance = AnswerSources.find((source) => source.value === "attendance")!;

    assert.equal(
      attendance.description,
      "Model mengambil data absensi dari sistem HR: jam masuk dan pulang, hadir, sakit, cuti. Bisa juga grafik: pie per status atau departemen, atau batang per karyawan, departemen, atau tanggal.",
    );
  });

  it("tells what employee data can be asked, apart from attendance", () => {
    const employees = AnswerSources.find((source) => source.value === "employees")!;

    assert.equal(
      employees.description,
      "Model mengambil data karyawan dari sistem HR (diperbarui sekali sehari): NIK, departemen, pendidikan, lulusan, kota, umur, masa kerja, alamat, ulang tahun. Bisa jumlah, persen, dan rata-rata per departemen, kota, pendidikan, umur, atau masa kerja, juga sebagai grafik pie atau batang.",
    );
  });

  it("labels a reply with where its answer came from", () => {
    assert.equal(answeredFrom("chat"), "Dijawab dari: Biasa");
    assert.equal(answeredFrom("documents"), "Dijawab dari: Dokumen");
    assert.equal(answeredFrom("attendance"), "Dijawab dari: Absensi");
    assert.equal(answeredFrom("employees"), "Dijawab dari: Karyawan");
  });

  it("says the answer source is being chosen before the API has said which", () => {
    assert.match(ChoosingSourceText, /Memilih sumber jawaban/);
  });

  it("says what the reply is waiting for", () => {
    assert.match(waitingText("chat"), /Menunggu jawaban/);
    assert.match(waitingText("documents"), /dokumen/);
    assert.match(waitingText("attendance"), /data absensi/);
    assert.match(waitingText("employees"), /data karyawan/);
  });

  // A system registered by a connector file: the UI does not know it, so the API sends its label.
  it("labels a connector's reply with the label the API sent, or with its id without one", () => {
    assert.equal(answeredFrom("gudang", "Gudang"), "Dijawab dari: Gudang");
    assert.equal(answeredFrom("gudang"), "Dijawab dari: gudang");
    assert.equal(answeredFrom("attendance", null), "Dijawab dari: Absensi");
  });

  it("says the data is being looked up in a connector's system", () => {
    assert.equal(waitingText("gudang", "Gudang"), "Model menentukan data yang perlu diambil dari Gudang…");
    assert.equal(waitingText("gudang"), "Model menentukan data yang perlu diambil dari gudang…");
  });

  it("names the system the lookups of a reply read", () => {
    assert.equal(lookupsHeading("attendance"), "Data dari sistem HR");
    assert.equal(lookupsHeading("employees", null), "Data dari sistem HR");
    assert.equal(lookupsHeading(null), "Data dari sistem HR"); // replies saved before the answer source was kept
    assert.equal(lookupsHeading("gudang", "Gudang"), "Data dari Gudang");
    assert.equal(lookupsHeading("gudang"), "Data dari gudang");
  });

  it("tells a connector from the built-in sources", () => {
    assert.equal(isConnector("gudang"), true);
    assert.deepEqual(
      AnswerSources.map((source) => isConnector(source.value)),
      [false, false, false, false],
    );
  });
});
