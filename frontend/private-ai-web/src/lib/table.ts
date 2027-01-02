import type { LatestTableDto, TableColumnDto, TableDto, ToolCallDto } from "./api-types.ts";
import { csvOf, fileNameOf } from "./csv.ts";

// The table the API filled in from a system's data, as the page shows it and as a file. It says itself what each column is, so nothing
// here knows a system. Pure functions, so they are tested without a browser.

const FirstRows = 10;
// A few rows more are shown right away: a click to see two would only be in the way.
const WorthAClick = 3;

const Locale = "id-ID";
const Missing = "–";

// "min2": no separator in four digits, as a year may be among them.
const number = new Intl.NumberFormat(Locale, { maximumFractionDigits: 2, useGrouping: "min2" });
const count = new Intl.NumberFormat(Locale);
// A day without a time is the same everywhere, so it is not moved to the user's time zone.
const day = new Intl.DateTimeFormat(Locale, { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
const month = new Intl.DateTimeFormat(Locale, { month: "short", year: "numeric", timeZone: "UTC" });

const moment = new Intl.DateTimeFormat(Locale, { dateStyle: "medium", timeStyle: "short" });

const DayPattern = /\d{4}-\d{2}-\d{2}/g;
const MonthPattern = /^\d{4}-\d{2}$/;

/** "Umur (tahun)". */
export function columnTitle(column: TableColumnDto): string {
  return column.unit === null ? column.name : `${column.name} (${column.unit})`;
}

/** Numbers go to the right, so their digits are under each other. */
export function isNumeric(column: TableColumnDto): boolean {
  return column.kind === "number";
}

const LongestCode = 24;

/** Only text goes on to a next line, and not a code such as "K-001", which would break at its hyphen. */
export function mayWrap(column: TableColumnDto, cell: string | null): boolean {
  return column.kind === "text" && cell !== null && (cell.length > LongestCode || /\s/.test(cell));
}

export function formatCell(column: TableColumnDto, cell: string | null): string {
  if (cell === null) {
    return Missing;
  }
  switch (column.kind) {
    case "number":
      return cell.trim() === "" || Number.isNaN(Number(cell)) ? cell : number.format(Number(cell));
    case "date":
      return withDays(cell);
    case "moment":
      return MonthPattern.test(cell) ? written(`${cell}-01`, month) : withDays(cell).replace(" s/d ", " – ");
    default:
      return cell;
  }
}

function withDays(text: string): string {
  return text.replaceAll(DayPattern, (date) => written(date, day));
}

/** The date in words; as it is when there is no such day. */
function written(date: string, format: Intl.DateTimeFormat): string {
  const time = Date.parse(date);
  return Number.isNaN(time) ? date : format.format(time);
}

/** The rows to show: the first ones until the user wants them all. */
export function rowsShown(table: TableDto, all: boolean): TableDto["rows"] {
  return all || table.rows.length < FirstRows + WorthAClick ? table.rows : table.rows.slice(0, FirstRows);
}

/** Said when there are more rows than the API sends; null when they are all here. */
export function rowsNotSent(table: TableDto): string | null {
  return table.totalRows > table.rows.length
    ? `${count.format(table.rows.length)} dari ${count.format(table.totalRows)} baris. Persempit pertanyaannya untuk melihat sisanya.`
    : null;
}

/** Every row the API sent, for Excel: days as 2026-12-02, which it can sort, and numbers with a decimal comma. */
export function tableCsv(table: TableDto): string {
  return csvOf([
    table.columns.map(columnTitle),
    ...table.rows.map((row) => row.map((cell, index) => (cell === null ? "" : isNumeric(table.columns[index]) ? cell.replace(".", ",") : cell))),
  ]);
}

/** e.g. "tabel-daftar-kiriman-2026-12-01-sd-2026-12-31.csv", after the first part of what was looked up. */
export function tableFileName(call: Pick<ToolCallDto, "description" | "from" | "to">): string {
  return fileNameOf(["tabel", call.description?.split(/[,:]/, 1)[0] ?? ""], call, "csv");
}

const problems: Record<NonNullable<LatestTableDto["problem"]>, string> = {
  sourceOff: "Sumber datanya sedang dimatikan, jadi datanya tidak bisa diambil.",
  toolGone: "Pencarian ini sudah tidak ada di sistemnya.",
  unavailable: "Sistemnya tidak bisa memberikan data ini sekarang. Coba lagi nanti.",
  nothingFound: "Sekarang tidak ada data yang cocok dengan pencarian ini.",
};

/** Said with a table that was looked up again: when that was, and why it is not in the reply. What went wrong when there is none. */
export function describeLatest(latest: LatestTableDto, fetchedAt: string): string {
  if (latest.problem !== null) {
    return problems[latest.problem];
  }
  const from =
    latest.dataAsOf === null
      ? `Diambil ${moment.format(new Date(fetchedAt))}.`
      : `Sistemnya tidak bisa dihubungi, jadi ini data per ${withDays(latest.dataAsOf)}.`;
  return `${from} Isinya bisa berbeda dari jawaban ini.`;
}
