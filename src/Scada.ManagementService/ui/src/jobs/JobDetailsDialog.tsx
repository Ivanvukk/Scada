import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  makeStyles,
  Text,
  tokens,
} from "@fluentui/react-components";
import type { DeviceDto, JobDto } from "../api/types";
import { texts } from "../texts";
import { deviceText, sendStateText } from "./jobCells";

const useStyles = makeStyles({
  // SDS-JOB-88 — Grid of SDS-UI-89: label and value columns
  grid: {
    display: "grid",
    gridTemplateColumns: "max-content 1fr",
    columnGap: tokens.spacingHorizontalXXL,
    rowGap: tokens.spacingVerticalS,
    margin: 0,
  },
  value: {
    margin: 0,
  },
});

type JobItem = keyof typeof texts.jobItems;

/** Shown text of one job item. */
function shownValue(job: JobDto, item: JobItem, devices: DeviceDto[] | undefined): string {
  switch (item) {
    case "deviceId":
      return deviceText(job.deviceId, devices);
    case "continueAtJobEnd":
      return job.continueAtJobEnd ? texts.yes : texts.no;
    default:
      return String(job[item]);
  }
}

/** Props of {@link JobDetailsDialog}. */
export interface JobDetailsDialogProps {
  job: JobDto;
  devices: DeviceDto[] | undefined;
  onClose: () => void;
}

/** Every item and the send state of one loaded job. */
// SDS-JOB-88 — Job items and send state from the loaded row
export function JobDetailsDialog({ job, devices, onClose }: JobDetailsDialogProps) {
  const styles = useStyles();
  const rows: [label: string, value: string][] = [
    ...(Object.keys(texts.jobItems) as JobItem[]).map((item): [string, string] => [
      texts.jobItems[item],
      shownValue(job, item, devices),
    ]),
    [texts.jobSendState, sendStateText(job)],
  ];
  return (
    <Dialog open onOpenChange={(_, data) => (data.open ? undefined : onClose())}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{texts.jobDetails}</DialogTitle>
          <DialogContent>
            <dl className={styles.grid}>
              {rows.map(([label, value]) => [
                <dt key={`${label}-label`}>
                  <Text weight="semibold">{label}</Text>
                </dt>,
                <dd key={`${label}-value`} className={styles.value}>
                  <Text>{value}</Text>
                </dd>,
              ])}
            </dl>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{texts.close}</Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
