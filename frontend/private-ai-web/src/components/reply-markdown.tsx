import { createContext, useContext, useMemo, type ReactNode } from "react";
import Markdown, { type Components } from "react-markdown";
import { markdownOptions } from "@/lib/markdown";

/** Draws the mark "[2]" as what it refers to. */
type DrawCitation = (number: number, mark: ReactNode) => ReactNode;

const CitationContext = createContext<DrawCitation>((_, mark) => mark);

const cell = "border-b border-rule px-3 py-1.5 first:pl-0 last:pr-0 align-top";

// Kept outside the component: a new function for each piece of text would make React draw the whole reply as something else.
const components: Components = {
  p: ({ children }) => <p className="my-3 first:mt-0 last:mb-0">{children}</p>,
  ul: ({ children }) => <ul className="my-3 list-disc space-y-1 pl-6 marker:text-muted first:mt-0 last:mb-0">{children}</ul>,
  ol: ({ children, start }) => (
    <ol start={start} className="my-3 list-decimal space-y-1 pl-6 marker:text-muted marker:tabular-nums first:mt-0 last:mb-0">
      {children}
    </ol>
  ),
  // The page has its own h1 and h2.
  h1: Heading,
  h2: Heading,
  h3: Heading,
  h4: Subheading,
  h5: Subheading,
  h6: Subheading,
  blockquote: ({ children }) => <blockquote className="my-3 border-l-2 border-rule pl-4 text-muted">{children}</blockquote>,
  hr: () => <hr className="my-5 border-rule" />,
  pre: ({ children }) => (
    // Scrolls by itself when it is too wide, so it can have the focus to be scrolled with the keyboard.
    <pre tabIndex={0} className="my-3 overflow-x-auto rounded-md border border-rule bg-shelf px-4 py-3 text-[0.875rem] leading-normal [&_code]:bg-transparent [&_code]:p-0 [&_code]:text-[1em]">
      {children}
    </pre>
  ),
  code: ({ children }) => <code className="rounded bg-shelf px-1 py-0.5 font-mono text-[0.875em] break-words">{children}</code>,
  table: ({ children }) => (
    <div role="region" aria-label="Tabel" tabIndex={0} className="my-3 overflow-x-auto">
      <table className="min-w-full border-collapse text-left text-[0.9375rem] tabular-nums">{children}</table>
    </div>
  ),
  th: ({ children, style }) => (
    <th scope="col" style={style} className={`${cell} font-semibold text-muted`}>
      {children}
    </th>
  ),
  td: ({ children, style }) => (
    <td style={style} className={cell}>
      {children}
    </td>
  ),
  cite: Citation,
};

/** A reply as the model wrote it, with its markdown drawn. What it may not do is in lib/markdown.ts. */
export function ReplyMarkdown({
  text,
  citable,
  drawCitation,
  streaming,
}: {
  text: string;
  /** How many sources or conversations the reply can cite. */
  citable: number;
  drawCitation: DrawCitation;
  streaming: boolean;
}) {
  const options = useMemo(() => markdownOptions(citable), [citable]);
  return (
    <CitationContext value={drawCitation}>
      <div className={`mt-1 text-base leading-relaxed break-words ${streaming ? "reply-caret" : ""}`}>
        <Markdown {...options} components={components}>
          {text}
        </Markdown>
      </div>
    </CitationContext>
  );
}

function Citation({ children, ...attributes }: { children?: ReactNode }) {
  const draw = useContext(CitationContext);
  return draw(Number((attributes as Record<string, unknown>)["data-citation"]), children);
}

function Heading({ children }: { children?: ReactNode }) {
  return <h3 className="mt-5 mb-2 font-display text-[1.125rem] font-semibold first:mt-0">{children}</h3>;
}

function Subheading({ children }: { children?: ReactNode }) {
  return <h4 className="mt-4 mb-1 font-semibold first:mt-0">{children}</h4>;
}
