import { Button, makeStyles, mergeClasses, MessageBar, MessageBarBody, Subtitle2, Text, tokens } from "@fluentui/react-components";
import { formatLocalTime, PageHeader, PageStack, UnreachableBanner, useApiLoad, type ApiResult } from "@scada/ui-shared";
import { useEffect, useMemo, useState, type ReactNode } from "react";
import { enumOf, euromapEnumTexts } from "../api/enums";
import {
  callAction,
  getE77Devices,
  getMachineDescription,
  type ActionResultDto,
  type MesMessage,
  type MouldingAction,
} from "../api/mouldingApi";
import { getTags, getTagValues, type TagDto, type TagValueDto } from "../api/tagsApi";
import { valueText } from "../tagWatch/TagWatchView";
import { texts } from "../texts";
import { EnumValue } from "./EnumValue";
import { buildSections, type SectionField } from "./faceplateSections";
import { LatestAlarms, LatestEvents } from "./LatestRecords";
import { MessageDialog } from "./MessageDialog";

const useStyles = makeStyles({
  actions: {
    display: "flex",
    flexWrap: "wrap",
    gap: tokens.spacingHorizontalS,
  },
  // SDS-MLD-63 — Bordered boxes in a grid, Status full width
  sections: {
    display: "grid",
    gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 420px), 1fr))",
    gap: tokens.spacingHorizontalL,
  },
  section: {
    minWidth: 0,
    padding: tokens.spacingHorizontalL,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
  },
  wide: {
    gridColumn: "1 / -1",
  },
  title: {
    display: "block",
    marginBottom: tokens.spacingVerticalS,
  },
  label: {
    color: tokens.colorNeutralForeground3,
  },
  rows: {
    display: "grid",
    gridTemplateColumns: "max-content minmax(0, 1fr)",
    columnGap: tokens.spacingHorizontalXXL,
    rowGap: tokens.spacingVerticalXS,
    margin: 0,
  },
  row: {
    display: "contents",
  },
  value: {
    margin: 0,
    overflowWrap: "anywhere",
  },
});

// SDS-MLD-40, SDS-MLD-41, SDS-MLD-86 — Buttons with their action
const buttons: readonly { action: MouldingAction; label: string }[] = [
  { action: "StartJob", label: texts.faceplateActions.startJob },
  { action: "InterruptJob", label: texts.faceplateActions.interruptJob },
  { action: "FinishJob", label: texts.faceplateActions.finishJob },
  { action: "StopAtCycleEnd", label: texts.faceplateActions.stopAtCycleEnd },
  { action: "ResetJobCounters", label: texts.faceplateActions.resetJobCounters },
  { action: "EnableAutomaticRun", label: texts.faceplateActions.enableAutomaticRun },
  { action: "DisableAutomaticRun", label: texts.faceplateActions.disableAutomaticRun },
  { action: "ReleaseProduction", label: texts.faceplateActions.releaseProduction },
  { action: "WithdrawProductionRelease", label: texts.faceplateActions.withdrawProductionRelease },
  { action: "SetMESMessage", label: texts.faceplateActions.setMessage },
  { action: "ClearMESMessage", label: texts.faceplateActions.clearMessage },
  { action: "SetMachineTime", label: texts.faceplateActions.setMachineTime },
];

/** Failure of a TagService request. */
type Failure = "unreachable" | "serverError" | undefined;

/** Latest ok getTagValues answer with the ids of its request. */
interface ValuesAnswer {
  ids: readonly string[];
  values: readonly TagValueDto[];
}

/** Result of the latest action: the TagService answer, or a failed request. */
type ActionResult =
  | { kind: "answer"; label: string; answer: ActionResultDto }
  | { kind: "unreachable" | "serverError" };

/** One field: its label and, once the tags are loaded, its field tag or null. */
interface FieldEntry extends SectionField {
  tag: TagDto | null | undefined;
}

/** Unreachable or serverError of a result, otherwise undefined. */
const failureOf = (result: ApiResult<unknown> | undefined): Failure =>
  result?.kind === "unreachable" || result?.kind === "serverError" ? result.kind : undefined;

/** Box with rows of name and value. */
function Section({ title, wide, rows }: { title: string; wide?: boolean; rows: readonly { label: string; value: ReactNode }[] }) {
  const styles = useStyles();
  return (
    <section aria-label={title} className={mergeClasses(styles.section, wide && styles.wide)}>
      <Subtitle2 as="h2" className={styles.title}>
        {title}
      </Subtitle2>
      <dl className={styles.rows}>
        {rows.map((row) => (
          <div key={row.label} className={styles.row}>
            <dt className={styles.label}>{row.label}</dt>
            <dd className={styles.value}>{row.value}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

/** Faceplate of one E77 device with its values and job action buttons. */
// SDS-MLD-29, SDS-MLD-31 — Machine description and tags loaded once per mount
export function Faceplate({ deviceId }: { deviceId: string }) {
  const styles = useStyles();
  // SDS-MLD-56 — Devices loaded for the heading
  const devicesLoad = useApiLoad(getE77Devices, []);
  // SDS-MLD-29 — Machine description loaded once per mount
  const descriptionLoad = useApiLoad(() => getMachineDescription(deviceId), []);
  // SDS-MLD-29 — Configured tags loaded once per mount
  const tagsLoad = useApiLoad(getTags, []);
  const [answer, setAnswer] = useState<ValuesAnswer | undefined>(undefined);
  const [pollFailure, setPollFailure] = useState<Failure>(undefined);
  const [running, setRunning] = useState<readonly MouldingAction[]>([]);
  // SDS-MLD-44 — Action result in component state
  const [actionResult, setActionResult] = useState<ActionResult | undefined>(undefined);
  const [messageOpen, setMessageOpen] = useState(false);

  // SDS-MLD-56 — Name of the device with the faceplate's id
  const deviceName =
    devicesLoad.result?.kind === "ok" ? devicesLoad.result.value.find((device) => device.id === deviceId)?.name : undefined;

  const description = descriptionLoad.result;
  // SDS-MLD-31 — Only the first Interface of the content
  const firstInterface = description?.kind === "ok" ? description.value?.interfaces?.[0] : undefined;
  // SDS-MLD-30 — notFound or no interfaces[0]
  const noMachineDescription = description?.kind === "notFound" || (description?.kind === "ok" && !firstInterface);
  const tags = tagsLoad.result?.kind === "ok" ? tagsLoad.result.value : undefined;

  // SDS-MLD-58 — Every variable of the Interface by section
  const fieldSections = useMemo(() => {
    if (firstInterface === undefined) {
      return [];
    }
    return buildSections(firstInterface).map((section) => ({
      ...section,
      fields: section.fields.map(
        (field): FieldEntry => ({
          ...field,
          // SDS-MLD-09 — First tag of the device with the variable's address
          tag:
            tags === undefined
              ? undefined
              : (tags.find((tag) => tag.deviceId === deviceId && tag.address === field.variable.address) ?? null),
        }),
      ),
    }));
  }, [firstInterface, tags, deviceId]);

  // SDS-MLD-39 — Distinct field tag ids
  const fieldTagIds = useMemo(() => {
    const ids = new Set<string>();
    for (const section of fieldSections) {
      for (const field of section.fields) {
        if (field.tag) {
          ids.add(field.tag.id);
        }
      }
    }
    return [...ids];
  }, [fieldSections]);

  // SDS-MLD-39 — Poll at once, then every 1000 ms, cleared as SDS-TWT-37
  useEffect(() => {
    if (fieldTagIds.length === 0) {
      return;
    }
    const poll = async () => {
      const ids = fieldTagIds;
      const result = await getTagValues(ids);
      // SDS-MLD-46 — Poll failure set by failures, cleared by ok
      if (result.kind === "ok") {
        setPollFailure(undefined);
        setAnswer({ ids, values: result.value });
      } else if (result.kind === "unreachable" || result.kind === "serverError") {
        setPollFailure(result.kind);
      }
    };
    void poll();
    const timer = setInterval(() => void poll(), 1000);
    return () => clearInterval(timer);
  }, [fieldTagIds]);

  // SDS-MLD-47 — One banner: a failed load, otherwise the poll failure
  const failure =
    failureOf(devicesLoad.result) ?? failureOf(description) ?? failureOf(tagsLoad.result) ?? pollFailure;

  // SDS-MLD-35, SDS-MLD-36, SDS-MLD-37, SDS-MLD-38 — Value of a field, no timestamp
  const fieldValue = (field: FieldEntry): ReactNode => {
    // SDS-MLD-36 — Empty before getTags answered ok
    if (field.tag === undefined) {
      return "";
    }
    // SDS-MLD-36 — No field tag shows noTag
    if (field.tag === null) {
      return texts.noTag;
    }
    const tagId = field.tag.id;
    // SDS-MLD-37 — Empty until a request with the tag answered ok
    if (!answer?.ids.includes(tagId)) {
      return "";
    }
    const entry = answer.values.find((value) => value.tagId === tagId);
    // SDS-MLD-37 — No entry shows noValue, as SDS-TWT-30
    if (entry === undefined) {
      return texts.noValue;
    }
    // SDS-MLD-37 — Quality 1 shows badQuality, as SDS-TWT-29
    if (entry.quality === 1) {
      return texts.badQuality;
    }
    // SDS-MLD-38 — DateTime value in local time
    if (field.variable.dataType === "DateTime") {
      return formatLocalTime(String(entry.value));
    }
    // SDS-MLD-67 — All enumeration values only for a Good value
    const options = euromapEnumTexts[field.variable.name];
    const enumeration = enumOf(entry.value);
    if (options && enumeration) {
      return <EnumValue options={options} current={enumeration.number} />;
    }
    // SDS-MLD-66 — Name or number of any other enumeration
    if (field.variable.dataType === "Enumeration" && enumeration) {
      return enumeration.name ?? String(enumeration.number);
    }
    // SDS-MLD-37 — Compact JSON or String, as SDS-TWT-32
    return valueText(entry.value);
  };

  // SDS-MLD-41, SDS-MLD-42, SDS-MLD-44 — Call at once, button disabled until its result
  const act = async (action: MouldingAction, label: string, message?: MesMessage) => {
    setActionResult(undefined);
    setRunning((current) => [...current, action]);
    const result = await callAction(deviceId, action, message);
    setRunning((current) => current.filter((item) => item !== action));
    if (result.kind === "ok") {
      setActionResult({ kind: "answer", label, answer: result.value });
    } else if (result.kind === "unreachable" || result.kind === "serverError") {
      // SDS-MLD-48 — Failed request is the action result
      setActionResult({ kind: result.kind });
    }
  };

  const dataSection = (section: (typeof fieldSections)[number], identification: Record<string, unknown>) => (
    <Section
      key={section.title}
      title={section.title}
      wide={section.wide}
      rows={
        section.title === texts.faceplateSections.identification
          ? // SDS-MLD-32 — Identification members with their values
            Object.entries(identification).map(([name, value]) => ({ label: name, value: valueText(value) }))
          : section.fields.map((field) => ({ label: field.label, value: fieldValue(field) }))
      }
    />
  );

  return (
    <PageStack>
      {
        // SDS-MLD-56 — Device name as heading
        <PageHeader title={deviceName ?? ""} />
      }
      {
        // SDS-MLD-47 — Unreachable banner
        <UnreachableBanner show={failure === "unreachable"} text={texts.tagServiceUnreachable} />
      }
      {
        // SDS-MLD-47 — Request failed banner
        <UnreachableBanner show={failure === "serverError"} text={texts.requestFailed} />
      }
      {
        // SDS-MLD-30 — No Machine description text and no buttons
        noMachineDescription && <Text as="p">{texts.noMachineDescription}</Text>
      }
      {firstInterface !== undefined && (
        <>
          {
            // SDS-MLD-40, SDS-MLD-86 — The action buttons
            <div className={styles.actions}>
              {buttons.map((button) => (
                <Button
                  key={button.action}
                  disabled={running.includes(button.action)}
                  onClick={() =>
                    // SDS-MLD-87 — The message button opens its form first
                    button.action === "SetMESMessage" ? setMessageOpen(true) : void act(button.action, button.label)
                  }
                >
                  {button.label}
                </Button>
              ))}
            </div>
          }
          {
            // SDS-MLD-43, SDS-MLD-57 — Answer in a success or error MessageBar
            actionResult?.kind === "answer" && (
              <MessageBar intent={actionResult.answer.accepted ? "success" : "error"}>
                <MessageBarBody>
                  {actionResult.answer.accepted
                    ? texts.actionAccepted(actionResult.label)
                    : texts.actionFailed(actionResult.label, actionResult.answer.reason ?? "")}
                </MessageBarBody>
              </MessageBar>
            )
          }
          {
            // SDS-MLD-48 — Failed action request only while no banner shows
            <UnreachableBanner
              show={failure === undefined && actionResult?.kind === "unreachable"}
              text={texts.tagServiceUnreachable}
            />
          }
          {
            // SDS-MLD-48 — Failed action request only while no banner shows
            <UnreachableBanner
              show={failure === undefined && actionResult?.kind === "serverError"}
              text={texts.requestFailed}
            />
          }
          <div className={styles.sections}>
            {fieldSections.filter((section) => section.wide).map((section) => dataSection(section, firstInterface.identification))}
            {
              // SDS-MLD-81 — Latest events and alarms after Status
              <>
                <LatestEvents deviceId={deviceId} />
                <LatestAlarms deviceId={deviceId} />
              </>
            }
            {fieldSections.filter((section) => !section.wide).map((section) => dataSection(section, firstInterface.identification))}
          </div>
          {messageOpen && (
            <MessageDialog
              onCancel={() => setMessageOpen(false)}
              onSend={(message) => {
                setMessageOpen(false);
                void act("SetMESMessage", texts.faceplateActions.setMessage, message);
              }}
            />
          )}
        </>
      )}
    </PageStack>
  );
}
