import { describe, it } from "node:test";
import assert from "node:assert/strict";
import type { MemoriesDto, MemoryNoteDto } from "./api-types.ts";
import { MaxNoteLength, describeMemory, describeNotesToGo, describeValidity, isAside, kindLabel, noteOfCorrection, notesRead } from "./memory.ts";

function note(id: string, conversationId: string | null = null): MemoryNoteDto {
  const at = "2027-01-03T02:00:00Z";
  return { id, text: id, kind: "context", validUntil: null, conversationId, conversationTitle: null, isOver: false, createdAt: at, changedAt: at };
}

const memory: MemoriesDto = { isOn: true, notes: [note("n1", "c1"), note("n2", "c1"), note("n3", "c2"), note("n4")] };
const read = (...ids: string[]) => ({ read: ids, saved: null, mayReplace: null });

describe("a note", () => {
  it("says what it is and how long it holds", () => {
    assert.equal(kindLabel("preference"), "Cara menjawab");
    assert.equal(describeValidity({ validUntil: null, isOver: false }), null);
    assert.equal(describeValidity({ validUntil: "2027-07-31", isOver: false }), "Berlaku sampai 31 Jul 2027");
    assert.equal(describeValidity({ validUntil: "2026-12-01", isOver: true }), "Sudah lewat (1 Des 2026), tidak dipakai lagi");
  });

  it("is counted next to the link, unless the memory is off", () => {
    assert.equal(describeMemory(memory), "4 catatan");
    assert.equal(describeMemory({ ...memory, isOn: false }), "mati");
  });
});

describe("the notes of a reply", () => {
  it("are those that still exist, in the order they were read, and how many do not", () => {
    const { found, deleted } = notesRead(memory, read("n3", "gone", "n1"));

    assert.deepEqual(found.map(({ id }) => id), ["n3", "n1"]);
    assert.equal(deleted, 1);
  });

  it("make it an aside when none was read", () => {
    assert.equal(isAside(null), false);
    assert.equal(isAside(read("n1")), false);
    assert.equal(isAside({ read: [], saved: "n1", mayReplace: null }), true);
    assert.equal(isAside(read()), true);
  });
});

describe("describeNotesToGo", () => {
  it("counts the notes that come from a conversation", () => {
    assert.equal(describeNotesToGo(memory, "c1"), "2 catatan di Ingatan yang berasal dari sini ikut terhapus.");
    assert.equal(describeNotesToGo(memory, "c9"), null);
  });

  it("warns without a count when the notes are not known", () => {
    assert.equal(describeNotesToGo(null, "c1"), "Catatan di Ingatan yang berasal dari sini ikut terhapus.");
  });
});

describe("noteOfCorrection", () => {
  it("keeps what it is about", () => {
    assert.equal(noteOfCorrection("genset kita\n berapa kVA?", " 125 kVA\n"), 'Yang benar untuk "genset kita berapa kVA?": 125 kVA');
  });

  it("shortens a long question, and gives up on a long correction", () => {
    const shortened = noteOfCorrection("a".repeat(500), "125 kVA");

    assert.ok(shortened!.endsWith('…": 125 kVA'));
    assert.ok(shortened!.length <= MaxNoteLength);
    assert.equal(noteOfCorrection("berapa?", "a".repeat(300)), null);
  });
});
