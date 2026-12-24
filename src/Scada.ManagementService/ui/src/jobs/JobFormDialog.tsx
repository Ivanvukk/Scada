import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Dropdown,
  Input,
  makeStyles,
  Option,
  Switch,
  tokens,
} from "@fluentui/react-components";
import { useState, type FormEvent } from "react";
import type { ApiResult } from "../api/apiResult";
import type { DeviceDto, JobDto, JobInput } from "../api/types";
import { ErrorSummary } from "../errors/ErrorSummary";
import { FieldError } from "../errors/FieldError";
import { texts } from "../texts";

const useStyles = makeStyles({
  form: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalM,
  },
});

type TextItem =
  | "jobName"
  | "jobDescription"
  | "customerName"
  | "productionDatasetName"
  | "productionDatasetDescription"
  | "material"
  | "productName"
  | "productDescription"
  | "mouldId";
type NumberItem = "nominalParts" | "nominalBoxParts" | "expectedCycleTime" | "numCavities";

/** Input items after the device and the day, in the order of SDS-JOB-09. */
const inputItems: (TextItem | NumberItem | "continueAtJobEnd")[] = [
  "jobName",
  "jobDescription",
  "customerName",
  "productionDatasetName",
  "productionDatasetDescription",
  "material",
  "productName",
  "productDescription",
  "continueAtJobEnd",
  "nominalParts",
  "nominalBoxParts",
  "expectedCycleTime",
  "mouldId",
  "numCavities",
];
const numberItems: ReadonlySet<string> = new Set<NumberItem>([
  "nominalParts",
  "nominalBoxParts",
  "expectedCycleTime",
  "numCavities",
]);

/** Input state of the job form: entered texts, the chosen device id, and the switch. */
type JobFormValues = Record<TextItem | NumberItem | "deviceId" | "plannedDay", string> & { continueAtJobEnd: boolean };

/** Job body as sent: an empty or unreadable number is sent as null for the interface to report. */
type JobBody = Omit<JobInput, NumberItem> & Record<NumberItem, number | null>;

// SDS-JOB-82, SDS-JOB-89 — Empty form on the chosen day, or the row
function toValues(job: JobDto | undefined, plannedDay: string): JobFormValues {
  return {
    deviceId: job?.deviceId ?? "",
    plannedDay: job?.plannedDay ?? plannedDay,
    jobName: job?.jobName ?? "",
    jobDescription: job?.jobDescription ?? "",
    customerName: job?.customerName ?? "",
    productionDatasetName: job?.productionDatasetName ?? "",
    productionDatasetDescription: job?.productionDatasetDescription ?? "",
    material: job?.material ?? "",
    productName: job?.productName ?? "",
    productDescription: job?.productDescription ?? "",
    continueAtJobEnd: job?.continueAtJobEnd ?? false,
    nominalParts: job === undefined ? "" : String(job.nominalParts),
    nominalBoxParts: job === undefined ? "" : String(job.nominalBoxParts),
    expectedCycleTime: job === undefined ? "" : String(job.expectedCycleTime),
    mouldId: job?.mouldId ?? "",
    numCavities: job === undefined ? "" : String(job.numCavities),
  };
}

// SDS-JOB-87 — Empty or unreadable numbers are sent as null
function toBody(values: JobFormValues): JobBody {
  const body: Record<string, unknown> = { ...values };
  for (const item of numberItems) {
    const text = values[item as NumberItem];
    const number = Number(text);
    body[item] = text === "" || Number.isNaN(number) ? null : number;
  }
  return body as JobBody;
}

/** Props of {@link JobFormDialog}. */
export interface JobFormDialogProps {
  /** Job to edit, undefined for a new job. */
  job?: JobDto;
  /** Planned day of a new job, as yyyy-MM-dd. */
  plannedDay: string;
  devices: DeviceDto[];
  /** Sends the job data and returns the answer. */
  onSave: (input: JobInput) => Promise<ApiResult<JobDto>>;
  onCancel: () => void;
}

/** Form to create a job, or to edit the given job. */
// SDS-JOB-82, SDS-JOB-89 — Job form on a Fluent Dialog
export function JobFormDialog({ job, plannedDay, devices, onSave, onCancel }: JobFormDialogProps) {
  const styles = useStyles();
  const [values, setValues] = useState<JobFormValues>(() => toValues(job, plannedDay));
  const [errors, setErrors] = useState<Record<string, string[]> | undefined>(undefined);

  // SDS-JOB-86 — Show rejection, keep the entered values
  const save = async (event: FormEvent) => {
    event.preventDefault();
    const result = await onSave(toBody(values) as JobInput);
    setErrors(result.kind === "configurationErrors" ? result.errors : undefined);
  };

  const setItem = <K extends keyof JobFormValues>(item: K, value: JobFormValues[K]) =>
    setValues((current) => ({ ...current, [item]: value }));

  const deviceName = devices.find((device) => device.id === values.deviceId)?.name ?? "";

  return (
    <Dialog open onOpenChange={(_, data) => (data.open ? undefined : onCancel())}>
      <DialogSurface>
        <form noValidate onSubmit={(event) => void save(event)}>
          <DialogBody>
            <DialogTitle>{job === undefined ? texts.jobNew : texts.jobEdit}</DialogTitle>
            <DialogContent className={styles.form}>
              <ErrorSummary errors={errors} />
              {
                // SDS-JOB-84 — Device Dropdown of names, sends the id
                <FieldError name="deviceId" label={texts.jobItems.deviceId} errors={errors}>
                  <Dropdown
                    value={deviceName}
                    selectedOptions={values.deviceId === "" ? [] : [values.deviceId]}
                    onOptionSelect={(_, data) => setItem("deviceId", data.optionValue ?? "")}
                  >
                    {devices.map((device) => (
                      <Option key={device.id} value={device.id}>
                        {device.name}
                      </Option>
                    ))}
                  </Dropdown>
                </FieldError>
              }
              {
                // SDS-JOB-83 — Date input for the planned day
                <FieldError name="plannedDay" label={texts.jobItems.plannedDay} errors={errors}>
                  <Input
                    type="date"
                    value={values.plannedDay}
                    onChange={(_, data) => setItem("plannedDay", data.value)}
                  />
                </FieldError>
              }
              {inputItems.map((item) =>
                item === "continueAtJobEnd" ? (
                  // SDS-JOB-83 — Switch for continueAtJobEnd
                  <FieldError key={item} name={item} label={texts.jobItems[item]} errors={errors}>
                    <Switch
                      checked={values.continueAtJobEnd}
                      onChange={(_, data) => setItem("continueAtJobEnd", data.checked)}
                    />
                  </FieldError>
                ) : (
                  // SDS-JOB-83 — Text input, or number input for numbers
                  <FieldError key={item} name={item} label={texts.jobItems[item]} errors={errors}>
                    <Input
                      type={numberItems.has(item) ? "number" : "text"}
                      value={values[item]}
                      onChange={(_, data) => setItem(item, data.value)}
                    />
                  </FieldError>
                ),
              )}
            </DialogContent>
            <DialogActions>
              <Button appearance="primary" type="submit">
                {texts.save}
              </Button>
              <Button onClick={onCancel}>{texts.cancel}</Button>
            </DialogActions>
          </DialogBody>
        </form>
      </DialogSurface>
    </Dialog>
  );
}
