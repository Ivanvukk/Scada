import { useApiLoad } from "@scada/ui-shared";
import { useEffect, useRef, useState } from "react";
import { getJobQueues, type JobQueueDto } from "../api/jobQueuesApi";
import { usePoll } from "../usePoll";

/** Job queues, refreshed every 1 s while one is on or waiting. */
export interface JobQueues {
  queues: readonly JobQueueDto[];
  /** Whether the latest request failed. */
  failed: boolean;
  reload: () => void;
}

/** Loads the job queues and calls onChange when one of them changed. */
// SDS-JOB-203 — Load once, poll while one is not Off
export function useJobQueues(onChange: () => void): JobQueues {
  const load = useApiLoad(getJobQueues, []);
  const [queues, setQueues] = useState<readonly JobQueueDto[] | undefined>(undefined);
  const active = queues?.some((queue) => queue.state !== 0) ?? false;
  const poll = usePoll(active ? getJobQueues : undefined, String(active));

  useEffect(() => {
    if (load.result?.kind === "ok") {
      setQueues(load.result.value);
    }
  }, [load.result]);

  useEffect(() => {
    if (poll.value !== undefined) {
      setQueues(poll.value);
    }
  }, [poll.value]);

  // SDS-JOB-204 — A changed changedAt calls onChange, not the first answer
  const stamp = queues?.map((queue) => `${queue.deviceId} ${queue.changedAt}`).join();
  const lastStamp = useRef<string | undefined>(undefined);
  useEffect(() => {
    if (lastStamp.current !== undefined && stamp !== lastStamp.current) {
      onChange();
    }
    lastStamp.current = stamp;
    // onChange is read from the render that changed the stamp, so it is not a dependency.
  }, [stamp]);

  const failed = poll.failure !== undefined || (load.result !== undefined && load.result.kind !== "ok");
  return { queues: queues ?? [], failed, reload: load.reload };
}
