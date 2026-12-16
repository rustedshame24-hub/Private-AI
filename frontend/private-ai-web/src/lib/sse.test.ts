import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { SseParser } from "./sse.ts";

describe("SseParser", () => {
  it("reads one event with a name and data", () => {
    const parser = new SseParser();

    const events = parser.push('event: delta\ndata: {"text":"Halo"}\n\n');

    assert.deepEqual(events, [{ event: "delta", data: '{"text":"Halo"}' }]);
  });

  it("names an event without an event line 'message'", () => {
    const parser = new SseParser();

    assert.deepEqual(parser.push("data: x\n\n"), [{ event: "message", data: "x" }]);
  });

  it("waits for the blank line before handing out an event", () => {
    const parser = new SseParser();

    assert.deepEqual(parser.push("event: delta\ndata: x\n"), []);
    assert.deepEqual(parser.push("\n"), [{ event: "delta", data: "x" }]);
  });

  it("joins an event split anywhere across network chunks", () => {
    const parser = new SseParser();
    const stream = 'event: conversation\ndata: {"a":1}\n\nevent: delta\ndata: {"text":"b"}\n\n';
    const events = [];

    for (const character of stream) {
      events.push(...parser.push(character));
    }

    assert.deepEqual(events, [
      { event: "conversation", data: '{"a":1}' },
      { event: "delta", data: '{"text":"b"}' },
    ]);
  });

  it("joins several data lines with a newline", () => {
    const parser = new SseParser();

    assert.deepEqual(parser.push("data: baris 1\ndata: baris 2\n\n"), [
      { event: "message", data: "baris 1\nbaris 2" },
    ]);
  });

  it("accepts CRLF and CR line endings, also when CRLF is split between chunks", () => {
    const parser = new SseParser();

    const first = parser.push("event: a\r\ndata: 1\r");
    const second = parser.push("\n\r\nevent: b\rdata: 2\r\r");

    assert.deepEqual([...first, ...second], [
      { event: "a", data: "1" },
      { event: "b", data: "2" },
    ]);
  });

  it("ignores comments, unknown fields and blank lines without data", () => {
    const parser = new SseParser();

    const events = parser.push(": keep-alive\n\nid: 7\nretry: 1000\nevent: delta\ndata: x\n\n");

    assert.deepEqual(events, [{ event: "delta", data: "x" }]);
  });

  it("removes only the single space after the colon", () => {
    const parser = new SseParser();

    assert.deepEqual(parser.push("data:  dua spasi\ndata:tanpa spasi\n\n"), [
      { event: "message", data: " dua spasi\ntanpa spasi" },
    ]);
  });

  it("forgets the event name after each event", () => {
    const parser = new SseParser();

    const events = parser.push("event: delta\ndata: 1\n\ndata: 2\n\n");

    assert.deepEqual(events, [
      { event: "delta", data: "1" },
      { event: "message", data: "2" },
    ]);
  });
});
