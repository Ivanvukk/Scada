import {
  Badge,
  makeStyles,
  Subtitle2,
  Table,
  TableBody,
  TableCell,
  TableHeader,
  TableHeaderCell,
  TableRow,
  Text,
  tokens,
} from "@fluentui/react-components";
import { formatLocalTime } from "@scada/ui-shared";
import type { ReactNode } from "react";
import { getLatestAlarms, getLatestEvents } from "../api/recordsApi";
import { texts } from "../texts";
import { usePoll, type Poll } from "../usePoll";

const useStyles = makeStyles({
  box: {
    minWidth: 0,
    padding: tokens.spacingHorizontalL,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
  },
  title: {
    display: "block",
    marginBottom: tokens.spacingVerticalS,
  },
  failure: {
    display: "block",
    color: tokens.colorPaletteRedForeground1,
  },
  time: {
    width: "170px",
  },
  narrow: {
    width: "80px",
  },
  text: {
    overflowWrap: "anywhere",
  },
});

/** One shown row: time, state or severity, and text. */
interface RecordRow {
  key: string;
  time: string;
  cells: readonly ReactNode[];
}

/** Box with the latest records as a table, newest first. */
// SDS-MLD-81 — Table of time, narrow column, severity, and text
function RecordList<T>({
  title,
  headers,
  poll,
  empty,
  unreachable,
  toRow,
}: {
  title: string;
  headers: readonly string[];
  poll: Poll<T[]>;
  empty: string;
  unreachable: string;
  toRow: (record: T) => RecordRow;
}) {
  const styles = useStyles();
  const className = (index: number) => (index === 0 ? styles.narrow : styles.text);
  return (
    <section aria-label={title} className={styles.box}>
      <Subtitle2 as="h2" className={styles.title}>
        {title}
      </Subtitle2>
      {
        // SDS-MLD-82 — Failure text in the box, last records stay
        poll.failure !== undefined && (
          <Text className={styles.failure}>{poll.failure === "unreachable" ? unreachable : texts.requestFailed}</Text>
        )
      }
      {poll.value?.length === 0 && <Text as="p">{empty}</Text>}
      {poll.value !== undefined && poll.value.length > 0 && (
        <Table size="extra-small" aria-label={title}>
          <TableHeader>
            <TableRow>
              <TableHeaderCell className={styles.time}>{texts.recordTime}</TableHeaderCell>
              {headers.map((header, index) => (
                <TableHeaderCell key={header} className={className(index)}>
                  {header}
                </TableHeaderCell>
              ))}
            </TableRow>
          </TableHeader>
          <TableBody>
            {poll.value.map(toRow).map((row) => (
              <TableRow key={row.key}>
                <TableCell className={styles.time}>{formatLocalTime(row.time)}</TableCell>
                {row.cells.map((cell, index) => (
                  <TableCell key={headers[index]} className={className(index)}>
                    {cell}
                  </TableCell>
                ))}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </section>
  );
}

/** The latest 10 events of a device. */
// SDS-MLD-83 — Severity, event type, and message of each event
export function LatestEvents({ deviceId }: { deviceId: string }) {
  const poll = usePoll(() => getLatestEvents(deviceId), deviceId);
  return (
    <RecordList
      title={texts.latestEvents}
      headers={[texts.recordSeverity, texts.recordType, texts.recordMessage]}
      poll={poll}
      empty={texts.noEvents}
      unreachable={texts.eventServiceUnreachable}
      toRow={(event) => ({
        key: `${event.eventId} ${event.deviceTime}`,
        time: event.deviceTime,
        cells: [event.severity, event.eventTypeName, event.message ?? ""],
      })}
    />
  );
}

/** The 10 alarms of a device with the latest changes. */
// SDS-MLD-84 — Active alarm highlighted, with severity and message
export function LatestAlarms({ deviceId }: { deviceId: string }) {
  const poll = usePoll(() => getLatestAlarms(deviceId), deviceId);
  return (
    <RecordList
      title={texts.latestAlarms}
      headers={[texts.recordSeverity, texts.alarmState, texts.recordMessage]}
      poll={poll}
      empty={texts.noAlarms}
      unreachable={texts.alarmServiceUnreachable}
      toRow={(alarm) => ({
        key: alarm.conditionId,
        time: alarm.deviceTime,
        cells: [
          alarm.severity,
          <Badge
            key="state"
            appearance={alarm.active ? "filled" : "outline"}
            color={alarm.active ? "danger" : "informative"}
          >
            {alarm.active ? texts.alarmActive : texts.alarmInactive}
          </Badge>,
          alarm.message ?? "",
        ],
      })}
    />
  );
}
