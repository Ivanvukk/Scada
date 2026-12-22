import {
  Button,
  makeStyles,
  Subtitle1,
  Subtitle2,
  Text,
  tokens,
  Tree,
  TreeItem,
  TreeItemLayout,
} from "@fluentui/react-components";
import type { ReactNode } from "react";
import { useNavigate } from "react-router";
import type { ApiResult } from "../api/apiResult";
import type { DiscoveredInterface, DiscoveredVariable, MachineDescriptionDto } from "../api/types";
import { texts } from "../texts";
import { useItemStyles } from "./DeviceItems";
import { tagPrefillOf } from "./tagPrefill";

const useStyles = makeStyles({
  section: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalM,
  },
  row: {
    display: "flex",
    alignItems: "center",
    justifyContent: "space-between",
    gap: tokens.spacingHorizontalL,
  },
  actions: {
    display: "flex",
    gap: tokens.spacingHorizontalS,
  },
});

/** Props of {@link MachineDescriptionSection}. */
export interface MachineDescriptionSectionProps {
  deviceId: string;
  /** Name of the device, the first part of a prefilled tag name. */
  deviceName: string;
  /** Latest result of the Machine description load, undefined before it answers. */
  result: ApiResult<MachineDescriptionDto> | undefined;
  /** Loads the Machine description again. */
  reload: () => void;
}

/** Value text of an identification item, a JSON value as in TagValueChanged. */
function valueText(value: unknown): string {
  return typeof value === "object" && value !== null ? JSON.stringify(value) : String(value ?? "");
}

/** One label and value pair of the grid of SDS-UI-89. */
function Row({ label, children, valueClass }: { label: string; children: ReactNode; valueClass: string }) {
  return (
    <>
      <dt>
        <Text weight="semibold">{label}</Text>
      </dt>
      <dd className={valueClass}>{children}</dd>
    </>
  );
}

/** A branch of an Interface tree, keyed by its joined path. */
interface Branch {
  kind: "branch";
  key: string;
  label: string;
  children: Node[];
}

/** A listed variable as a leaf of an Interface tree. */
interface Leaf {
  kind: "leaf";
  key: string;
  variable: DiscoveredVariable;
}

type Node = Branch | Leaf;

/** Branch at the path below the root, created in reported order where missing. */
function branchAt(root: Branch, segments: string[]): Branch {
  let branch = root;
  for (const segment of segments) {
    const key = `${branch.key}/${segment}`;
    let next = branch.children.find((child): child is Branch => child.kind === "branch" && child.key === key);
    if (next === undefined) {
      next = { kind: "branch", key, label: segment, children: [] };
      branch.children.push(next);
    }
    branch = next;
  }
  return branch;
}

/** Tree of one Interface from its variables and present instances. */
function treeOf(item: DiscoveredInterface): Branch {
  const root: Branch = { kind: "branch", key: item.name, label: item.name, children: [] };
  // SDS-UI-162 — Branches from component then name segments, without Interface name
  // SDS-UI-172 — Missing variables count as an empty list
  for (const variable of item.variables ?? []) {
    const component = variable.component.split("/");
    if (component[0] === item.name) {
      component.shift();
    }
    const name = variable.name.split("/");
    const leafName = name.pop()!;
    const branch = branchAt(root, [...component, ...name]);
    branch.children.push({ kind: "leaf", key: `${branch.key}/${leafName}#leaf`, variable });
  }
  // SDS-UI-163 — Branch for each present instance, nested ones included
  for (const instance of [...Object.values(item.placeholders).flat(), ...Object.values(item.nestedPlaceholders).flat()]) {
    branchAt(root, instance.split("/"));
  }
  return root;
}

/** Props of {@link TreeNodes}. */
interface TreeNodesProps {
  deviceId: string;
  deviceName: string;
  nodes: Node[];
}

/** Tree items of the branches and variable leaves of one level. */
function TreeNodes({ deviceId, deviceName, nodes }: TreeNodesProps) {
  const navigate = useNavigate();
  return nodes.map((node) =>
    node.kind === "branch" ? (
      <TreeItem key={node.key} itemType="branch" value={node.key}>
        <TreeItemLayout>{node.label}</TreeItemLayout>
        <Tree>
          <TreeNodes deviceId={deviceId} deviceName={deviceName} nodes={node.children} />
        </Tree>
      </TreeItem>
    ) : (
      // SDS-UI-164 — Leaf with last name segment, data type, Create tag
      <TreeItem key={node.key} itemType="leaf" value={node.key}>
        <TreeItemLayout
          aside={
            <>
              <Text>{node.variable.dataType}</Text>
              {
                // SDS-UI-156 — Open the tag form with the TagPrefill state
                <Button
                  onClick={() => void navigate("/tags/new", { state: tagPrefillOf(deviceId, deviceName, node.variable) })}
                >
                  {texts.createTag}
                </Button>
              }
            </>
          }
        >
          {node.variable.name.split("/").pop()}
        </TreeItemLayout>
      </TreeItem>
    ),
  );
}

/** One Interface with its identification and its tree of components and variables. */
function InterfaceItems({ item, deviceId, deviceName }: { item: DiscoveredInterface; deviceId: string; deviceName: string }) {
  const grid = useItemStyles();
  return (
    <>
      <Subtitle2 as="h3">{item.name}</Subtitle2>
      {
        // SDS-UI-145 — Identification items, known label or reported name
        <dl className={grid.grid}>
          {Object.entries(item.identification).map(([name, value]) => (
            <Row key={name} label={texts.identificationItems[name] ?? name} valueClass={grid.value}>
              <Text>{valueText(value)}</Text>
            </Row>
          ))}
        </dl>
      }
      {
        // SDS-UI-162, SDS-UI-165 — One Tree per Interface, collapsed at start
        <Tree aria-label={item.name}>
          <TreeNodes deviceId={deviceId} deviceName={deviceName} nodes={treeOf(item).children} />
        </Tree>
      }
    </>
  );
}

/** Machine description of a device with its Refresh action. */
// SDS-UI-143 — Machine description section of the device detail page
export function MachineDescriptionSection({ deviceId, deviceName, result, reload }: MachineDescriptionSectionProps) {
  const styles = useStyles();
  const grid = useItemStyles();

  const description = result?.kind === "ok" ? result.value : undefined;
  return (
    <section className={styles.section}>
      <div className={styles.row}>
        <Subtitle1 as="h2">{texts.machineDescription}</Subtitle1>
        <div className={styles.actions}>
          {
            // SDS-UI-151 — Refresh loads the Machine description again
            <Button onClick={reload}>{texts.refresh}</Button>
          }
        </div>
      </div>
      {
        // SDS-UI-148 — No Machine description on notFound
        result?.kind === "notFound" && <Text>{texts.noMachineDescription}</Text>
      }
      {description !== undefined && (
        <>
          <dl className={grid.grid}>
            {
              // SDS-UI-144 — Report time in the local format
              <Row label={texts.reportTime} valueClass={grid.value}>
                <Text>{new Date(description.reportTime).toLocaleString()}</Text>
              </Row>
            }
            {
              // SDS-UI-147 — Each facet URI as text
              <Row label={texts.facets} valueClass={grid.value}>
                {description.content.facets.map((facet) => (
                  <Text key={facet} block>
                    {facet}
                  </Text>
                ))}
              </Row>
            }
          </dl>
          {description.content.interfaces.map((item) => (
            <InterfaceItems key={item.name} item={item} deviceId={deviceId} deviceName={deviceName} />
          ))}
        </>
      )}
    </section>
  );
}
