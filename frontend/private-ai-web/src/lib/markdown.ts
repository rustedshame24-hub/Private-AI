import type { Options } from "react-markdown";
import remarkGfm from "remark-gfm";
import { splitCitations } from "./citations.ts";

// How a reply is read as markdown. What could load or run something is turned off in the parser itself, so it is never anything but the
// text the model typed: HTML, images and links. An address of an image alone can carry data out, and a document or a system can
// hold text that tells the model to write one.

/** The names micromark gives what it can read; a wrong one is ignored, which the tests with attacks would show. */
const TurnedOff = [
  ...["htmlFlow", "htmlText"],
  // "[1]: cuti.pdf" is a definition, which would also take the citation [1] away.
  ...["labelStartImage", "labelStartLink", "labelEnd", "definition", "autolink"],
  ...["wwwAutolink", "protocolAutolink", "emailAutolink"],
  ...["gfmFootnoteDefinition", "gfmFootnoteCall", "gfmPotentialFootnoteCall"],
  // Models put spaces in front of a line for other reasons than code, which they write between ```.
  "codeIndented",
];

/** A second lock on the same door: nothing else is drawn, whatever the parser makes of it. */
const Drawn = [
  ...["p", "br", "strong", "em", "del", "ul", "ol", "li", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote", "hr"],
  ...["pre", "code", "table", "thead", "tbody", "tr", "th", "td", "input", "cite"],
];

/** The part of a markdown tree that is used here. */
interface Node {
  type: string;
  value?: string;
  children?: Node[];
  position?: { start: { offset?: number }; end: { offset?: number } };
  data?: { hName: string; hProperties: Record<string, string> };
}

/**
 * For react-markdown. A citation is drawn as <cite data-citation="2">: only the component that draws it knows what it refers to.
 * @param citable How many sources or conversations the reply can cite.
 */
export function markdownOptions(citable: number): Options {
  return {
    // One ~ is "about" in Indonesian: "~5 menit".
    remarkPlugins: [[remarkGfm, { singleTilde: false }], turnOff, [asTyped, citable]],
    allowedElements: Drawn,
    unwrapDisallowed: true,
  };
}

function turnOff(this: { data(): object }) {
  const data = this.data() as { micromarkExtensions?: unknown[] };
  (data.micromarkExtensions ??= []).push({ disable: { null: TurnedOff } });
}

function asTyped(citable: number) {
  return (tree: Node, file: unknown) => {
    const source = String(file);
    const inside = (node: Node): Node => (node.children ? { ...node, children: node.children.flatMap(typed) } : node);
    const typed = (node: Node): Node[] => {
      switch (node.type) {
        case "text":
          return splitCitations(node.value ?? "", citable).flatMap((part) => (part.citation === undefined ? lines(part.text) : [cite(part.text, part.citation)]));
        // The extension finds addresses in the finished text once more.
        case "link":
          return inside(node).children ?? [];
        case "emphasis":
          return isInWord(node, source) ? [{ type: "text", value: source.slice(node.position?.start.offset, node.position?.end.offset) }] : [inside(node)];
        default:
          return [inside(node)];
      }
    };
    tree.children = inside(tree).children;
  };
}

/** Markdown reads one line break as a space, and the model means a line break. */
function lines(text: string): Node[] {
  return text.split("\n").flatMap((line, index) => [...(index > 0 ? [{ type: "break" }] : []), ...(line === "" ? [] : [{ type: "text", value: line }])]);
}

function cite(text: string, citation: number): Node {
  return { type: "citation", data: { hName: "cite", hProperties: { dataCitation: String(citation) } }, children: [{ type: "text", value: text }] };
}

/** "2*3*4" is a calculation. */
function isInWord(node: Node, source: string): boolean {
  const start = node.position?.start.offset ?? 0;
  const end = node.position?.end.offset ?? source.length;
  return /[\p{L}\p{N}]/u.test(source.charAt(start - 1)) && /[\p{L}\p{N}]/u.test(source.charAt(end));
}
