import {
  Button,
  DataGrid,
  DataGridBody,
  DataGridCell,
  DataGridHeader,
  DataGridHeaderCell,
  DataGridRow,
  Dropdown,
  Link,
  MessageBar,
  MessageBarBody,
  Option,
  Tab,
  TabList,
  Text,
  Tree,
  TreeItem,
  TreeItemLayout,
  createTableColumn,
  type TableColumnDefinition,
} from "@fluentui/react-components";
import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router";
import { getDevices } from "../api/devicesApi";
import { deleteTag, getDeviceTags, getTags } from "../api/tagsApi";
import type { DeviceDto, TagDto } from "../api/types";
import { useApiLoad } from "../api/useApiLoad";
import { ConfirmDialog } from "../ConfirmDialog";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { compareOrdinal } from "../ordinal";
import { PageHeader, PageStack } from "../PageHeader";
import { lastPage, pageOf, Pager } from "../Pager";
import { texts } from "../texts";
import { tagTreeOf, type TagTreeNode } from "./tagTree";

/** Selector values of "All devices" and "No device", which no device ID can equal. */
const allDevicesOption = "";
const noDeviceOption = "none";

/** Values of the List and Tree tabs. */
type TagView = "list" | "tree";

/** Opens a tag by its id, as the list and the tree do. */
type OpenTag = (tagId: string) => void;

/** Child items of one level of the tag tree. */
// SDS-UI-169, SDS-UI-170 — Tag tree level with branches and tag leaves
function TagTreeItems({ nodes, openTag }: { nodes: TagTreeNode[]; openTag: OpenTag }) {
  return nodes.map((node) =>
    node.kind === "branch" ? (
      <TreeItem key={node.key} value={node.key} itemType="branch">
        <TreeItemLayout>{node.name}</TreeItemLayout>
        <Tree>
          <TagTreeItems nodes={node.children} openTag={openTag} />
        </Tree>
      </TreeItem>
    ) : (
      <TreeItem key={node.key} value={node.key} itemType="leaf">
        <TreeItemLayout>
          {
            // SDS-UI-170 — Last name segment links to /tags/{tagId}
            <Link
              href={`/tags/${node.tag.id}`}
              onClick={(event) => {
                event.preventDefault();
                openTag(node.tag.id);
              }}
            >
              {node.name}
            </Link>
          }
        </TreeItemLayout>
      </TreeItem>
    ),
  );
}

/** List of all stored tags, of the tags without device, or of the tags of one device. */
// SDS-UI-26 — Tag list in a Fluent DataGrid
export function TagListPage() {
  const navigate = useNavigate();
  const { unreachable, report } = useResultFeedback();
  const [tags, setTags] = useState<TagDto[] | undefined>(undefined);
  const [devices, setDevices] = useState<DeviceDto[]>([]);
  const [selectedDeviceId, setSelectedDeviceId] = useState(allDevicesOption);
  const [page, setPage] = useState(0);
  // SDS-UI-166 — List selected when the page opens
  const [view, setView] = useState<TagView>("list");
  const [toDelete, setToDelete] = useState<TagDto | undefined>(undefined);
  const [tagNotFound, setTagNotFound] = useState(false);

  // SDS-UI-27, SDS-UI-129 — Load GET /api/devices for the device names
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

  // SDS-UI-26, SDS-UI-132, SDS-UI-128 — Load GET /api/tags or the tags of the selected device
  const { result: tagsResult, reload } = useApiLoad(() => {
    if (selectedDeviceId === allDevicesOption) {
      return getTags();
    }
    if (selectedDeviceId === noDeviceOption) {
      // SDS-UI-132 — "No device" keeps only the tags with deviceId null
      return getTags().then((result) =>
        result.kind === "ok" ? { ...result, value: result.value.filter((tag) => tag.deviceId === null) } : result,
      );
    }
    return getDeviceTags(selectedDeviceId);
  }, [selectedDeviceId]);
  useEffect(() => {
    if (tagsResult === undefined) {
      return;
    }
    report(tagsResult);
    if (tagsResult.kind === "ok") {
      // SDS-UI-29 — Sort by name in the browser, ordinal
      setTags([...tagsResult.value].sort((a, b) => compareOrdinal(a.name, b.name)));
    }
  }, [tagsResult, report]);

  // SDS-UI-38, SDS-UI-39 — DELETE after confirmation, reload or show not found
  const confirmDelete = async () => {
    if (toDelete === undefined) {
      return;
    }
    const tag = toDelete;
    setToDelete(undefined);
    setTagNotFound(false);
    const result = await deleteTag(tag.id);
    report(result);
    if (result.kind === "ok") {
      reload();
    } else if (result.kind === "notFound") {
      setTagNotFound(true);
    }
  };

  // SDS-UI-26, SDS-UI-27 — Name, device name, and enabled flag columns
  const columns = useMemo<TableColumnDefinition<TagDto>[]>(() => {
    const deviceNames = new Map(devices.map((device) => [device.id, device.name]));
    return [
      createTableColumn<TagDto>({
        columnId: "name",
        renderHeaderCell: () => texts.tagItems.name,
        renderCell: (tag) => (
          // SDS-UI-32 — Open the tag from the list
          <Link
            href={`/tags/${tag.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/tags/${tag.id}`);
            }}
          >
            {tag.name}
          </Link>
        ),
      }),
      createTableColumn<TagDto>({
        columnId: "device",
        renderHeaderCell: () => texts.tagDevice,
        renderCell: (tag) =>
          // SDS-UI-122 — "No device" for a tag without device
          tag.deviceId === null
            ? texts.noDevice
            : // SDS-UI-27 — Device name, or "Device deleted"
              (deviceNames.get(tag.deviceId) ?? texts.deviceDeleted),
      }),
      createTableColumn<TagDto>({
        columnId: "isEnabled",
        renderHeaderCell: () => texts.tagItems.isEnabled,
        // SDS-UI-105 — Enabled flag as Yes or No
        renderCell: (tag) => (tag.isEnabled ? texts.yes : texts.no),
      }),
      createTableColumn<TagDto>({
        columnId: "actions",
        renderHeaderCell: () => texts.actions,
        renderCell: (tag) => <Button onClick={() => setToDelete(tag)}>{texts.delete}</Button>,
      }),
    ];
  }, [devices, navigate]);

  const shownPage = Math.min(page, lastPage(tags?.length ?? 0));
  const selectedName =
    selectedDeviceId === allDevicesOption
      ? texts.allDevices
      : selectedDeviceId === noDeviceOption
        ? texts.noDevice
        : (devices.find((device) => device.id === selectedDeviceId)?.name ?? "");

  return (
    <PageStack>
      {
        // SDS-UI-103 — Title Tags, primary action New tag
        <PageHeader
          title={texts.tagList}
          actions={
            <Button appearance="primary" onClick={() => navigate("/tags/new")}>
              {texts.tagNew}
            </Button>
          }
        />
      }
      <UnreachableBanner show={unreachable} />
      {tagNotFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.tagNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {
        // SDS-UI-131 — Device selector: "All devices", "No device", then devices
        <Dropdown
          aria-label={texts.tagDevice}
          value={selectedName}
          selectedOptions={[selectedDeviceId]}
          onOptionSelect={(_, data) => {
            setSelectedDeviceId(data.optionValue ?? allDevicesOption);
            setPage(0);
          }}
        >
          <Option value={allDevicesOption}>{texts.allDevices}</Option>
          <Option value={noDeviceOption}>{texts.noDevice}</Option>
          {devices.map((device) => (
            <Option key={device.id} value={device.id}>
              {device.name}
            </Option>
          ))}
        </Dropdown>
      }
      {
        // SDS-UI-166 — List and Tree tabs
        <TabList selectedValue={view} onTabSelect={(_, data) => setView(data.value as TagView)}>
          <Tab value="list">{texts.listView}</Tab>
          <Tab value="tree">{texts.treeView}</Tab>
        </TabList>
      }
      {
        // SDS-UI-31 — Empty list text
        tags?.length === 0 && <Text as="p">{texts.noTagStored}</Text>
      }
      {
        // SDS-UI-169 — Every loaded tag in a Fluent Tree, no paging
        view === "tree" && tags !== undefined && tags.length > 0 && (
          <Tree aria-label={texts.treeView}>
            <TagTreeItems nodes={tagTreeOf(tags)} openTag={(tagId) => navigate(`/tags/${tagId}`)} />
          </Tree>
        )
      }
      {view === "list" && tags !== undefined && tags.length > 0 && (
        <>
          <DataGrid items={pageOf(tags, shownPage)} columns={columns} getRowId={(tag: TagDto) => tag.id}>
            <DataGridHeader>
              <DataGridRow>
                {({ renderHeaderCell }) => <DataGridHeaderCell>{renderHeaderCell()}</DataGridHeaderCell>}
              </DataGridRow>
            </DataGridHeader>
            <DataGridBody<TagDto>>
              {({ item, rowId }) => (
                <DataGridRow<TagDto> key={rowId}>
                  {({ renderCell }) => <DataGridCell>{renderCell(item)}</DataGridCell>}
                </DataGridRow>
              )}
            </DataGridBody>
          </DataGrid>
          {
            // SDS-UI-30 — Previous and next page
            <Pager page={shownPage} count={tags.length} onPage={setPage} />
          }
        </>
      )}
      {
        // SDS-UI-38 — Confirmation that names the tag
        <ConfirmDialog
          open={toDelete !== undefined}
          title={texts.deleteTagTitle}
          question={texts.deleteTagQuestion(toDelete?.name ?? "")}
          onConfirm={() => void confirmDelete()}
          onCancel={() => setToDelete(undefined)}
        />
      }
    </PageStack>
  );
}
