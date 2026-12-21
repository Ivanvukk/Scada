import {
  Button,
  Dropdown,
  Input,
  makeStyles,
  MessageBar,
  MessageBarBody,
  Option,
  Switch,
  Text,
  Textarea,
  tokens,
} from "@fluentui/react-components";
import { useEffect, useState, type FormEvent } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import type { ApiResult } from "../api/apiResult";
import { defaultSettings, defaultSettingsText } from "../api/defaultSettings";
import { createDevice, getDevice, updateDevice, type DeviceInput } from "../api/devicesApi";
import { deviceAuthenticationNames, deviceTypeNames } from "../api/enums";
import type { DeviceDto } from "../api/types";
import { useApiLoad } from "../api/useApiLoad";
import { ErrorSummary } from "../errors/ErrorSummary";
import { FieldError } from "../errors/FieldError";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { PageHeader, PageStack } from "../PageHeader";
import { texts } from "../texts";
import type { DeviceState } from "./DeviceDetailPage";
import { DeviceTypePicker } from "./DeviceTypePicker";
import { OpcUaSettingsForm, type SettingsObject } from "./OpcUaSettingsForm";

const useStyles = makeStyles({
  // SDS-UI-79 — One column of at most 640 px
  form: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalM,
    maxWidth: "640px",
  },
  // SDS-UI-77 — Type name and its button in one row
  deviceType: {
    display: "flex",
    alignItems: "center",
    gap: tokens.spacingHorizontalM,
  },
  // SDS-UI-84 — Monospace settings text
  settings: {
    fontFamily: tokens.fontFamilyMonospace,
  },
  // SDS-UI-95 — Settings controls in one column
  settingsForm: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalM,
  },
  // SDS-UI-85 — Buttons left-aligned in one row
  buttons: {
    display: "flex",
    justifyContent: "flex-start",
    gap: tokens.spacingHorizontalS,
  },
});

type NumberItem = "deviceType" | "authentication";
type TextItem = "name" | "description" | "reconnectPeriod" | "credentialId" | "settings";

/** Input state of the device form: entered texts, chosen enum numbers, and the enabled flag. */
type DeviceFormValues = Record<TextItem, string> & Record<NumberItem, number | null> & { isEnabled: boolean };

/** Device body as sent: an empty number is sent as null for the interface to report. */
type DeviceBody = Omit<DeviceInput, NumberItem | "reconnectPeriod"> &
  Record<NumberItem | "reconnectPeriod", number | null>;

const emptyValues: DeviceFormValues = {
  name: "",
  description: "",
  deviceType: null,
  isEnabled: false,
  reconnectPeriod: "",
  authentication: null,
  credentialId: "",
  settings: "",
};

// SDS-UI-78 — DeviceType number of the type query, or null
function chosenType(query: string | null): number | null {
  const deviceType = Number(query);
  return query !== null && query !== "" && Number.isInteger(deviceType) && deviceType in deviceTypeNames
    ? deviceType
    : null;
}

// SDS-UI-21 — Fill every control from the stored device
function toValues(device: DeviceDto): DeviceFormValues {
  return {
    name: device.name,
    description: device.description,
    deviceType: device.deviceType,
    isEnabled: device.isEnabled,
    reconnectPeriod: String(device.reconnectPeriod),
    authentication: device.authentication,
    credentialId: device.credentialId ?? "",
    settings: device.settings,
  };
}

/** DeviceType number of OpcUa, the type with a settings form. */
export const opcUa = 1;

// SDS-UI-101 — Settings text as JSON object, else null
export function parseObject(text: string | undefined): SettingsObject | null {
  try {
    const parsed: unknown = JSON.parse(text ?? "");
    return typeof parsed === "object" && parsed !== null && !Array.isArray(parsed) ? (parsed as SettingsObject) : null;
  } catch {
    return null;
  }
}

function toBody(values: DeviceFormValues): DeviceBody {
  return {
    name: values.name,
    description: values.description,
    deviceType: values.deviceType,
    isEnabled: values.isEnabled,
    reconnectPeriod: values.reconnectPeriod === "" ? null : Number(values.reconnectPeriod),
    authentication: values.authentication,
    credentialId: values.credentialId === "" ? null : values.credentialId,
    settings: values.settings,
  };
}

/** Form to create a device, or to edit a stored device when the route has a deviceId. */
// SDS-UI-19, SDS-UI-21 — Device form for new and edit routes
export function DeviceForm() {
  const styles = useStyles();
  const { deviceId } = useParams();
  const [query] = useSearchParams();
  const navigate = useNavigate();
  const { unreachable, report } = useResultFeedback();
  const [loaded, setLoaded] = useState<DeviceDto | undefined>(undefined);
  const [values, setValues] = useState<DeviceFormValues>(() => {
    if (deviceId !== undefined) {
      return emptyValues;
    }
    const deviceType = chosenType(query.get("type"));
    // SDS-UI-94, SDS-UI-98 — New device starts with defaults of the query type
    return { ...emptyValues, deviceType, settings: deviceType === null ? "" : defaultSettingsText(deviceType) };
  });
  const [settingsEdited, setSettingsEdited] = useState(false);
  const [settingsTyped, setSettingsTyped] = useState(false);
  const [errors, setErrors] = useState<Record<string, string[]> | undefined>(undefined);
  const [invalid, setInvalid] = useState(false);
  const [notFound, setNotFound] = useState(false);
  const [picking, setPicking] = useState(false);

  // SDS-UI-21, SDS-UI-130 — Load GET /api/devices/{deviceId} on the edit route
  const { result: deviceResult } = useApiLoad(
    () => (deviceId === undefined ? undefined : getDevice(deviceId)),
    [deviceId],
  );
  useEffect(() => {
    if (deviceResult === undefined) {
      return;
    }
    report(deviceResult);
    if (deviceResult.kind === "ok") {
      setLoaded(deviceResult.value);
      setValues(toValues(deviceResult.value));
    }
    setNotFound(deviceResult.kind === "notFound");
  }, [deviceResult, report]);

  // SDS-UI-44, SDS-UI-45 — Show only the result, keep the entered values
  const showResult = (result: ApiResult<DeviceDto>) => {
    report(result);
    setErrors(result.kind === "configurationErrors" ? result.errors : undefined);
    // SDS-UI-43 — Request-invalid text on an invalid result
    setInvalid(result.kind === "invalid");
    setNotFound(result.kind === "notFound");
    if (result.kind === "ok") {
      // SDS-UI-20, SDS-UI-22 — Show the returned DeviceDto in DeviceDetailPage
      const state: DeviceState = { device: result.value };
      navigate(`/devices/${result.value.id}`, { state });
    }
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (deviceId === undefined) {
      // SDS-UI-20 — POST the new device
      showResult(await createDevice(toBody(values) as DeviceInput));
    } else if (loaded !== undefined) {
      // SDS-UI-22, SDS-UI-23 — PUT every item of the loaded DeviceDto
      const { id: _id, ...stored } = loaded;
      showResult(await updateDevice(deviceId, { ...stored, ...toBody(values) } as DeviceInput));
    }
  };

  const setItem = <K extends keyof DeviceFormValues>(item: K, value: DeviceFormValues[K]) =>
    setValues((current) => ({ ...current, [item]: value }));

  // SDS-UI-79 — Input for a text item
  const input = (item: "name" | "description" | "credentialId") => (
    <FieldError name={item} label={texts.deviceItems[item]} errors={errors}>
      <Input value={values[item]} onChange={(_, data) => setItem(item, data.value)} />
    </FieldError>
  );

  // SDS-UI-95, SDS-UI-101 — Form for OpcUa settings that read as an object
  const settingsObject = values.deviceType === opcUa && !settingsTyped ? parseObject(values.settings) : null;

  const typeName =
    values.deviceType === null ? texts.noDeviceTypeChosen : (deviceTypeNames[values.deviceType] ?? String(values.deviceType));
  const authenticationName =
    values.authentication === null
      ? ""
      : (deviceAuthenticationNames[values.authentication] ?? String(values.authentication));

  return (
    <PageStack>
      {
        // SDS-UI-70 — Form title, no header actions
        <PageHeader title={deviceId === undefined ? texts.deviceNew : texts.deviceEdit} />
      }
      <UnreachableBanner show={unreachable} />
      {notFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.deviceNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {invalid && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.requestInvalid}</MessageBarBody>
        </MessageBar>
      )}
      <ErrorSummary errors={errors} />
      {(deviceId === undefined || loaded !== undefined) && (
        // SDS-UI-45 — No own validation, the browser's is switched off
        <form className={styles.form} noValidate onSubmit={(event) => void save(event)}>
          {input("name")}
          {input("description")}
          {
            // SDS-UI-77, SDS-UI-78 — Chosen type as text with Change or Choose
            <FieldError name="deviceType" label={texts.deviceItems.deviceType} errors={errors}>
              {(fieldProps) => (
                <div role="group" {...fieldProps} className={styles.deviceType}>
                  <Text>{typeName}</Text>
                  <Button onClick={() => setPicking(true)}>
                    {values.deviceType === null ? texts.choose : texts.change}
                  </Button>
                </div>
              )}
            </FieldError>
          }
          {
            // SDS-UI-80 — Switch for isEnabled
            <FieldError name="isEnabled" label={texts.deviceItems.isEnabled} errors={errors}>
              <Switch checked={values.isEnabled} onChange={(_, data) => setItem("isEnabled", data.checked)} />
            </FieldError>
          }
          {
            // SDS-UI-81 — Number input for the reconnect period
            <FieldError name="reconnectPeriod" label={texts.deviceItems.reconnectPeriod} errors={errors}>
              <Input
                type="number"
                value={values.reconnectPeriod}
                onChange={(_, data) => setItem("reconnectPeriod", data.value)}
              />
            </FieldError>
          }
          {
            // SDS-UI-82 — Dropdown of authentication names, sends the number
            <FieldError name="authentication" label={texts.deviceItems.authentication} errors={errors}>
              <Dropdown
                value={authenticationName}
                selectedOptions={values.authentication === null ? [] : [String(values.authentication)]}
                onOptionSelect={(_, data) =>
                  setItem("authentication", data.optionValue === undefined ? null : Number(data.optionValue))
                }
              >
                {Object.entries(deviceAuthenticationNames).map(([value, name]) => (
                  <Option key={value} value={value}>
                    {name}
                  </Option>
                ))}
              </Dropdown>
            </FieldError>
          }
          {input("credentialId")}
          {settingsObject !== null ? (
            // SDS-UI-95 — OpcUaSettingsForm in place of the Textarea
            <FieldError name="settings" label={texts.deviceItems.settings} errors={errors}>
              {(fieldProps) => (
                <div role="group" {...fieldProps} className={styles.settingsForm}>
                  <OpcUaSettingsForm
                    value={settingsObject}
                    stored={loaded === undefined ? undefined : (parseObject(loaded.settings) ?? undefined)}
                    defaults={defaultSettings[opcUa] as SettingsObject}
                    onChange={(next) => {
                      setSettingsEdited(true);
                      // SDS-UI-102 — Settings as JSON indented by 2 spaces
                      setItem("settings", JSON.stringify(next, null, 2));
                    }}
                  />
                </div>
              )}
            </FieldError>
          ) : (
            // SDS-UI-84, SDS-UI-101 — Settings textarea, 8 rows, vertical resize
            <FieldError name="settings" label={texts.deviceItems.settings} errors={errors}>
              <Textarea
                rows={8}
                resize="vertical"
                textarea={{ className: styles.settings }}
                value={values.settings}
                onChange={(_, data) => {
                  setSettingsEdited(true);
                  // SDS-UI-101 — Keep the Textarea while its text is typed
                  setSettingsTyped(values.deviceType === opcUa);
                  setItem("settings", data.value);
                }}
              />
            </FieldError>
          )}
          {
            // SDS-UI-85 — Save and Cancel at the bottom
            <div className={styles.buttons}>
              <Button appearance="primary" type="submit">
                {texts.save}
              </Button>
              {
                // SDS-UI-86 — Cancel returns without a request
                <Button onClick={() => navigate(deviceId === undefined ? "/devices" : `/devices/${deviceId}`)}>
                  {texts.cancel}
                </Button>
              }
            </div>
          }
        </form>
      )}
      <DeviceTypePicker
        open={picking}
        onChoose={(deviceType) => {
          setPicking(false);
          setItem("deviceType", deviceType);
          // SDS-UI-94, SDS-UI-98 — Replace defaults on a new device until edited
          if (deviceId === undefined && !settingsEdited) {
            setItem("settings", defaultSettingsText(deviceType));
          }
        }}
        onCancel={() => setPicking(false)}
      />
    </PageStack>
  );
}
