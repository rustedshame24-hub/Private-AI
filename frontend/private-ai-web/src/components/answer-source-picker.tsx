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
 * Where the next reply gets its facts: plain chat, documents or attendance. Radio buttons, so exactly one is
 * always chosen and the arrow keys move between them.
 */
export function AnswerSourcePicker({ value, onChange, disabled, readyDocuments }: AnswerSourcePickerProps) {
  const chosen = AnswerSources.find((source) => source.value === value) ?? AnswerSources[0];

  return (
    <fieldset disabled={disabled} className="flex flex-wrap items-center gap-x-3 gap-y-1.5 disabled:opacity-60">
      <legend className="sr-only">Sumber jawaban</legend>
      <span aria-hidden="true" className="text-[0.8125rem] text-muted">
        Sumber jawaban
      </span>
      <div className="inline-flex rounded-md border border-rule bg-shelf p-0.5">
        {AnswerSources.map((source) => (
          <label
            key={source.value}
            className="cursor-pointer rounded-[5px] px-3 py-1 text-[0.875rem] text-muted hover:text-ink has-[:checked]:bg-paper has-[:checked]:font-semibold has-[:checked]:text-accent has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-1 has-[:focus-visible]:outline-accent"
          >
            <input
              type="radio"
              name="answer-source"
              value={source.value}
              checked={value === source.value}
              onChange={() => onChange(source.value)}
              aria-describedby="answer-source-hint"
              className="sr-only"
            />
            {source.label}
          </label>
        ))}
      </div>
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
    </fieldset>
  );
}
