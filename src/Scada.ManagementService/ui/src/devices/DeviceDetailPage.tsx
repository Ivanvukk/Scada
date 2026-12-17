import { Button, MessageBar, MessageBarBody } from "@fluentui/react-components";
import { useEffect, useState } from "react";
import { useLocation, useNavigate, useParams } from "react-router";
import { getDevice } from "../api/devicesApi";
import type { DeviceDto } from "../api/types";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { PageHeader, PageStack } from "../PageHeader";
import { texts } from "../texts";
import { DeviceItems } from "./DeviceItems";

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

  useEffect(() => {
    // SDS-UI-20, SDS-UI-22 — Show the DeviceDto that the save returned
    if (saved?.id === deviceId) {
      setDevice(saved);
      return;
    }
    let active = true;
    void getDevice(deviceId).then((result) => {
      if (!active) {
        return;
      }
      report(result);
      if (result.kind === "ok") {
        setDevice(result.value);
      }
      setNotFound(result.kind === "notFound");
    });
    return () => {
      active = false;
    };
  }, [deviceId, saved, report]);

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
    </PageStack>
  );
}
