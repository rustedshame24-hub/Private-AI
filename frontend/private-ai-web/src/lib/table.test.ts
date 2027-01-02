import assert from "node:assert/strict";
import { test } from "node:test";
import type { TableColumnDto, TableDto } from "./api-types.ts";
import { columnTitle, describeLatest, formatCell, mayWrap, rowsNotSent, rowsShown, tableCsv, tableFileName } from "./table.ts";

const column = (kind: TableColumnDto["kind"], name = "Kolom", unit: string | null = null): TableColumnDto => ({ name, kind, unit });

const table = (rows: (string | null)[][], totalRows = rows.length): TableDto => ({
  columns: [column("text", "Nomor"), column("number", "Berat", "kg"), column("date", "Dikirim")],
  rows,
  totalRows,
});

test("a cell is written the way people read it, whatever the system wrote", () => {
  assert.equal(formatCell(column("text"), "D-01"), "D-01");
  assert.equal(formatCell(column("number"), "37.8"), "37,8");
  assert.equal(formatCell(column("number"), "12500"), "12.500");
  assert.equal(formatCell(column("number"), "-5"), "-5");
  assert.equal(formatCell(column("date"), "2026-12-02"), "2 Des 2026");
  assert.equal(formatCell(column("time"), "07:58"), "07:58");
  assert.equal(formatCell(column("moment"), "2026-12-02"), "2 Des 2026");
  assert.equal(formatCell(column("moment"), "2026-12"), "Des 2026");
  assert.equal(formatCell(column("moment"), "2026-12-14 s/d 2026-12-20"), "14 Des 2026 – 20 Des 2026");
  assert.equal(formatCell(column("moment"), "2018"), "2018");
});

test("a year or a number of a few digits has no separator", () => {
  assert.equal(formatCell(column("number"), "2018"), "2018");
});

test("a value the data does not have is a dash, and one that is not what the column says is shown as it is", () => {
  assert.equal(formatCell(column("number"), null), "–");
  assert.equal(formatCell(column("number"), "belum ada"), "belum ada");
  assert.equal(formatCell(column("date"), "besok"), "besok");
  assert.equal(formatCell(column("date"), "2026-13-45"), "2026-13-45");
});

test("a column says what its numbers are", () => {
  assert.equal(columnTitle(column("number", "Umur", "tahun")), "Umur (tahun)");
  assert.equal(columnTitle(column("text", "Nama")), "Nama");
});

test("a long table starts with its first ten rows; a few more are not worth a click", () => {
  const rows = (count: number) => table(Array.from({ length: count }, (_, index) => [`D-${index}`, "1", null]));
  assert.equal(rowsShown(rows(10), false).length, 10);
  assert.equal(rowsShown(rows(12), false).length, 12);
  assert.equal(rowsShown(rows(13), false).length, 10);
  assert.equal(rowsShown(rows(84), false).length, 10);
  assert.equal(rowsShown(rows(84), true).length, 84);
});

test("rows the API did not send are told, with what to do about it", () => {
  assert.equal(rowsNotSent(table([["D-1", "1", null]], 1320)), "1 dari 1.320 baris. Persempit pertanyaannya untuk melihat sisanya.");
  assert.equal(rowsNotSent(table([["D-1", "1", null]])), null);
});

test("the CSV has every row, numbers Excel can count with, and no cell that Excel would run", () => {
  const csv = tableCsv(table([["D-1", "37.8", "2026-12-02"], ["=HYPERLINK(\"x\")", "-5", null], ["a;b", null, null]]));
  assert.equal(csv, "Nomor;Berat (kg);Dikirim\r\nD-1;37,8;2026-12-02\r\n\"'=HYPERLINK(\"\"x\"\")\";-5;\r\n\"a;b\";;\r\n");
});

test("the file is named after what was looked up", () => {
  assert.equal(
    tableFileName({ description: "Daftar kiriman, kota Garut, 1–31 Des 2026: 42 kiriman", from: "2026-12-01", to: "2026-12-31" }),
    "tabel-daftar-kiriman-2026-12-01-sd-2026-12-31.csv",
  );
  assert.equal(tableFileName({ description: "Semua kiriman: 42 kiriman", from: null, to: null }), "tabel-semua-kiriman.csv");
  assert.equal(tableFileName({ description: null, from: null, to: null }), "tabel.csv");
});

test("rows that were looked up again say when that was, and that the reply may say something else", () => {
  const table: TableDto = { columns: [], rows: [], totalRows: 0 };
  const fetchedAt = new Date(2027, 0, 2, 10, 5).toISOString();

  assert.match(describeLatest({ toolCall: 0, table, problem: null, dataAsOf: null }, fetchedAt), /^Diambil 2 Jan 2027[ ,]+10\.05\. Isinya bisa berbeda dari jawaban ini\.$/);
  assert.equal(
    describeLatest({ toolCall: 0, table, problem: null, dataAsOf: "2027-01-01" }, fetchedAt),
    "Sistemnya tidak bisa dihubungi, jadi ini data per 1 Jan 2027. Isinya bisa berbeda dari jawaban ini.",
  );
});

test("when there is no table, what went wrong is said", () => {
  const texts = (["sourceOff", "toolGone", "unavailable", "nothingFound"] as const).map((problem) =>
    describeLatest({ toolCall: 0, table: null, problem, dataAsOf: null }, "2027-01-02T03:00:00Z"),
  );

  assert.equal(new Set(texts).size, 4);
  assert.ok(texts.every((text) => !text.includes("Diambil")));
});

test("a code stays on one line, and a sentence does not", () => {
  const text: TableColumnDto = { name: "Nomor", kind: "text", unit: null };

  assert.deepEqual(["K-001", "WO-2026-0131", null].map((cell) => mayWrap(text, cell)), [false, false, false]);
  assert.deepEqual(["Budi Santoso", "x".repeat(40)].map((cell) => mayWrap(text, cell)), [true, true]);
  assert.equal(mayWrap({ ...text, kind: "date" }, "1 Des 2026 s/d 2 Des 2026"), false);
});
