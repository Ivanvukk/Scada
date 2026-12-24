import {
  Button,
  DataGrid,
  DataGridBody,
  DataGridCell,
  DataGridHeader,
  DataGridHeaderCell,
  DataGridRow,
  Link,
  MessageBar,
  MessageBarBody,
  Text,
  createTableColumn,
  type TableColumnDefinition,
} from "@fluentui/react-components";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router";
import { deleteDevice, getDevices } from "../api/devicesApi";
import { deviceTypeNames } from "../api/enums";
import type { DeviceDto } from "../api/types";
import { ConfirmDialog, PageHeader, PageStack, UnreachableBanner, useResultFeedback } from "@scada/ui-shared";
import { compareOrdinal } from "../ordinal";
import { lastPage, pageOf, Pager } from "../Pager";
import { texts } from "../texts";
import { DeviceTypePicker } from "./DeviceTypePicker";

/** List of all stored devices. */
// SDS-UI-14 — Device list in a Fluent DataGrid
export function DeviceListPage() {
  const navigate = useNavigate();
  const { unreachable, report } = useResultFeedback(texts.requestFailed);
  const [devices, setDevices] = useState<DeviceDto[] | undefined>(undefined);
  const [page, setPage] = useState(0);
  const [toDelete, setToDelete] = useState<DeviceDto | undefined>(undefined);
  const [deviceNotFound, setDeviceNotFound] = useState(false);
  const [picking, setPicking] = useState(false);

  // SDS-UI-14 — Load GET /api/devices
  const load = useCallback(async () => {
    const result = await getDevices();
    report(result);
    if (result.kind === "ok") {
      // SDS-UI-15 — Sort by name in the browser, ordinal
      setDevices([...result.value].sort((a, b) => compareOrdinal(a.name, b.name)));
    }
  }, [report]);

  useEffect(() => {
    void load();
  }, [load]);

  // SDS-UI-24, SDS-UI-25 — DELETE after confirmation, reload or show not found
  const confirmDelete = async () => {
    if (toDelete === undefined) {
      return;
    }
    const device = toDelete;
    setToDelete(undefined);
    setDeviceNotFound(false);
    const result = await deleteDevice(device.id);
    report(result);
    if (result.kind === "ok") {
      await load();
    } else if (result.kind === "notFound") {
      setDeviceNotFound(true);
    }
  };

  // SDS-UI-14 — Name, device type name, and enabled flag columns
  const columns = useMemo<TableColumnDefinition<DeviceDto>[]>(
    () => [
      createTableColumn<DeviceDto>({
        columnId: "name",
        renderHeaderCell: () => texts.deviceItems.name,
        renderCell: (device) => (
          // SDS-UI-18 — Open the device from the list
          <Link
            href={`/devices/${device.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/devices/${device.id}`);
            }}
          >
            {device.name}
          </Link>
        ),
      }),
      createTableColumn<DeviceDto>({
        columnId: "deviceType",
        renderHeaderCell: () => texts.deviceItems.deviceType,
        renderCell: (device) => deviceTypeNames[device.deviceType] ?? String(device.deviceType),
      }),
      createTableColumn<DeviceDto>({
        columnId: "isEnabled",
        renderHeaderCell: () => texts.deviceItems.isEnabled,
        // SDS-UI-87 — Enabled flag as Yes or No
        renderCell: (device) => (device.isEnabled ? texts.yes : texts.no),
      }),
      createTableColumn<DeviceDto>({
        columnId: "actions",
        renderHeaderCell: () => texts.actions,
        renderCell: (device) => <Button onClick={() => setToDelete(device)}>{texts.delete}</Button>,
      }),
    ],
    [navigate],
  );

  const shownPage = Math.min(page, lastPage(devices?.length ?? 0));

  return (
    <PageStack>
      {
        // SDS-UI-68, SDS-UI-76 — Devices title, New device opens the type picker
        <PageHeader
          title={texts.deviceList}
          actions={
            <Button appearance="primary" onClick={() => setPicking(true)}>
              {texts.deviceNew}
            </Button>
          }
        />
      }
      <UnreachableBanner show={unreachable} text={texts.configurationUnreachable} />
      {deviceNotFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.deviceNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {
        // SDS-UI-17 — Empty list text
        devices?.length === 0 && <Text as="p">{texts.noDeviceStored}</Text>
      }
      {devices !== undefined && devices.length > 0 && (
        <>
          <DataGrid items={pageOf(devices, shownPage)} columns={columns} getRowId={(device: DeviceDto) => device.id}>
            <DataGridHeader>
              <DataGridRow>
                {({ renderHeaderCell }) => <DataGridHeaderCell>{renderHeaderCell()}</DataGridHeaderCell>}
              </DataGridRow>
            </DataGridHeader>
            <DataGridBody<DeviceDto>>
              {({ item, rowId }) => (
                <DataGridRow<DeviceDto> key={rowId}>
                  {({ renderCell }) => <DataGridCell>{renderCell(item)}</DataGridCell>}
                </DataGridRow>
              )}
            </DataGridBody>
          </DataGrid>
          {
            // SDS-UI-16 — Previous and next page
            <Pager page={shownPage} count={devices.length} onPage={setPage} />
          }
        </>
      )}
      <ConfirmDialog
        open={toDelete !== undefined}
        title={texts.deleteDeviceTitle}
        question={texts.deleteDeviceQuestion(toDelete?.name ?? "")}
        confirmText={texts.delete}
        cancelText={texts.cancel}
        onConfirm={() => void confirmDelete()}
        onCancel={() => setToDelete(undefined)}
      />
      {
        // SDS-UI-76 — A choice opens the new device form, Cancel stays
        <DeviceTypePicker
          open={picking}
          onChoose={(deviceType) => {
            setPicking(false);
            navigate(`/devices/new?type=${deviceType}`);
          }}
          onCancel={() => setPicking(false)}
        />
      }
    </PageStack>
  );
}
