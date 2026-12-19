import { useCallback, useEffect, useState } from "react";
import type { ChatApi } from "@/lib/chat-api";
import type { HealthStatus } from "@/lib/api-types";

export type ServiceHealth = "checking" | "healthy" | "unhealthy" | "unreachable";

const HealthPollMs = 30_000;

const byStatus: Record<HealthStatus, ServiceHealth> = {
  Healthy: "healthy",
  Degraded: "unhealthy",
  Unhealthy: "unhealthy",
};

/** Asks GET /health now and every 30 seconds; `recheck` asks again at once (e.g. after a failed reply). */
export function useServiceHealth(api: ChatApi): { health: ServiceHealth; recheck: () => void } {
  const [health, setHealth] = useState<ServiceHealth>("checking");

  const recheck = useCallback(() => {
    api.getHealth().then(
      (status) => setHealth(byStatus[status] ?? "unhealthy"),
      () => setHealth("unreachable"),
    );
  }, [api]);

  useEffect(() => {
    recheck();
    const timer = setInterval(recheck, HealthPollMs);
    return () => clearInterval(timer);
  }, [recheck]);

  return { health, recheck };
}
