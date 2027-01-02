import type { ConnectorDto, HealthStatus } from "./api-types.ts";

/** What the footer says about the services: everything answers, a connected system does not, or what every question needs does not. */
export type ServiceHealth =
  | { state: "checking" | "healthy" | "unhealthy" | "unreachable" }
  /** The chat works, only the questions about these systems cannot be answered. */
  | { state: "degraded"; systems: string[] };

const states: Record<HealthStatus, "healthy" | "degraded" | "unhealthy"> = {
  Healthy: "healthy",
  Degraded: "degraded",
  Unhealthy: "unhealthy",
};

/** The state of GET /health. `connectors` are only asked for when it is a connected system that does not answer. */
export async function readHealth(status: HealthStatus, connectors: () => Promise<ConnectorDto[]>): Promise<ServiceHealth> {
  const state = states[status] ?? "unhealthy";
  if (state !== "degraded") {
    return { state };
  }
  // Which one it is only makes the sentence better, so without it there is still one.
  const systems = await connectors().catch((error: unknown) => {
    console.warn("Could not ask which system does not answer", error);
    return [];
  });
  return { state, systems: systems.filter((system) => !system.connected).map((system) => system.label) };
}

const listed = new Intl.ListFormat("id-ID", { type: "conjunction" });

const texts = {
  checking: "Memeriksa layanan…",
  healthy: "Ollama, database, dan indeks dokumen siap. Semua berjalan di komputer ini.",
  unhealthy: "Ollama, database, atau indeks dokumen bermasalah. Cek dengan: docker compose ps",
  unreachable: "API tidak bisa dihubungi.",
};

export function describeHealth(health: ServiceHealth): string {
  if (health.state !== "degraded") {
    return texts[health.state];
  }
  const systems = health.systems.length > 0 ? listed.format(health.systems) : "Salah satu sistem yang tersambung";
  return `${systems} tidak bisa dihubungi, jadi pertanyaan tentang itu belum bisa dijawab. Yang lain siap.`;
}
