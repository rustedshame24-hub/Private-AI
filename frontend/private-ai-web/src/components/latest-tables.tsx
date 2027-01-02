import { useState } from "react";
import type { LatestTablesDto, ToolCallDto } from "@/lib/api-types";
import { describeLatest } from "@/lib/table";
import { TableView } from "./table-view";

interface LatestTablesProps {
  /** Every tool call of the reply, as the tables say by its place which one they are of. */
  calls: ToolCallDto[];
  /** Looks them up again. Resolves with null when that did not work; the failure is shown elsewhere. */
  onFetch: () => Promise<LatestTablesDto | null>;
}

/**
 * "Tampilkan data terbaru", for a reply whose table was not saved. The rows are looked up now and only kept on the page, so they say
 * when that was.
 */
export function LatestTables({ calls, onFetch }: LatestTablesProps) {
  const [busy, setBusy] = useState(false);
  const [latest, setLatest] = useState<LatestTablesDto | null>(null);

  const fetchRows = async () => {
    setBusy(true);
    const fetched = await onFetch();
    setBusy(false);
    if (fetched) {
      setLatest(fetched);
    }
  };

  return (
    <div className="mt-3 mb-4">
      <div aria-live="polite">
        {latest?.tables.map((table) => (
          <div key={table.toolCall}>
            {table.table && <TableView table={table.table} call={calls[table.toolCall]} />}
            <p className="mb-2 text-[0.8125rem] text-muted">{describeLatest(table, latest.fetchedAt)}</p>
          </div>
        ))}
      </div>
      <button
        type="button"
        onClick={fetchRows}
        disabled={busy}
        className="rounded-md border border-rule px-2.5 py-1 text-[0.8125rem] text-muted hover:text-ink disabled:opacity-60"
      >
        {busy ? "Mengambil data…" : latest ? "Ambil lagi" : "Tampilkan data terbaru"}
      </button>
    </div>
  );
}
