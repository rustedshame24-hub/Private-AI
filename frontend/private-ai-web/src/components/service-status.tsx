import type { ServiceHealth } from "@/hooks/use-service-health";

const text: Record<ServiceHealth, string> = {
  checking: "Memeriksa layanan…",
  healthy: "Ollama, database, dan indeks dokumen siap. Semua berjalan di komputer ini.",
  unhealthy: "Ollama, database, atau indeks dokumen bermasalah. Cek dengan: docker compose ps",
  unreachable: "API tidak bisa dihubungi.",
};

const dot: Record<ServiceHealth, string> = {
  checking: "bg-muted",
  healthy: "bg-accent",
  unhealthy: "bg-alert",
  unreachable: "bg-alert",
};

/** Footer line that says whether the local services answer (from GET /health). */
export function ServiceStatus({ health }: { health: ServiceHealth }) {
  return (
    <p role="status" className="flex items-start gap-2 text-[0.8125rem] leading-snug text-muted">
      <span aria-hidden="true" className={`mt-1.5 size-2 shrink-0 rounded-full ${dot[health]}`} />
      <span>{text[health]}</span>
    </p>
  );
}
