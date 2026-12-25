import {
  Button,
  Combobox,
  createTableColumn,
  DataGrid,
  DataGridBody,
  DataGridCell,
  DataGridHeader,
  DataGridHeaderCell,
  DataGridRow,
  Field,
  MessageBar,
  MessageBarBody,
  Option,
  Text,
  type TableColumnDefinition,
} from "@fluentui/react-components";
import { formatLocalTime, PageStack, UnreachableBanner, useApiLoad, type ApiResult } from "@scada/ui-shared";
import { useEffect, useState } from "react";
import { getTags, getTagValues, type TagValueDto } from "../api/tagsApi";
import { texts } from "../texts";

// SDS-TWT-22 — localStorage key of the watch list
const storageKey = "scada.tagWatch";

// SDS-TWT-25 — At most 100 watched tag ids
const maxWatched = 100;

/** Latest ok getTagValues answer with the ids of its request. */
interface ValuesAnswer {
  ids: readonly string[];
  values: readonly TagValueDto[];
}

/** Failure state of the view. */
type Failure = "unreachable" | "serverError" | undefined;

// SDS-TWT-23 — Watch list from scada.tagWatch, empty when absent
function readWatchList(): string[] {
  const stored = localStorage.getItem(storageKey);
  return stored === null ? [] : (JSON.parse(stored) as string[]);
}

// SDS-TWT-32 — Compact JSON for objects and arrays, String otherwise
export function valueText(value: unknown): string {
  return typeof value === "object" && value !== null ? JSON.stringify(value) : String(value);
}

/** Watched tags with their current values. */
// SDS-TWT-27 — Watch list table with tag picker
export function TagWatchView() {
  const [watchList, setWatchList] = useState<string[]>(readWatchList);
  const [filter, setFilter] = useState("");
  const [full, setFull] = useState(false);
  const [answer, setAnswer] = useState<ValuesAnswer | undefined>(undefined);
  const [failure, setFailure] = useState<Failure>(undefined);

  // SDS-TWT-38 — One failure state, set by failures, cleared by ok
  const track = (result: ApiResult<unknown>) => {
    if (result.kind === "unreachable" || result.kind === "serverError") {
      setFailure(result.kind);
    } else if (result.kind === "ok") {
      setFailure(undefined);
    }
  };

  // SDS-TWT-24 — Configured tags loaded once on mount
  const tagsLoad = useApiLoad(getTags, []);
  const tags = tagsLoad.result?.kind === "ok" ? tagsLoad.result.value : undefined;

  useEffect(() => {
    if (tagsLoad.result !== undefined) {
      track(tagsLoad.result);
    }
  }, [tagsLoad.result]);

  // SDS-TWT-36, SDS-TWT-37 — Poll on mount and list change, then every 1000 ms
  useEffect(() => {
    if (watchList.length === 0) {
      return;
    }
    const poll = async () => {
      const ids = watchList;
      const result = await getTagValues(ids);
      track(result);
      if (result.kind === "ok") {
        setAnswer({ ids, values: result.value });
      }
    };
    void poll();
    const timer = setInterval(() => void poll(), 1000);
    return () => clearInterval(timer);
  }, [watchList]);

  // SDS-TWT-22, SDS-TWT-46 — Store each change, clear the full message
  const changeWatchList = (next: string[]) => {
    localStorage.setItem(storageKey, JSON.stringify(next));
    setWatchList(next);
    setFull(false);
  };

  const select = (tagId: string | undefined) => {
    // SDS-TWT-47 — Typed text cleared on each selection
    setFilter("");
    if (tagId === undefined || watchList.includes(tagId)) {
      return;
    }
    if (watchList.length >= maxWatched) {
      // SDS-TWT-46 — Refused 101st tag shows watchListFull
      setFull(true);
      return;
    }
    // SDS-TWT-25 — Append a new id below 100 ids
    changeWatchList([...watchList, tagId]);
  };

  // SDS-TWT-30, SDS-TWT-31 — Entry of the latest ok answer that requested the tag
  const entryOf = (tagId: string): TagValueDto | null | undefined =>
    answer?.ids.includes(tagId) ? (answer.values.find((entry) => entry.tagId === tagId) ?? null) : undefined;

  const columns: TableColumnDefinition<string>[] = [
    createTableColumn<string>({
      columnId: "name",
      renderHeaderCell: () => texts.tagName,
      // SDS-TWT-28 — Tag not found only against an ok getTags answer
      renderCell: (tagId) =>
        tags === undefined ? "" : (tags.find((tag) => tag.id === tagId)?.name ?? texts.tagNotFound),
    }),
    createTableColumn<string>({
      columnId: "value",
      renderHeaderCell: () => texts.currentValue,
      renderCell: (tagId) => {
        const entry = entryOf(tagId);
        // SDS-TWT-31 — Empty until a request with the tag answered ok
        if (entry === undefined) {
          return "";
        }
        // SDS-TWT-30 — No entry in the answer shows noValue
        if (entry === null) {
          return texts.noValue;
        }
        // SDS-TWT-29 — Quality 1 shows badQuality
        return entry.quality === 1 ? texts.badQuality : valueText(entry.value);
      },
    }),
    createTableColumn<string>({
      columnId: "timestamp",
      renderHeaderCell: () => texts.lastUpdate,
      // SDS-TWT-33 — Entry timestamp in local time
      renderCell: (tagId) => {
        const entry = entryOf(tagId);
        return entry ? formatLocalTime(entry.timestamp) : "";
      },
    }),
    createTableColumn<string>({
      columnId: "actions",
      renderHeaderCell: () => texts.actions,
      // SDS-TWT-26 — Remove button deletes the row's tag id
      renderCell: (tagId) => (
        <Button onClick={() => changeWatchList(watchList.filter((id) => id !== tagId))}>{texts.remove}</Button>
      ),
    }),
  ];

  return (
    <PageStack>
      <Field label={texts.addTag}>
        {
          // SDS-TWT-24, SDS-TWT-47 — Freeform picker filtered by the typed text
          <Combobox
            freeform
            value={filter}
            selectedOptions={[]}
            onChange={(event) => setFilter(event.target.value)}
            onOptionSelect={(_, data) => select(data.optionValue)}
          >
            {tags
              ?.filter((tag) => tag.name.includes(filter))
              .map((tag) => (
                <Option key={tag.id} value={tag.id}>
                  {tag.name}
                </Option>
              ))}
          </Combobox>
        }
      </Field>
      {
        // SDS-TWT-46 — Full message until the list changes
        full && (
          <MessageBar intent="warning">
            <MessageBarBody>{texts.watchListFull}</MessageBarBody>
          </MessageBar>
        )
      }
      {
        // SDS-TWT-39 — Unreachable banner
        <UnreachableBanner show={failure === "unreachable"} text={texts.tagServiceUnreachable} />
      }
      {
        // SDS-TWT-45 — Inline request-failed banner, no toast
        <UnreachableBanner show={failure === "serverError"} text={texts.requestFailed} />
      }
      {
        // SDS-TWT-34 — Empty list text instead of the table
        failure !== "unreachable" && watchList.length === 0 && <Text as="p">{texts.noWatchedTags}</Text>
      }
      {
        // SDS-TWT-27, SDS-TWT-39 — Rows in watch list order, hidden while unreachable
        failure !== "unreachable" && watchList.length > 0 && (
          <DataGrid items={watchList} columns={columns} getRowId={(tagId: string) => tagId}>
            <DataGridHeader>
              <DataGridRow>
                {({ renderHeaderCell }) => <DataGridHeaderCell>{renderHeaderCell()}</DataGridHeaderCell>}
              </DataGridRow>
            </DataGridHeader>
            <DataGridBody<string>>
              {({ item, rowId }) => (
                <DataGridRow<string> key={rowId}>
                  {({ renderCell }) => <DataGridCell>{renderCell(item)}</DataGridCell>}
                </DataGridRow>
              )}
            </DataGridBody>
          </DataGrid>
        )
      }
    </PageStack>
  );
}
