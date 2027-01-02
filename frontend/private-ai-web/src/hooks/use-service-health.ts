import { useCallback, useEffect, useState } from "react";
import type { ChatApi } from "@/lib/chat-api";
import { readHealth, type ServiceHealth } from "@/lib/health";

const HealthPollMs = 30_000;

/** Asks GET /health now and every 30 seconds; `recheck` asks again at once (e.g. after a failed reply). */
export function useServiceHealth(api: ChatApi): { health: ServiceHealth; recheck: () => void } {
  const [health, setHealth] = useState<ServiceHealth>({ state: "checking" });

  const recheck = useCallback(() => {
    api
      .getHealth()
      .then((status) => readHealth(status, api.listConnectors))
      .then(setHealth, () => setHealth({ state: "unreachable" }));
  }, [api]);

  useEffect(() => {
    recheck();
    const timer = setInterval(recheck, HealthPollMs);
    return () => clearInterval(timer);
  }, [recheck]);

  return { health, recheck };
}
