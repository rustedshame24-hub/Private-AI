import { useId, useState } from "react";
import type { MessageRatingDto, RateReplyRequest, RatingReason } from "@/lib/api-types";
import { MaxCorrectionLength, describeWhatIsWrong, ratingReasons } from "@/lib/rating";

interface ReplyRatingProps {
  rating: MessageRatingDto | null;
  /** Saves a rating, or takes it back with null. Resolves with whether that worked; a failure is shown elsewhere. */
  onRate: (rating: RateReplyRequest | null) => Promise<boolean>;
}

/**
 * "Benar" and "Salah" under a reply, saved at the first click; the same one again takes it back. After "Salah" the user may say
 * what is wrong, or skip that.
 */
export function ReplyRating({ rating, onRate }: ReplyRatingProps) {
  const [busy, setBusy] = useState(false);
  const [explaining, setExplaining] = useState(false);
  // Kept while the reply is on screen, so a click too many does not lose what was typed.
  const [reason, setReason] = useState<RatingReason | null>(rating?.reason ?? null);
  const [correction, setCorrection] = useState(rating?.correction ?? "");
  const said = describeWhatIsWrong(rating);

  const save = async (request: RateReplyRequest | null, explainNext: boolean) => {
    setBusy(true);
    const saved = await onRate(request);
    setBusy(false);
    if (saved) {
      setExplaining(explainNext);
    }
  };

  return (
    <div className="mt-3 text-[0.8125rem]">
      <div role="group" aria-label="Nilai jawaban ini" className="flex flex-wrap items-center gap-2">
        <span className="text-muted">Jawaban ini:</span>
        <VerdictButton
          pressed={rating?.verdict === "right"}
          disabled={busy}
          pressedClass="border-accent bg-accent-wash text-accent"
          onClick={() => save(rating?.verdict === "right" ? null : { verdict: "right" }, false)}
        >
          Benar
        </VerdictButton>
        <VerdictButton
          pressed={rating?.verdict === "wrong"}
          disabled={busy}
          pressedClass="border-alert bg-alert-wash text-alert"
          onClick={() => (rating?.verdict === "wrong" ? save(null, false) : save({ verdict: "wrong" }, true))}
        >
          Salah
        </VerdictButton>
        {rating?.verdict === "wrong" && !explaining && (
          <button type="button" onClick={() => setExplaining(true)} className="rounded px-1 text-muted underline-offset-2 hover:underline">
            {said ? "Ubah alasan" : "Tambah alasan"}
          </button>
        )}
      </div>

      {rating?.verdict === "wrong" && explaining && (
        <WhatIsWrongForm
          reason={reason}
          correction={correction}
          busy={busy}
          onReason={setReason}
          onCorrection={setCorrection}
          onSave={() => save({ verdict: "wrong", reason, correction }, false)}
          onSkip={() => setExplaining(false)}
        />
      )}
      {said && !explaining && <p className="mt-1.5 break-words whitespace-pre-wrap text-muted">{said}</p>}
    </div>
  );
}

function VerdictButton({
  pressed,
  disabled,
  pressedClass,
  onClick,
  children,
}: {
  pressed: boolean;
  disabled: boolean;
  pressedClass: string;
  onClick: () => void;
  children: string;
}) {
  return (
    <button
      type="button"
      aria-pressed={pressed}
      // Not "disabled": that would take the focus away from whoever pressed it with the keyboard.
      aria-disabled={disabled}
      onClick={() => !disabled && onClick()}
      className={`rounded-md border px-2.5 py-1 ${pressed ? `font-semibold ${pressedClass}` : "border-rule text-ink hover:border-accent"}`}
    >
      {children}
    </button>
  );
}

function WhatIsWrongForm({
  reason,
  correction,
  busy,
  onReason,
  onCorrection,
  onSave,
  onSkip,
}: {
  reason: RatingReason | null;
  correction: string;
  busy: boolean;
  onReason: (reason: RatingReason) => void;
  onCorrection: (correction: string) => void;
  onSave: () => void;
  onSkip: () => void;
}) {
  const id = useId();
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        onSave();
      }}
      className="mt-2 rounded-md border border-rule bg-shelf px-4 py-3"
    >
      <fieldset>
        <legend className="font-semibold">Apa yang salah? (boleh dilewati)</legend>
        <div className="mt-1.5 flex flex-wrap gap-x-5 gap-y-1.5">
          {ratingReasons.map(({ code, label }) => (
            <label key={code} className="flex items-center gap-1.5">
              <input type="radio" name={`${id}-reason`} checked={reason === code} onChange={() => onReason(code)} className="accent-accent" />
              {label}
            </label>
          ))}
        </div>
      </fieldset>
      <label htmlFor={`${id}-correction`} className="mt-3 block font-semibold">
        Jawaban yang benar (boleh dikosongkan)
      </label>
      <textarea
        id={`${id}-correction`}
        value={correction}
        maxLength={MaxCorrectionLength}
        rows={2}
        onChange={(event) => onCorrection(event.target.value)}
        className="mt-1.5 w-full resize-y rounded-md border border-rule bg-paper px-3 py-2 text-[0.9375rem]"
      />
      <div className="mt-2 flex gap-4">
        <button
          type="submit"
          disabled={busy}
          className="rounded-md bg-accent px-3 py-1.5 font-semibold text-accent-ink hover:opacity-90 disabled:opacity-60"
        >
          Simpan alasan
        </button>
        <button type="button" onClick={onSkip} className="font-semibold text-muted underline-offset-2 hover:underline">
          Lewati
        </button>
      </div>
    </form>
  );
}
