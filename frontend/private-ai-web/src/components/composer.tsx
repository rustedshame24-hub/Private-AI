import { useRef, useState, type FormEvent, type KeyboardEvent, type RefObject } from "react";

interface ComposerProps {
  inputRef: RefObject<HTMLTextAreaElement | null>;
  /** A reply is on its way: sending waits, and the button stops the reply instead. */
  busy: boolean;
  disabled: boolean;
  onSend: (text: string) => void;
  onStop: () => void;
}

const MaxInputHeightPx = 224;

/** Message box: Enter sends, Shift+Enter adds a line. The box grows with the text up to a limit. */
export function Composer({ inputRef, busy, disabled, onSend, onStop }: ComposerProps) {
  const [text, setText] = useState("");
  const formRef = useRef<HTMLFormElement>(null);
  const canSend = !busy && !disabled && text.trim() !== "";

  const resize = (input: HTMLTextAreaElement) => {
    input.style.height = "auto";
    input.style.height = `${Math.min(input.scrollHeight, MaxInputHeightPx)}px`;
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!canSend) {
      return;
    }
    onSend(text.trim());
    setText("");
    if (inputRef.current) {
      inputRef.current.style.height = "auto";
    }
  };

  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    // isComposing: Enter that confirms an IME candidate (e.g. Japanese input) must not send.
    if (event.key === "Enter" && !event.shiftKey && !event.nativeEvent.isComposing) {
      event.preventDefault();
      formRef.current?.requestSubmit();
    }
  };

  return (
    <div>
      <form
        ref={formRef}
        onSubmit={submit}
        className="flex items-end gap-3 rounded-md border border-rule bg-paper p-2 focus-within:border-accent focus-within:ring-1 focus-within:ring-accent"
      >
        <label htmlFor="composer-input" className="sr-only">
          Pesan
        </label>
        <textarea
          id="composer-input"
          ref={inputRef}
          rows={1}
          value={text}
          disabled={disabled}
          onChange={(event) => {
            setText(event.target.value);
            resize(event.target);
          }}
          onKeyDown={onKeyDown}
          placeholder="Tulis pesan…"
          aria-describedby="composer-hint"
          className="max-h-56 min-h-10 flex-1 resize-none bg-transparent px-2 py-2 text-base leading-relaxed outline-none placeholder:text-muted disabled:opacity-60"
        />
        {busy ? (
          <button
            type="button"
            onClick={onStop}
            className="shrink-0 rounded-md border border-alert px-4 py-2 text-[0.9375rem] font-semibold text-alert hover:bg-alert-wash"
          >
            Hentikan
          </button>
        ) : (
          <button
            type="submit"
            disabled={!canSend}
            className="shrink-0 rounded-md bg-accent px-4 py-2 text-[0.9375rem] font-semibold text-accent-ink hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-40"
          >
            Kirim
          </button>
        )}
      </form>
      <p id="composer-hint" className="mt-2 text-[0.8125rem] text-muted">
        Enter untuk kirim, Shift+Enter untuk baris baru.
      </p>
    </div>
  );
}
