import { Button, MessageBar, MessageBarBody } from "@fluentui/react-components";
import { useEffect, useState } from "react";
import { useLocation, useNavigate, useParams } from "react-router";
import { getDevice } from "../api/devicesApi";
import { getMachineDescription } from "../api/machineDescriptionApi";
import type { DeviceDto } from "../api/types";
import { useApiLoad } from "../api/useApiLoad";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { PageHeader, PageStack } from "../PageHeader";
import { texts } from "../texts";
import { parseObject } from "./DeviceForm";
import { DeviceItems } from "./DeviceItems";
import { MachineDescriptionSection } from "./MachineDescriptionSection";

/** Router state that carries the device returned by a save. */
export interface DeviceState {
  device?: DeviceDto;
}

/** All items of one device. */
// SDS-UI-18 — Device items, or not-found text
export function DeviceDetailPage() {
  const { deviceId = "" } = useParams();
  const navigate = useNavigate();
  const saved = (useLocation().state as DeviceState | null)?.device;
  const { unreachable, report } = useResultFeedback();
  const [device, setDevice] = useState<DeviceDto | undefined>(undefined);
  const [notFound, setNotFound] = useState(false);

  // SDS-UI-18, SDS-UI-130 — Load GET /api/devices/{deviceId}, unless the save returned it
  const { result } = useApiLoad(() => (saved?.id === deviceId ? undefined : getDevice(deviceId)), [deviceId, saved]);

  // SDS-UI-142 — Machine description loads on open and on reload only
  const machineDescription = useApiLoad(() => getMachineDescription(deviceId), [deviceId]);

  useEffect(() => {
    const kind = machineDescription.result?.kind;
    // SDS-UI-46, SDS-UI-57 — Report only failures, so the device load banner stays
    if (kind === "unreachable" || kind === "serverError") {
      report(machineDescription.result!);
    }
  }, [machineDescription.result, report]);

  useEffect(() => {
    // SDS-UI-20, SDS-UI-22 — Show the DeviceDto that the save returned
    if (saved?.id === deviceId) {
      setDevice(saved);
    }
  }, [deviceId, saved]);

  useEffect(() => {
    if (result === undefined) {
      return;
    }
    report(result);
    if (result.kind === "ok") {
      setDevice(result.value);
    }
    setNotFound(result.kind === "notFound");
  }, [result, report]);

  return (
    <PageStack>
      {
        // SDS-UI-69 — Device name as title, Edit and Back actions
        <PageHeader
          title={device?.name ?? texts.deviceDetails}
          actions={
            <>
              {device !== undefined && (
                // SDS-UI-21 — Open the edit form of this device
                <Button appearance="primary" onClick={() => navigate(`/devices/${device.id}/edit`)}>
                  {texts.edit}
                </Button>
              )}
              <Button onClick={() => navigate("/devices")}>{texts.backToDevices}</Button>
            </>
          }
        />
      }
      <UnreachableBanner show={unreachable} />
      {notFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.deviceNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {device !== undefined && <DeviceItems device={device} />}
      {
        // SDS-UI-143, SDS-UI-158 — Section once the device is loaded, for its name prefix
        device !== undefined &&
          (machineDescription.result?.kind === "ok" || parseObject(device.settings)?.interfaceProfile === "Euromap77") && (
            <MachineDescriptionSection
              deviceId={deviceId}
              deviceName={device.name}
              result={machineDescription.result}
              reload={machineDescription.reload}
            />
          )
      }
    </PageStack>
  );
}
