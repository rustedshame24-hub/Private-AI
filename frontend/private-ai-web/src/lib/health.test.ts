import { describe, it } from "node:test";
import assert from "node:assert/strict";
import type { ConnectorDto } from "./api-types.ts";
import { describeHealth, readHealth } from "./health.ts";

const system = (label: string, connected: boolean): ConnectorDto => ({ id: label.toLowerCase(), label, type: "mcp", connected, tools: [] });
const notAsked = () => Promise.reject(new Error("not needed"));

describe("the health of the services", () => {
  it("says that everything is ready, or what may be wrong with what every question needs", async () => {
    assert.match(describeHealth(await readHealth("Healthy", notAsked)), /siap/);
    assert.match(describeHealth(await readHealth("Unhealthy", notAsked)), /^Ollama, database, atau indeks dokumen bermasalah/);
    assert.match(describeHealth({ state: "unreachable" }), /^API tidak bisa dihubungi/);
  });

  it("names the connected system that does not answer, and blames nothing else", async () => {
    const health = await readHealth("Degraded", async () => [system("Gudang", true), system("Kasir", false)]);

    assert.deepEqual(health, { state: "degraded", systems: ["Kasir"] });
    assert.equal(describeHealth(health), "Kasir tidak bisa dihubungi, jadi pertanyaan tentang itu belum bisa dijawab. Yang lain siap.");
    assert.match(describeHealth({ state: "degraded", systems: ["Kasir", "Gudang"] }), /^Kasir dan Gudang tidak bisa dihubungi/);
  });

  it("still says so when it cannot be told which one it is", async () => {
    const health = await readHealth("Degraded", () => Promise.reject(new Error("403")));

    assert.match(describeHealth(health), /^Salah satu sistem yang tersambung tidak bisa dihubungi/);
  });

  it("takes a status it does not know for a problem", async () => {
    assert.deepEqual(await readHealth("Sleepy" as never, notAsked), { state: "unhealthy" });
  });
});
