import Link from "next/link";
import { AnswerSources, type AnswerSource } from "@/lib/answer-source";

interface AnswerSourcePickerProps {
  value: AnswerSource;
  onChange: (source: AnswerSource) => void;
  disabled: boolean;
  /** Ready documents in the knowledge base; null while the list is unknown. */
  readyDocuments: number | null;
}

/**
 * Where the next reply gets its facts: plain chat, documents, attendance or employees. A native dropdown, so exactly
 * one is always chosen, it works with the keyboard and screen readers, and more sources fit without crowding the
 * composer. The hint below says what the chosen source can do.
 */
export function AnswerSourcePicker({ value, onChange, disabled, readyDocuments }: AnswerSourcePickerProps) {
  const chosen = AnswerSources.find((source) => source.value === value) ?? AnswerSources[0];

  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5">
      <label htmlFor="answer-source" className="text-[0.8125rem] text-muted">
        Sumber jawaban
      </label>
      <select
        id="answer-source"
        value={value}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value as AnswerSource)}
        aria-describedby="answer-source-hint"
        className="rounded-md border border-rule bg-paper px-2 py-1.5 text-[0.875rem] font-semibold text-ink focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-accent disabled:opacity-60"
      >
        {AnswerSources.map((source) => (
          <option key={source.value} value={source.value}>
            {source.label}
          </option>
        ))}
      </select>
      <p id="answer-source-hint" className="min-w-0 basis-full text-[0.8125rem] text-muted">
        {value === "documents" && readyDocuments === 0 ? (
          <>
            Belum ada dokumen yang siap.{" "}
            <Link href="/pengetahuan" className="font-semibold text-accent underline-offset-2 hover:underline">
              Unggah di halaman Pengetahuan
            </Link>
          </>
        ) : (
          chosen.description
        )}
      </p>
    </div>
  );
}
