/** One Server-Sent Event: its name ("message" when the server gave none) and its data text. */
export interface SseEvent {
  event: string;
  data: string;
}

const DefaultEventName = "message";

/**
 * Turns the text of a text/event-stream response into events, chunk by chunk.
 * Network chunks can end anywhere (mid-line, even between \r and \n), so unfinished
 * text is kept until the rest arrives. Follows the WHATWG Server-Sent Events rules.
 */
export class SseParser {
  #buffer = "";
  #skipLeadingLineFeed = false;
  #eventName = "";
  #dataLines: string[] = [];

  push(chunk: string): SseEvent[] {
    // The previous chunk ended with \r; if this one starts with \n, the pair was one line break.
    if (this.#skipLeadingLineFeed && chunk !== "") {
      this.#skipLeadingLineFeed = false;
      if (chunk.startsWith("\n")) {
        chunk = chunk.slice(1);
      }
    }

    this.#buffer += chunk;
    const events: SseEvent[] = [];

    for (let line = this.#takeLine(); line !== null; line = this.#takeLine()) {
      const event = this.#processLine(line);
      if (event) {
        events.push(event);
      }
    }

    return events;
  }

  #takeLine(): string | null {
    const end = this.#buffer.search(/[\r\n]/);
    if (end === -1) {
      return null;
    }

    // A \r at the very end may be the first half of \r\n split across chunks. The line is
    // complete either way, so hand it out now and drop the \n if the next chunk starts with one.
    if (this.#buffer[end] === "\r" && end === this.#buffer.length - 1) {
      this.#skipLeadingLineFeed = true;
    }

    const separatorLength = this.#buffer.startsWith("\r\n", end) ? 2 : 1;
    const line = this.#buffer.slice(0, end);
    this.#buffer = this.#buffer.slice(end + separatorLength);
    return line;
  }

  #processLine(line: string): SseEvent | null {
    if (line === "") {
      return this.#dispatch();
    }

    if (line.startsWith(":")) {
      return null; // comment, e.g. a keep-alive
    }

    const colon = line.indexOf(":");
    const field = colon === -1 ? line : line.slice(0, colon);
    let value = colon === -1 ? "" : line.slice(colon + 1);
    if (value.startsWith(" ")) {
      value = value.slice(1);
    }

    if (field === "event") {
      this.#eventName = value;
    } else if (field === "data") {
      this.#dataLines.push(value);
    }

    return null;
  }

  #dispatch(): SseEvent | null {
    const event =
      this.#dataLines.length === 0
        ? null
        : { event: this.#eventName || DefaultEventName, data: this.#dataLines.join("\n") };

    this.#eventName = "";
    this.#dataLines = [];
    return event;
  }
}
