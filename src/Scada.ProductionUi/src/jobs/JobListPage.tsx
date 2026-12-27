import {
  Button,
  createTableColumn,
  DataGrid,
  DataGridBody,
  DataGridCell,
  DataGridHeader,
  DataGridHeaderCell,
  DataGridRow,
  Field,
  Input,
  Link,
  makeStyles,
  Text,
  tokens,
  type TableColumnDefinition,
} from "@fluentui/react-components";
import { ConfirmDialog, PageHeader, PageStack, UnreachableBanner, useApiLoad, useResultFeedback } from "@scada/ui-shared";
import { useEffect, useMemo, useRef, useState } from "react";
import { getDevices } from "../api/devicesApi";
import { createJob, deleteJob, getJobs, sendDay, sendJob, updateJob } from "../api/jobsApi";
import type { JobDto, JobInput } from "../api/types";
import { texts } from "../texts";
import { deviceText, sendStateText } from "./jobCells";
import { JobDetailsDialog } from "./JobDetailsDialog";
import { JobFormDialog } from "./JobFormDialog";
import { useJobProgress } from "./jobProgress";
import { JobQueuePanel } from "./JobQueuePanel";
import { useJobQueues } from "./useJobQueues";

const useStyles = makeStyles({
  days: {
    display: "flex",
    alignItems: "flex-end",
    gap: tokens.spacingHorizontalS,
  },
  actionsCell: {
    flexGrow: 0,
    flexShrink: 0,
    flexBasis: "232px",
  },
  rowActions: {
    display: "flex",
    gap: tokens.spacingHorizontalS,
  },
});

const pad = (value: number) => String(value).padStart(2, "0");

// SDS-JOB-69 — Local calendar date as yyyy-MM-dd
function dayOf(date: Date): string {
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

// SDS-JOB-71 — One calendar day earlier or later
function shiftDay(day: string, days: number): string {
  const [year, month, date] = day.split("-").map(Number);
  return dayOf(new Date(year, month - 1, date + days));
}

/** Open job form: the job to edit, or none for a new job. */
interface JobForm {
  job?: JobDto;
}

/** Jobs of the chosen day with their actions. */
// SDS-JOB-70 — Jobs of the chosen day in a Fluent DataGrid
export function JobListPage() {
  const styles = useStyles();
  // SDS-PUI-19 — Request-failed toast on a serverError result
  const { unreachable, report } = useResultFeedback(texts.requestFailed);
  // SDS-JOB-69 — Chosen day starts at the browser's local date
  const [day, setDay] = useState(() => dayOf(new Date()));
  const [jobs, setJobs] = useState<JobDto[] | undefined>(undefined);
  const [sending, setSending] = useState<ReadonlySet<string>>(new Set());
  const [sendingDay, setSendingDay] = useState(false);
  const [form, setForm] = useState<JobForm | undefined>(undefined);
  const [shown, setShown] = useState<JobDto | undefined>(undefined);
  const [toDelete, setToDelete] = useState<JobDto | undefined>(undefined);

  // SDS-JOB-69, SDS-JOB-204 — Load the chosen day's jobs, no timer
  const jobsLoad = useApiLoad(() => getJobs(day), [day]);
  // SDS-JOB-75 — Load the devices for their names
  const devicesLoad = useApiLoad(getDevices, []);
  const devices = devicesLoad.result?.kind === "ok" ? devicesLoad.result.value : undefined;

  // SDS-JOB-176 — Progress of the shown sent jobs
  const progress = useJobProgress(jobs);

  useEffect(() => {
    if (jobsLoad.result === undefined) {
      return;
    }
    // SDS-JOB-76, SDS-JOB-77 — Banner or toast for the table load
    report(jobsLoad.result);
    setJobs(jobsLoad.result.kind === "ok" ? jobsLoad.result.value : undefined);
  }, [jobsLoad.result, report]);

  // SDS-JOB-204 — Same day again without the loading text
  const shownDay = useRef(day);
  shownDay.current = day;
  const refreshJobs = async () => {
    const result = await getJobs(day);
    if (shownDay.current !== day) {
      return;
    }
    report(result);
    if (result.kind === "ok") {
      setJobs(result.value);
    }
  };
  // SDS-JOB-203, SDS-JOB-204 — Job queues, table again on a change
  const jobQueues = useJobQueues(() => void refreshJobs());

  // SDS-JOB-85, SDS-JOB-94 — Close, show the planned day, or reload on notFound
  const save = async (input: JobInput) => {
    const editing = form?.job;
    // SDS-JOB-82, SDS-JOB-89 — POST a new job, PUT an edited one
    const result = editing === undefined ? await createJob(input) : await updateJob(editing.id, input);
    report(result);
    if (result.kind === "ok") {
      setForm(undefined);
      setDay(result.value.plannedDay);
      jobsLoad.reload();
    } else if (result.kind === "notFound") {
      jobsLoad.reload();
    }
    return result;
  };

  // SDS-JOB-90, SDS-JOB-94 — DELETE after confirmation, then reload
  const confirmDelete = async () => {
    if (toDelete === undefined) {
      return;
    }
    const job = toDelete;
    setToDelete(undefined);
    const result = await deleteJob(job.id);
    report(result);
    if (result.kind === "ok" || result.kind === "notFound") {
      jobsLoad.reload();
    }
  };

  // SDS-JOB-91 — POST /api/jobs/{id}/send
  const send = async (job: JobDto) => {
    // SDS-JOB-92 — Mark the job as sending
    setSending((current) => new Set(current).add(job.id));
    const result = await sendJob(job.id);
    setSending((current) => {
      const next = new Set(current);
      next.delete(job.id);
      return next;
    });
    report(result);
    if (result.kind === "ok") {
      // SDS-JOB-93 — Replace the row by the returned job
      setJobs((current) => current?.map((row) => (row.id === result.value.id ? result.value : row)));
    } else if (result.kind === "notFound") {
      // SDS-JOB-94 — Reload on notFound of a send
      jobsLoad.reload();
    }
  };

  // SDS-JOB-166 — Send the chosen day's jobs
  const startSendDay = async () => {
    // SDS-JOB-151 — Disabled with "Sending…" while the request runs
    setSendingDay(true);
    const result = await sendDay(day);
    setSendingDay(false);
    report(result);
    // SDS-JOB-152 — Reload the table when Send day ends
    jobsLoad.reload();
  };

  // SDS-JOB-70 — Job name, device, nominal parts, and send state columns
  const columns = useMemo<TableColumnDefinition<JobDto>[]>(
    () => [
      // SDS-JOB-149 — Start column before the job name
      createTableColumn<JobDto>({
        columnId: "plannedStart",
        renderHeaderCell: () => texts.jobStart,
        renderCell: (job) => job.plannedStart,
      }),
      createTableColumn<JobDto>({
        columnId: "jobName",
        renderHeaderCell: () => texts.jobItems.jobName,
        // SDS-JOB-88 — Job name opens the job details
        renderCell: (job) => <Link onClick={() => setShown(job)}>{job.jobName}</Link>,
      }),
      createTableColumn<JobDto>({
        columnId: "deviceId",
        renderHeaderCell: () => texts.jobItems.deviceId,
        renderCell: (job) => deviceText(job.deviceId, devices),
      }),
      createTableColumn<JobDto>({
        columnId: "nominalParts",
        renderHeaderCell: () => texts.jobItems.nominalParts,
        renderCell: (job) => String(job.nominalParts),
      }),
      createTableColumn<JobDto>({
        columnId: "sendState",
        // SDS-JOB-79 — Send state header with the browser zone
        renderHeaderCell: () => `${texts.jobSendState} (${Intl.DateTimeFormat().resolvedOptions().timeZone})`,
        // SDS-JOB-92 — "Sending…" while the send runs
        renderCell: (job) => (sending.has(job.id) ? texts.sending : sendStateText(job)),
      }),
      createTableColumn<JobDto>({
        columnId: "progress",
        // SDS-JOB-178 — Progress column after the send state
        renderHeaderCell: () => texts.jobProgress,
        renderCell: (job) => progress(job),
      }),
      createTableColumn<JobDto>({
        columnId: "actions",
        renderHeaderCell: () => texts.actions,
        renderCell: (job) => (
          <div className={styles.rowActions}>
            {
              // SDS-JOB-89 — Edit opens the form filled from the row
              <Button size="small" onClick={() => setForm({ job })}>{texts.edit}</Button>
            }
            {
              // SDS-JOB-90 — Delete asks for confirmation
              <Button size="small" onClick={() => setToDelete(job)}>{texts.delete}</Button>
            }
            {
              // SDS-JOB-91, SDS-JOB-92 — Send, disabled while sending
              <Button size="small" disabled={sending.has(job.id)} onClick={() => void send(job)}>
                {texts.send}
              </Button>
            }
          </div>
        ),
      }),
    ],
    // send reads only setters and the stable reload, so it is not a dependency.
    [devices, sending, progress, styles.rowActions],
  );

  // SDS-PUI-18, SDS-JOB-76 — Banner on an unreachable result of any request
  const showUnreachable = unreachable || devicesLoad.result?.kind === "unreachable";

  return (
    <PageStack>
      {
        // SDS-JOB-72, SDS-JOB-82, SDS-JOB-166 — Jobs title, New job, Refresh, Send day
        <PageHeader
          title={texts.jobList}
          actions={
            <>
              <Button appearance="primary" onClick={() => setForm({})}>
                {texts.jobNew}
              </Button>
              <Button
                onClick={() => {
                  jobsLoad.reload();
                  devicesLoad.reload();
                  jobQueues.reload();
                }}
              >
                {texts.refresh}
              </Button>
              <Button disabled={sendingDay} onClick={() => void startSendDay()}>
                {sendingDay ? texts.sending : texts.sendDay}
              </Button>
            </>
          }
        />
      }
      {
        // SDS-JOB-71 — Chosen day with previous and next day
        <div className={styles.days}>
          <Field label={texts.jobDay}>
            <Input type="date" value={day} onChange={(_, data) => setDay(data.value)} />
          </Field>
          <Button onClick={() => setDay(shiftDay(day, -1))}>{texts.previousDay}</Button>
          <Button onClick={() => setDay(shiftDay(day, 1))}>{texts.nextDay}</Button>
        </div>
      }
      <UnreachableBanner show={showUnreachable} text={texts.jobServiceUnreachable} />
      {
        // SDS-JOB-74 — Loading text instead of the table
        !showUnreachable && jobsLoad.loading && <Text as="p">{texts.loading}</Text>
      }
      {
        // SDS-JOB-74 — Empty answer text instead of the table
        !showUnreachable && !jobsLoad.loading && jobs?.length === 0 && <Text as="p">{texts.noJobs}</Text>
      }
      {
        // SDS-JOB-202 — Job queues above the table of today
        !showUnreachable && !jobsLoad.loading && jobs !== undefined && jobs.length > 0 && day === dayOf(new Date()) && (
          <JobQueuePanel jobs={jobs} devices={devices} jobQueues={jobQueues} report={report} />
        )
      }
      {!showUnreachable && !jobsLoad.loading && jobs !== undefined && jobs.length > 0 && (
        // SDS-JOB-70 — Answer order, no sorting, no pager
        <DataGrid items={jobs} columns={columns} getRowId={(job: JobDto) => job.id}>
          <DataGridHeader>
            <DataGridRow>
              {({ columnId, renderHeaderCell }) => (
                <DataGridHeaderCell className={columnId === "actions" ? styles.actionsCell : undefined}>
                  {renderHeaderCell()}
                </DataGridHeaderCell>
              )}
            </DataGridRow>
          </DataGridHeader>
          <DataGridBody<JobDto>>
            {({ item, rowId }) => (
              <DataGridRow<JobDto> key={rowId}>
                {({ columnId, renderCell }) => (
                  <DataGridCell className={columnId === "actions" ? styles.actionsCell : undefined}>
                    {renderCell(item)}
                  </DataGridCell>
                )}
              </DataGridRow>
            )}
          </DataGridBody>
        </DataGrid>
      )}
      {form !== undefined && (
        <JobFormDialog
          job={form.job}
          plannedDay={day}
          devices={devices ?? []}
          onSave={save}
          onCancel={() => setForm(undefined)}
        />
      )}
      {shown !== undefined && <JobDetailsDialog job={shown} devices={devices} onClose={() => setShown(undefined)} />}
      <ConfirmDialog
        open={toDelete !== undefined}
        title={texts.deleteJobTitle}
        question={texts.deleteJobQuestion(toDelete?.jobName ?? "")}
        confirmText={texts.delete}
        cancelText={texts.cancel}
        onConfirm={() => void confirmDelete()}
        onCancel={() => setToDelete(undefined)}
      />
    </PageStack>
  );
}
