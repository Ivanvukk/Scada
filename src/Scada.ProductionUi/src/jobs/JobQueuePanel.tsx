import { Button, makeStyles, Switch, Text, tokens } from "@fluentui/react-components";
import type { ApiResult } from "@scada/ui-shared";
import { useState } from "react";
import { confirmNextJob, switchJobQueue, type JobQueueDto } from "../api/jobQueuesApi";
import type { DeviceDto, JobDto } from "../api/types";
import { texts } from "../texts";
import { deviceText } from "./jobCells";
import type { JobQueues } from "./useJobQueues";

const useStyles = makeStyles({
  row: {
    display: "flex",
    alignItems: "center",
    flexWrap: "wrap",
    gap: tokens.spacingHorizontalM,
  },
});

/** What a job queue does, or why it waits or was switched off. */
// SDS-JOB-202 — Running job, waiting, or the reason
export function queueText(queue: JobQueueDto | undefined, jobs: readonly JobDto[]): string {
  if (queue?.state !== 1) {
    return queue?.reason ?? "";
  }
  const current = jobs.find((job) => job.id === queue.currentJobId);
  return current === undefined ? texts.queueWaitsForMachine : texts.queueRuns(current.jobName);
}

/** Switch of the job queue of each device with a job of today. */
// SDS-JOB-202 — Switch, text, and confirm button per device
export function JobQueuePanel({
  jobs,
  devices,
  jobQueues,
  report,
}: {
  jobs: readonly JobDto[];
  devices: DeviceDto[] | undefined;
  jobQueues: JobQueues;
  report: (result: ApiResult<unknown>) => void;
}) {
  const styles = useStyles();
  const [busy, setBusy] = useState(false);
  const act = async (request: Promise<ApiResult<JobQueueDto>>) => {
    setBusy(true);
    const result = await request;
    setBusy(false);
    report(result);
    jobQueues.reload();
  };

  return (
    <div>
      {jobQueues.failed && <Text as="p">{texts.queuesNotAvailable}</Text>}
      {[...new Set(jobs.map((job) => job.deviceId))].map((deviceId) => {
        const queue = jobQueues.queues.find((entry) => entry.deviceId === deviceId);
        return (
          <div key={deviceId} className={styles.row}>
            <Switch
              label={texts.queueSwitch(deviceText(deviceId, devices))}
              checked={queue !== undefined && queue.state !== 0}
              disabled={busy || jobQueues.failed}
              onChange={(_, data) => void act(switchJobQueue(deviceId, data.checked))}
            />
            <Text>{queueText(queue, jobs)}</Text>
            {queue?.state === 2 && (
              <Button size="small" disabled={busy} onClick={() => void act(confirmNextJob(deviceId))}>
                {texts.startNextJob}
              </Button>
            )}
          </div>
        );
      })}
    </div>
  );
}
