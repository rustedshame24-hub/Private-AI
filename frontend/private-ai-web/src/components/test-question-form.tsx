import { useId, useState, type ReactNode } from "react";
import type { AnswerSourceDto, CreateTestQuestionRequest, ReviewDto } from "@/lib/api-types";
import { MaxQuestionLength, draftFrom, problemWith, relativeDateIn, toRequest, type TestQuestionDraft } from "@/lib/test-question";

interface TestQuestionFormProps {
  review: ReviewDto;
  sources: AnswerSourceDto[];
  /** Saves it; the form goes away with the answer when that worked. */
  onSave: (request: CreateTestQuestionRequest) => Promise<void>;
  onCancel: () => void;
}

const fieldClass = "mt-1.5 w-full rounded-md border border-rule bg-paper px-3 py-2 text-[0.9375rem]";

/** Makes a test question of an answer that went wrong. Everything can be changed before it is saved. */
export function TestQuestionForm({ review, sources, onSave, onCancel }: TestQuestionFormProps) {
  const id = useId();
  const [draft, setDraft] = useState(() => draftFrom(review, sources));
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const relative = relativeDateIn(`${draft.before}\n${draft.question}`);

  const change = (changes: Partial<TestQuestionDraft>) => {
    setDraft((current) => ({ ...current, ...changes }));
    setProblem(null);
  };

  const save = async () => {
    const found = problemWith(draft);
    setProblem(found);
    if (found !== null) {
      return;
    }
    setBusy(true);
    await onSave(toRequest(review.item.questionId, draft));
    setBusy(false);
  };

  return (
    <form
      aria-labelledby={`${id}-title`}
      onSubmit={(event) => {
        event.preventDefault();
        void save();
      }}
      className="space-y-4 rounded-md border border-rule bg-shelf px-4 py-4 text-[0.9375rem]"
    >
      <div>
        <h3 id={`${id}-title`} className="font-semibold">
          Jadikan soal uji
        </h3>
        <p className="mt-1 text-[0.875rem] text-muted">
          Soal ini ditanyakan lagi setiap evaluasi dijalankan, untuk tahu apakah jawabannya sudah benar. Soalnya tetap ada walaupun
          percakapannya dihapus.
        </p>
      </div>

      <Field id={`${id}-before`} label="Pertanyaan sebelumnya" hint="Isi hanya kalau pertanyaannya lanjutan, misalnya “kalau Gudang?”.">
        <textarea
          id={`${id}-before`}
          aria-describedby={`${id}-before-hint`}
          value={draft.before}
          rows={1}
          maxLength={MaxQuestionLength}
          onChange={(event) => change({ before: event.target.value })}
          className={`${fieldClass} resize-y`}
        />
      </Field>
      <Field id={`${id}-question`} label="Pertanyaan">
        <textarea
          id={`${id}-question`}
          // The first thing to check, and where the keyboard goes when the form opens.
          autoFocus
          value={draft.question}
          rows={2}
          maxLength={MaxQuestionLength}
          onChange={(event) => change({ question: event.target.value })}
          className={`${fieldClass} resize-y`}
        />
      </Field>
      <p role="status" className="text-[0.875rem] text-alert empty:hidden">
        {relative && `Arti “${relative}” berubah sesuai hari soalnya ditanyakan. Tulis tanggalnya lengkap, misalnya “Desember 2026”.`}
      </p>

      <Field id={`${id}-source`} label="Sumber yang benar">
        <select id={`${id}-source`} value={draft.source} onChange={(event) => change({ source: event.target.value })} className={fieldClass}>
          <option value="" disabled>
            Pilih sumber
          </option>
          {sources.map((source) => (
            <option key={source.id} value={source.id}>
              {source.label}
            </option>
          ))}
        </select>
      </Field>

      <fieldset>
        <legend className="font-semibold">Jawaban yang benar</legend>
        <div className="mt-1.5 flex flex-wrap gap-x-5 gap-y-1.5">
          <label className="flex items-center gap-1.5">
            <input
              type="radio"
              name={`${id}-expected`}
              checked={!draft.mustBeNotFound}
              onChange={() => change({ mustBeNotFound: false })}
              className="accent-accent"
            />
            Ada jawabannya
          </label>
          <label className="flex items-center gap-1.5">
            <input
              type="radio"
              name={`${id}-expected`}
              checked={draft.mustBeNotFound}
              onChange={() => change({ mustBeNotFound: true })}
              className="accent-accent"
            />
            Harus dijawab tidak ditemukan
          </label>
        </div>
      </fieldset>

      {!draft.mustBeNotFound && (
        <Field
          id={`${id}-must`}
          label="Yang harus ada di jawaban"
          hint="Satu kata atau angka per baris. Tanda / berarti salah satunya: 4 jam/empat jam. Kalau kosong, yang diperiksa hanya sumbernya."
        >
          <textarea
            id={`${id}-must`}
            aria-describedby={`${id}-must-hint`}
            value={draft.mustSay}
            rows={2}
            onChange={(event) => change({ mustSay: event.target.value })}
            className={`${fieldClass} resize-y`}
          />
        </Field>
      )}
      <Field
        id={`${id}-never`}
        label="Yang tidak boleh ada (boleh dikosongkan)"
        hint="Satu per baris, misalnya angka salah yang pernah disebut."
      >
        <textarea
          id={`${id}-never`}
          aria-describedby={`${id}-never-hint`}
          value={draft.mustNotSay}
          rows={2}
          onChange={(event) => change({ mustNotSay: event.target.value })}
          className={`${fieldClass} resize-y`}
        />
      </Field>

      <p role="alert" className="text-[0.875rem] font-semibold text-alert empty:hidden">
        {problem}
      </p>
      <div className="flex gap-4">
        <button
          type="submit"
          disabled={busy}
          className="rounded-md bg-accent px-4 py-2 font-semibold text-accent-ink hover:opacity-90 disabled:opacity-60"
        >
          Simpan soal uji
        </button>
        <button type="button" onClick={onCancel} className="font-semibold text-muted underline-offset-2 hover:underline">
          Batal
        </button>
      </div>
    </form>
  );
}

function Field({ id, label, hint, children }: { id: string; label: string; hint?: string; children: ReactNode }) {
  return (
    <div>
      <label htmlFor={id} className="block font-semibold">
        {label}
      </label>
      {children}
      {hint && (
        <p id={`${id}-hint`} className="mt-1 text-[0.8125rem] text-muted">
          {hint}
        </p>
      )}
    </div>
  );
}
