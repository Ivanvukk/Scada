import { Button, MessageBar, MessageBarBody, makeStyles, Text, tokens } from "@fluentui/react-components";
import { useEffect, useState } from "react";
import { useLocation, useNavigate, useParams } from "react-router";
import { getDevices } from "../api/devicesApi";
import { dataAccessNames, dataTypeNames, tagTypeNames } from "../api/enums";
import { getTag } from "../api/tagsApi";
import type { DeviceDto, TagDto } from "../api/types";
import { useApiLoad } from "../api/useApiLoad";
import { UnreachableBanner } from "../errors/UnreachableBanner";
import { useResultFeedback } from "../errors/useResultFeedback";
import { PageHeader, PageStack } from "../PageHeader";
import { texts } from "../texts";

/** Router state that carries the tag returned by a save. */
export interface TagState {
  tag?: TagDto;
}

const useStyles = makeStyles({
  // SDS-UI-108 — Grid of SDS-UI-89: label and value columns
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

/** Shown text of one tag item. */
function shownValue(tag: TagDto, item: keyof typeof texts.tagItems, devices: DeviceDto[] | undefined): string {
  switch (item) {
    // SDS-UI-107 — Device name, or "device deleted"
    case "deviceId":
      // SDS-UI-121 — "no device" without a device lookup
      if (tag.deviceId === null) {
        return texts.noDevice;
      }
      return devices === undefined
        ? ""
        : (devices.find((device) => device.id === tag.deviceId)?.name ?? texts.deviceDeleted);
    // SDS-UI-106 — Enum items by name, enabled as Yes or No
    case "tagType":
      return tagTypeNames[tag.tagType] ?? String(tag.tagType);
    case "dataAccess":
      return dataAccessNames[tag.dataAccess] ?? String(tag.dataAccess);
    case "dataType":
      return dataTypeNames[tag.dataType] ?? String(tag.dataType);
    case "isEnabled":
      return tag.isEnabled ? texts.yes : texts.no;
    default: {
      const value = tag[item];
      return value === null ? "" : String(value);
    }
  }
}

/** All items of one tag. */
// SDS-UI-32 — Tag items, or not-found text
export function TagDetailPage() {
  const { tagId = "" } = useParams();
  const navigate = useNavigate();
  const saved = (useLocation().state as TagState | null)?.tag;
  const styles = useStyles();
  const { unreachable, report } = useResultFeedback();
  const [tag, setTag] = useState<TagDto | undefined>(undefined);
  const [devices, setDevices] = useState<DeviceDto[] | undefined>(undefined);
  const [notFound, setNotFound] = useState(false);

  // SDS-UI-107 — Load GET /api/devices for the device name
  useEffect(() => {
    void getDevices().then((result) => {
      report(result);
      if (result.kind === "ok") {
        setDevices(result.value);
      }
    });
  }, [report]);

  // SDS-UI-32, SDS-UI-130 — Load GET /api/tags/{tagId}, unless the save returned it
  const { result: tagResult } = useApiLoad(() => (saved?.id === tagId ? undefined : getTag(tagId)), [tagId, saved]);

  useEffect(() => {
    // SDS-UI-34, SDS-UI-36 — Show the TagDto that the save returned
    if (saved?.id === tagId) {
      setTag(saved);
    }
  }, [tagId, saved]);

  useEffect(() => {
    if (tagResult === undefined) {
      return;
    }
    report(tagResult);
    if (tagResult.kind === "ok") {
      setTag(tagResult.value);
    }
    setNotFound(tagResult.kind === "notFound");
  }, [tagResult, report]);

  const items = Object.keys(texts.tagItems) as (keyof typeof texts.tagItems)[];
  return (
    <PageStack>
      {
        // SDS-UI-104 — Tag name as title, Edit and Back actions
        <PageHeader
          title={tag?.name ?? texts.tagDetails}
          actions={
            <>
              {tag !== undefined && (
                <Button appearance="primary" onClick={() => navigate(`/tags/${tag.id}/edit`)}>
                  {texts.edit}
                </Button>
              )}
              <Button onClick={() => navigate("/tags")}>{texts.backToTags}</Button>
            </>
          }
        />
      }
      <UnreachableBanner show={unreachable} />
      {notFound && (
        <MessageBar intent="error">
          <MessageBarBody>{texts.tagNotFound}</MessageBarBody>
        </MessageBar>
      )}
      {tag !== undefined && (
        // SDS-UI-32, SDS-UI-108 — Every tag item as label and value
        <dl className={styles.grid}>
          {items.map((item) => [
            <dt key={`${item}-label`}>
              <Text weight="semibold">{texts.tagItems[item]}</Text>
            </dt>,
            <dd key={`${item}-value`} className={styles.value}>
              <Text>{shownValue(tag, item, devices)}</Text>
            </dd>,
          ])}
        </dl>
      )}
    </PageStack>
  );
}
