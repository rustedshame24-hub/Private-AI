/** A piece of reply text; citation is set for a marker such as "[2]" that matches one of the reply's sources or conversations. */
export interface TextPart {
  text: string;
  citation?: number;
}

const CitationMarker = /\[(\d+)\]/g;

/**
 * Splits a reply into plain text and citation markers, so "[1]" can link to source 1. Markers without a
 * matching source (the model miscounted) stay plain text.
 */
export function splitCitations(text: string, sourceCount: number): TextPart[] {
  const parts: TextPart[] = [];
  let plain = "";
  let last = 0;
  for (const match of text.matchAll(CitationMarker)) {
    const number = Number(match[1]);
    if (number < 1 || number > sourceCount) {
      continue;
    }
    plain += text.slice(last, match.index);
    if (plain !== "") {
      parts.push({ text: plain });
      plain = "";
    }
    parts.push({ text: match[0], citation: number });
    last = match.index + match[0].length;
  }

  plain += text.slice(last);
  if (plain !== "") {
    parts.push({ text: plain });
  }
  return parts;
}
