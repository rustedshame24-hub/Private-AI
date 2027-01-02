import type { ToolCallDto } from "./api-types.ts";

// Numbers and rows as a file for Excel, for a chart (chart-export.ts) and for a table (table.ts).

// ";" because Excel set to Indonesian uses the decimal comma, and then reads "," as part of a number.
const Separator = ";";
const LineEnd = "\r\n";

// A cell starting with one of these is run as a formula by Excel (OWASP "CSV injection"). Names come from a connected
// system, so they are not trusted: such a cell is prefixed with ' to keep it plain text. A number below 0 is no formula.
const FormulaStart = /^[=+\-@\t\r]/;
const PlainNumber = /^-?\d+(,\d+)?$/;
const NeedsQuotes = /[";\r\n]/;

export function csvOf(rows: string[][]): string {
  return rows.map((fields) => fields.map(field).join(Separator) + LineEnd).join("");
}

function field(value: string): string {
  const plain = FormulaStart.test(value) && !PlainNumber.test(value) ? `'${value}` : value;
  return NeedsQuotes.test(plain) ? `"${plain.replaceAll('"', '""')}"` : plain;
}

/** e.g. "tabel-daftar-kiriman-2026-12-01-sd-2026-12-31.csv": what it is and the days it is about. */
export function fileNameOf(names: string[], call: Pick<ToolCallDto, "from" | "to">, extension: string): string {
  const slug = names
    .join(" ")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-|-$/g, "");
  const days = [...new Set([call.from, call.to].filter((day) => day !== null))];
  return `${[slug, days.join("-sd-")].filter(Boolean).join("-")}.${extension}`;
}
