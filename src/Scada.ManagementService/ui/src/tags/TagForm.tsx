import {
  Button,
  Dropdown,
  Input,
  makeStyles,
  MessageBar,
  MessageBarBody,
  Option,
  Switch,
  tokens,
} from "@fluentui/react-components";
import { useEffect, useState, type FormEvent } from "react";
import { useLocation, useNavigate, useParams } from "react-router";
import type { ApiResult } from "../api/apiResult";
import { getDevices } from "../api/devicesApi";
import { dataAccessNames, dataTypeNames, tagTypeNames } from "../api/enums";
import { createTag, createTagWithoutDevice, getTag, updateTag, type TagInput } from "../api/tagsApi";
import type { DeviceDto, TagDto } from "../api/types";
import { useApiLoad } from "../api/useApiLoad";
import { ErrorSummary } from "../errors/ErrorSummary";
import { FieldError } from "../errors/FieldError";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { PageHeader, PageStack } from "../PageHeader";
import { texts } from "../texts";
import type { TagPrefill } from "../devices/tagPrefill";
import type { TagState } from "./TagDetailPage";

const useStyles = makeStyles({
  // SDS-UI-118 — One column of at most 640 px, spacingVerticalM gap
  form: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalM,
    maxWidth: "640px",
  },
  // SDS-UI-119 — Save and Cancel left-aligned
  buttons: {
    display: "flex",
    justifyContent: "flex-start",
    gap: tokens.spacingHorizontalS,
  },
});

type TextItem = "name" | "description" | "address" | "engineeringUnit";
type NumberItem =
  | "tagType"
  | "dataAccess"
  | "dataType"
  | "rawMin"
  | "rawMax"
  | "scaledMin"
  | "scaledMax"
  | "decimalPlaces"
  | "scanRate"
  | "deadband";

/** Input items in the order of `texts.tagItems`. */
const inputItems: (TextItem | NumberItem)[] = [
  "name",
  "description",
  "tagType",
  "dataAccess",
  "dataType",
  "address",
  "engineeringUnit",
  "rawMin",
  "rawMax",
  "scaledMin",
  "scaledMax",
  "decimalPlaces",
  "scanRate",
  "deadband",
];
const textItems: ReadonlySet<string> = new Set<TextItem>(["name", "description", "address", "engineeringUnit"]);

// SDS-UI-114 — Names offered by the Dropdown of each enum item
const enumNames: Partial<Record<NumberItem, Readonly<Record<number, string>>>> = {
  tagType: tagTypeNames,
  dataAccess: dataAccessNames,
  dataType: dataTypeNames,
};

/** Input state of the tag form: entered texts, the chosen device ("" for no device), and the enabled flag. */
type TagFormValues = Record<TextItem | NumberItem, string> & { deviceId: string; isEnabled: boolean };

/** Tag body as sent: an empty or unreadable number is sent as null for the interface to report. */
type TagBody = Omit<TagInput, NumberItem> & Record<NumberItem, number | null>;

const emptyValues: TagFormValues = {
  deviceId: "",
  name: "",
  description: "",
  tagType: "",
  dataAccess: "",
  dataType: "",
  isEnabled: false,
  address: "",
  engineeringUnit: "",
  rawMin: "",
  rawMax: "",
  scaledMin: "",
  scaledMax: "",
  decimalPlaces: "",
  scanRate: "",
  deadband: "",
};

// SDS-UI-35 — Fill every input from the stored tag
function toValues(tag: TagDto): TagFormValues {
  // SDS-UI-125 — A stored deviceId of null selects "No device"
  const values = { ...emptyValues, deviceId: tag.deviceId ?? "", isEnabled: tag.isEnabled };
  for (const item of inputItems) {
    const value = tag[item];
    values[item] = value === null ? "" : String(value);
  }
  return values;
}

// SDS-UI-157 — Device, name, address, and data type from TagPrefill
function prefilledValues(prefill: TagPrefill): TagFormValues {
  const dataType = prefill.dataType === undefined ? "" : String(prefill.dataType);
  return { ...emptyValues, deviceId: prefill.deviceId, name: prefill.name, address: prefill.address, dataType };
}

// SDS-UI-120 — Empty or unreadable numbers are sent as null
function toBody(values: TagFormValues): TagBody {
  // SDS-UI-124 — "No device" is sent as deviceId null
  const deviceId = values.deviceId === "" ? null : values.deviceId;
  const body = { deviceId, isEnabled: values.isEnabled } as Record<string, unknown>;
  for (const item of inputItems) {
    const text = values[item];
    body[item] = textItems.has(item) ? text : text === "" ? null : Number(text);
  }
  return body as TagBody;
}

/** Form to create a tag, or to edit a stored tag when the route has a tagId. */
// SDS-UI-133, SDS-UI-35 — Tag form for new and edit routes
export function TagForm() {
  const styles = useStyles();
  const { tagId } = useParams();
  const navigate = useNavigate();
  const prefill = (useLocation().state as TagPrefill | null) ?? undefined;
  const { unreachable, report } = useResultFeedback();
  const [devices, setDevices] = useState<DeviceDto[]>([]);
  const [loaded, setLoaded] = useState<TagDto | undefined>(undefined);
  // SDS-UI-157 — Fill the new tag form from the TagPrefill router state
  const [values, setValues] = useState<TagFormValues>(() =>
    tagId === undefined && prefill !== undefined ? prefilledValues(prefill) : emptyValues,
  );
  const [errors, setErrors] = useState<Record<string, string[]> | undefined>(undefined);
  const [invalid, setInvalid] = useState(false);
  const [deviceNotFound, setDeviceNotFound] = useState(false);
  const [tagNotFound, setTagNotFound] = useState(false);

  // SDS-UI-133, SDS-UI-129 — Load GET /api/devices for the device selector
  const { result: devicesResult } = useApiLoad(getDevices, []);
  useEffect(() => {
    if (devicesResult === undefined) {
      return;
    }
    report(devicesResult);
    if (devicesResult.kind === "ok") {
      setDevices(devicesResult.value);
    }
  }, [devicesResult, report]);

  // SDS-UI-35, SDS-UI-130 — Load GET /api/tags/{tagId} on the edit route
  const { result: tagResult } = useApiLoad(() => (tagId === undefined ? undefined : getTag(tagId)), [tagId]);
  useEffect(() => {
    if (tagResult === undefined) {
      return;
    }
    report(tagResult);
    // SDS-UI-116 — Tag-not-found text on a notFound load
    setTagNotFound(tagResult.kind === "notFound");
    if (tagResult.kind === "ok") {
      setLoaded(tagResult.value);
      setValues(toValues(tagResult.value));
    }
  }, [tagResult, report]);

  // SDS-UI-44, SDS-UI-45 — Show only the result, keep the entered values
  const showResult = (result: ApiResult<TagDto>) => {
    report(result);
    setErrors(result.kind === "configurationErrors" ? result.errors : undefined);
    // SDS-UI-43 — Request-invalid text on an invalid result
    setInvalid(result.kind === "invalid");
    // SDS-UI-37 — Device-not-found text on a notFound create result
    setDeviceNotFound(tagId === undefined && result.kind === "notFound");
    // SDS-UI-116 — Tag-not-found text on a notFound update result
    setTagNotFound(tagId !== undefined && result.kind === "notFound");
    if (result.kind === "ok") {
      // SDS-UI-34, SDS-UI-36 — Show the returned TagDto in TagDetailPage
      const state: TagState = { tag: result.value };
      navigate(`/tags/${result.value.id}`, { state });
    }
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (tagId === undefined) {
      const { deviceId, ...body } = toBody(values);
      const input = body as Omit<TagInput, "deviceId">;
      // SDS-UI-34, SDS-UI-123 — POST to the device, or without device
      showResult(deviceId === null ? await createTagWithoutDevice(input) : await createTag(deviceId, input));
    } else if (loaded !== undefined) {
      // SDS-UI-36 — PUT every item of the loaded TagDto with deviceId
      const { id: _id, ...stored } = loaded;
      showResult(await updateTag(tagId, { ...stored, ...toBody(values) } as TagInput));
    }
  };

  const setItem = <K extends keyof TagFormValues>(item: K, value: TagFormValues[K]) =>
    setValues((current) => ({ ...current, [item]: value }));

  const deviceName =
    values.deviceId === "" ? texts.noDevice : (devices.find((device) => device.id === values.deviceId)?.name ?? "");

  return (
    <PageStack>
      {
        // SDS-UI-117 — Form title, no header actions
        <PageHeader title={tagId === undefined ? texts.tagNew : texts.tagEdit} />
      }
      <UnreachableBanner show={unreachable} />
      {deviceNotFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.deviceNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {tagNotFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.tagNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {invalid && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.requestInvalid}</MessageBarBody>
        </MessageBar>
      )}
      <ErrorSummary errors={errors} />
      {(tagId === undefined || loaded !== undefined) && (
        // SDS-UI-45 — No own validation, the browser's is switched off
        <form className={styles.form} noValidate onSubmit={(event) => void save(event)}>
          {
            // SDS-UI-133, SDS-UI-35 — Device selector Dropdown, set to the stored device
            <FieldError name="deviceId" label={texts.tagItems.deviceId} errors={errors}>
              <Dropdown
                value={deviceName}
                selectedOptions={[values.deviceId]}
                onOptionSelect={(_, data) => setItem("deviceId", data.optionValue ?? "")}
              >
                {
                  // SDS-UI-125 — "No device" as first option
                  <Option value="">{texts.noDevice}</Option>
                }
                {devices.map((device) => (
                  <Option key={device.id} value={device.id}>
                    {device.name}
                  </Option>
                ))}
              </Dropdown>
            </FieldError>
          }
          {inputItems.map((item) => {
            const names = enumNames[item as NumberItem];
            return names === undefined ? (
              <FieldError
                key={item}
                name={item}
                label={texts.tagItems[item]}
                errors={errors}
                // SDS-UI-160 — Browse path syntax help on the address field
                info={item === "address" ? texts.tagAddressHelp : undefined}
              >
                {textItems.has(item) ? (
                  // SDS-UI-133 — Input for every text item
                  <Input value={values[item]} onChange={(_, data) => setItem(item, data.value)} />
                ) : (
                  // SDS-UI-134 — Number input for the number items
                  <Input type="number" value={values[item]} onChange={(_, data) => setItem(item, data.value)} />
                )}
              </FieldError>
            ) : (
              // SDS-UI-114 — Dropdown of enum names, sends the number
              <FieldError key={item} name={item} label={texts.tagItems[item]} errors={errors}>
                <Dropdown
                  value={values[item] === "" ? "" : (names[Number(values[item])] ?? values[item])}
                  selectedOptions={values[item] === "" ? [] : [values[item]]}
                  onOptionSelect={(_, data) => setItem(item, data.optionValue ?? "")}
                >
                  {Object.entries(names).map(([value, name]) => (
                    <Option key={value} value={value}>
                      {name}
                    </Option>
                  ))}
                </Dropdown>
              </FieldError>
            );
          })}
          {
            // SDS-UI-133 — Switch for isEnabled
            <FieldError name="isEnabled" label={texts.tagItems.isEnabled} errors={errors}>
              <Switch checked={values.isEnabled} onChange={(_, data) => setItem("isEnabled", data.checked)} />
            </FieldError>
          }
          {
            // SDS-UI-119 — Save primary and Cancel at the form bottom
            <div className={styles.buttons}>
              <Button appearance="primary" type="submit">
                {texts.save}
              </Button>
              {
                // SDS-UI-109 — Cancel goes to the previous screen without a request
                <Button onClick={() => void navigate(-1)}>{texts.cancel}</Button>
              }
            </div>
          }
        </form>
      )}
    </PageStack>
  );
}
