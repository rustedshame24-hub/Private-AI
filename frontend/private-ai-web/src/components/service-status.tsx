import { describeHealth, type ServiceHealth } from "@/lib/health";

const dot: Record<ServiceHealth["state"], string> = {
  checking: "bg-muted",
  healthy: "bg-accent",
  degraded: "border-2 border-alert", // open: part of it works
  unhealthy: "bg-alert",
  unreachable: "bg-alert",
};

/** Footer line that says whether the local services answer (from GET /health). */
export function ServiceStatus({ health }: { health: ServiceHealth }) {
  return (
    <p role="status" className="flex items-start gap-2 text-[0.8125rem] leading-snug text-muted">
      <span aria-hidden="true" className={`mt-1.5 size-2 shrink-0 rounded-full ${dot[health.state]}`} />
      <span>{describeHealth(health)}</span>
    </p>
  );
}
