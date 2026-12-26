import type { ApiResult } from "@scada/ui-shared";
import { useEffect, useState } from "react";

/** Latest ok answer of a poll, and whether the latest request failed. */
export interface Poll<T> {
  /** Value of the latest ok answer, undefined before the first one. */
  value: T | undefined;
  /** Unreachable or serverError while the latest request failed, otherwise undefined. */
  failure: "unreachable" | "serverError" | undefined;
}

/** Runs the request at once and then every 1000 ms while mounted. No request means no poll. */
// SDS-MLD-80 — Poll at once, then every 1000 ms, no overlapping requests
export function usePoll<T>(request: (() => Promise<ApiResult<T>>) | undefined, key: string): Poll<T> {
  const [poll, setPoll] = useState<Poll<T>>({ value: undefined, failure: undefined });

  useEffect(() => {
    setPoll({ value: undefined, failure: undefined });
    if (request === undefined) {
      return;
    }
    let current = true;
    let running = false;
    const run = async () => {
      if (running) {
        return;
      }
      running = true;
      const result = await request();
      running = false;
      if (!current) {
        return;
      }
      if (result.kind === "ok") {
        setPoll({ value: result.value, failure: undefined });
      } else {
        const failure = result.kind === "unreachable" ? "unreachable" : "serverError";
        setPoll((previous) => ({ ...previous, failure }));
      }
    };
    void run();
    const timer = setInterval(() => void run(), 1000);
    return () => {
      current = false;
      clearInterval(timer);
    };
    // The key names everything the request depends on, so the request itself is not a dependency.
  }, [key]);

  return poll;
}
