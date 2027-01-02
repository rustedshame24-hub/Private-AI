import { useState } from "react";
import type { TableDto, ToolCallDto } from "@/lib/api-types";
import { csvBlob, saveFile } from "@/lib/download";
import { columnTitle, formatCell, isNumeric, rowsNotSent, rowsShown, tableCsv, tableFileName } from "@/lib/table";

const cell = "border-b border-rule px-3 py-1.5 align-top first:pl-4 last:pr-4";
const button = "rounded-md border border-rule px-2.5 py-1 text-[0.8125rem] text-muted hover:text-ink";

/**
 * What a system gave, in a table the API filled in. The values are text: nothing a system writes is read as markdown or HTML. A long
 * table starts with its first rows, and the file has every one the API sent.
 */
export function TableView({ table, call }: { table: TableDto; call: ToolCallDto }) {
  const [all, setAll] = useState(false);
  const rows = rowsShown(table, all);
  const notSent = rowsNotSent(table);
  const name = call.description ?? "Tabel";

  return (
    <section aria-label={`Tabel: ${name}`} className="mt-3 mb-4 rounded-lg border border-rule">
      {/* Scrolls by itself when it is too wide, so it can have the focus to be scrolled with the keyboard. */}
      <div role="region" aria-label={`Isi tabel: ${name}`} tabIndex={0} className="overflow-x-auto rounded-t-lg">
        <table className="min-w-full border-collapse text-left text-[0.875rem] tabular-nums">
          <thead className="bg-shelf text-muted">
            <tr>
              {table.columns.map((column, index) => (
                <th key={index} scope="col" className={`${cell} font-semibold whitespace-nowrap ${isNumeric(column) ? "text-right" : ""}`}>
                  {columnTitle(column)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map((row, rowIndex) => (
              <tr key={rowIndex}>
                {row.map((value, index) => {
                  const column = table.columns[index];
                  const style = `${cell} ${isNumeric(column) ? "text-right" : ""} ${column.kind === "text" ? "max-w-[20rem] break-words" : "whitespace-nowrap"} ${value === null ? "text-muted" : ""}`;
                  return index === 0 ? (
                    <th key={index} scope="row" className={`${style} font-normal`}>
                      {formatCell(column, value)}
                    </th>
                  ) : (
                    <td key={index} className={style}>
                      {formatCell(column, value)}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 px-4 py-2">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-[0.8125rem] text-muted">
          {(all || rows.length < table.rows.length) && (
            <button type="button" onClick={() => setAll(!all)} aria-expanded={all} className={button}>
              {all ? "Tampilkan 10 baris saja" : `Tampilkan ${table.rows.length - rows.length} baris lagi`}
            </button>
          )}
          {notSent && <span>{notSent}</span>}
        </div>
        <button
          type="button"
          onClick={() => saveFile(csvBlob(tableCsv(table)), tableFileName(call))}
          className={button}
          aria-label={`Unduh tabel CSV: ${name}`}
        >
          Unduh CSV
        </button>
      </div>
    </section>
  );
}
