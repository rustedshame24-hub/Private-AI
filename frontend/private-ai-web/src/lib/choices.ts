import type { MessageChoiceDto } from "./api-types.ts";

/** The text of a reply before and after the questions it asks to choose from. */
export interface TextAroundChoices {
  before: string;
  after: string;
}

/**
 * Takes the choices out of the reply's text, so they can be shown as buttons in their place: the API writes them in the text
 * too, one per line ("A. ..."). A text without them is all "before".
 */
export function textAroundChoices(content: string, choices: MessageChoiceDto[]): TextAroundChoices {
  const lines = choices.map(({ letter, question }) => `${letter}. ${question}`).join("\n");
  const start = lines === "" ? -1 : content.indexOf(lines);
  return start < 0
    ? { before: content, after: "" }
    : { before: content.slice(0, start).trimEnd(), after: content.slice(start + lines.length).trimStart() };
}
