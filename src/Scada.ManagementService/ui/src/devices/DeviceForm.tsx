import { Button, Checkbox, Input, MessageBar, MessageBarBody, Title1 } from "@fluentui/react-components";
import { useEffect, useState, type FormEvent } from "react";
import { useNavigate, useParams } from "react-router";
import type { ApiResult } from "../api/apiResult";
import { createDevice, getDevice, updateDevice, type DeviceInput } from "../api/devicesApi";
import type { DeviceDto } from "../api/types";
import { ErrorSummary } from "../errors/ErrorSummary";
import { FieldError } from "../errors/FieldError";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { texts } from "../texts";
import type { DeviceState } from "./DeviceDetailPage";

type NumberItem = "deviceType" | "reconnectPeriod" | "authentication";
type TextItem = "name" | "description" | "credentialId" | "settings";

/** Input state of the device form: every item as entered text, the enabled flag as checked. */
type DeviceFormValues = Record<NumberItem | TextItem, string> & { isEnabled: boolean };

/** Device body as sent: an empty number input is sent as null for the interface to report. */
type DeviceBody = Omit<DeviceInput, NumberItem> & Record<NumberItem, number | null>;

const numberItems: readonly NumberItem[] = ["deviceType", "reconnectPeriod", "authentication"];

const emptyValues: DeviceFormValues = {
  name: "",
  description: "",
  deviceType: "",
  isEnabled: false,
  reconnectPeriod: "",
  authentication: "",
  credentialId: "",
  settings: "",
};

// SDS-UI-21 — Fill every input from the stored device
function toValues(device: DeviceDto): DeviceFormValues {
  return {
    name: device.name,
    description: device.description,
    deviceType: String(device.deviceType),
    isEnabled: device.isEnabled,
    reconnectPeriod: String(device.reconnectPeriod),
    authentication: String(device.authentication),
    credentialId: device.credentialId ?? "",
    settings: device.settings,
  };
}

const numberOrNull = (text: string): number | null => (text === "" ? null : Number(text));

function toBody(values: DeviceFormValues): DeviceBody {
  return {
    name: values.name,
    description: values.description,
    deviceType: numberOrNull(values.deviceType),
    isEnabled: values.isEnabled,
    reconnectPeriod: numberOrNull(values.reconnectPeriod),
    authentication: numberOrNull(values.authentication),
    credentialId: values.credentialId === "" ? null : values.credentialId,
    settings: values.settings,
  };
}

/** Form to create a device, or to edit a stored device when the route has a deviceId. */
// SDS-UI-19, SDS-UI-21 — Device form for new and edit routes
export function DeviceForm() {
  const { deviceId } = useParams();
  const navigate = useNavigate();
  const { unreachable, report } = useResultFeedback();
  const [loaded, setLoaded] = useState<DeviceDto | undefined>(undefined);
  const [values, setValues] = useState<DeviceFormValues>(emptyValues);
  const [errors, setErrors] = useState<Record<string, string[]> | undefined>(undefined);
  const [invalid, setInvalid] = useState(false);
  const [notFound, setNotFound] = useState(false);

  // SDS-UI-21 — Load GET /api/devices/{deviceId} on the edit route
  useEffect(() => {
    if (deviceId === undefined) {
      return;
    }
    let active = true;
    void getDevice(deviceId).then((result) => {
      if (!active) {
        return;
      }
      report(result);
      if (result.kind === "ok") {
        setLoaded(result.value);
        setValues(toValues(result.value));
      }
      setNotFound(result.kind === "notFound");
    });
    return () => {
      active = false;
    };
  }, [deviceId, report]);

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

  const setItem = (item: NumberItem | TextItem, value: string) => setValues((current) => ({ ...current, [item]: value }));

  const input = (item: NumberItem | TextItem) => (
    <FieldError name={item} label={texts.deviceItems[item]} errors={errors}>
      <Input
        type={numberItems.includes(item as NumberItem) ? "number" : "text"}
        value={values[item]}
        onChange={(_, data) => setItem(item, data.value)}
      />
    </FieldError>
  );

  return (
    <>
      <Title1 as="h1">{deviceId === undefined ? texts.deviceNew : texts.deviceEdit}</Title1>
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
        <form noValidate onSubmit={(event) => void save(event)}>
          {input("name")}
          {input("description")}
          {input("deviceType")}
          {
            // SDS-UI-19 — Checkbox for isEnabled
            <FieldError name="isEnabled" label={texts.deviceItems.isEnabled} errors={errors}>
              <Checkbox
                checked={values.isEnabled}
                onChange={(_, data) => setValues((current) => ({ ...current, isEnabled: data.checked === true }))}
              />
            </FieldError>
          }
          {input("reconnectPeriod")}
          {input("authentication")}
          {input("credentialId")}
          {input("settings")}
          <Button appearance="primary" type="submit">
            {texts.save}
          </Button>
        </form>
      )}
    </>
  );
}
