import { describe, expect, it } from "vitest";
import { tag } from "../api/testData";
import type { TagDto } from "../api/types";
import { tagTreeOf, type TagTreeNode } from "./tagTree";

const named = (name: string): TagDto => ({ ...tag, id: `id-${name}`, name });

/** Kind, key, and name of each node, with the children of branches. */
type Shape = [string, string, string, Shape[]?];
const shapeOf = (nodes: TagTreeNode[]): Shape[] =>
  nodes.map((node) =>
    node.kind === "branch" ? ["branch", node.key, node.name, shapeOf(node.children)] : ["tag", node.key, node.name],
  );

describe("tagTreeOf", () => {
  it("FDS-UI-15.2, SDS-UI-167, SDS-UI-168 builds branches from the name segments before the last dot", () => {
    expect(shapeOf(tagTreeOf([named("Line1.Press.Temp"), named("Line1.Press.Pressure"), named("Line1.Speed")]))).toEqual([
      [
        "branch",
        "Line1",
        "Line1",
        [
          [
            "branch",
            "Line1.Press",
            "Press",
            [
              ["tag", "id-Line1.Press.Pressure", "Pressure"],
              ["tag", "id-Line1.Press.Temp", "Temp"],
            ],
          ],
          ["tag", "id-Line1.Speed", "Speed"],
        ],
      ],
    ]);
  });

  it("FDS-UI-15.2, SDS-UI-167 puts a name without dot at the top level", () => {
    expect(shapeOf(tagTreeOf([named("PRESS_1_TEMP")]))).toEqual([["tag", "id-PRESS_1_TEMP", "PRESS_1_TEMP"]]);
  });

  it("FDS-UI-15.4, SDS-UI-167 sorts branches and tags of each level together by name, ordinal", () => {
    const nodes = tagTreeOf(["b", "B.x", "a", "Z", "Ä.y"].map(named));
    expect(nodes.map((node) => `${node.kind}:${node.name}`)).toEqual(["branch:B", "tag:Z", "tag:a", "tag:b", "branch:Ä"]);
  });

  it("FDS-UI-15.2, FDS-UI-15.8, SDS-UI-168, SDS-UI-173 shows a tag and a branch of one name as siblings, the branch first", () => {
    expect(shapeOf(tagTreeOf([named("A"), named("A.B")]))).toEqual([
      ["branch", "A", "A", [["tag", "id-A.B", "B"]]],
      ["tag", "id-A", "A"],
    ]);
  });
});
