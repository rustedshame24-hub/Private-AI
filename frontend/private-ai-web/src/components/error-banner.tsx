import { describeError } from "@/lib/error-messages";

/** The last failure in plain Indonesian, with the technical detail underneath for debugging. */
export function ErrorBanner({ error, onDismiss }: { error: unknown; onDismiss: () => void }) {
  const { title, detail } = describeError(error);

  return (
    <div role="alert" className="flex items-start gap-4 rounded-md bg-alert-wash px-4 py-3 text-alert">
      <div className="min-w-0 flex-1">
        <p className="text-[0.9375rem] font-semibold">{title}</p>
        {detail && <p className="mt-1 text-[0.8125rem] break-words opacity-90">{detail}</p>}
      </div>
      <button
        type="button"
        onClick={onDismiss}
        className="shrink-0 rounded px-2 py-1 text-[0.8125rem] font-semibold underline-offset-2 hover:underline"
      >
        Tutup
      </button>
    </div>
  );
}
