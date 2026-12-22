import type { TagDto } from "../api/types";
import { compareOrdinal } from "../ordinal";

/** A node of the tag tree: a branch of name segments, or a tag leaf. */
export type TagTreeNode =
  | { kind: "branch"; key: string; name: string; children: TagTreeNode[] }
  | { kind: "tag"; key: string; name: string; tag: TagDto };

/** Mutable branch while the tree is built. */
type BuildBranch = { key: string; name: string; branches: Map<string, BuildBranch>; tags: TagTreeNode[] };

/**
 * Builds the tag tree: branches are the name segments before the last ".", the leaf shows the last segment.
 * Each level is sorted by segment name, ordinal; a branch comes before a tag of the same name.
 */
// SDS-UI-167, SDS-UI-168 — Tag tree from name segments, sorted ordinal
export function tagTreeOf(tags: readonly TagDto[]): TagTreeNode[] {
  const root: BuildBranch = { key: "", name: "", branches: new Map(), tags: [] };
  for (const tag of tags) {
    const segments = tag.name.split(".");
    let branch = root;
    for (const segment of segments.slice(0, -1)) {
      let child = branch.branches.get(segment);
      if (child === undefined) {
        // SDS-UI-168 — Branch keyed by its joined name path
        const key = branch === root ? segment : `${branch.key}.${segment}`;
        child = { key, name: segment, branches: new Map(), tags: [] };
        branch.branches.set(segment, child);
      }
      branch = child;
    }
    // SDS-UI-168 — Tag leaf keyed by the tag id
    branch.tags.push({ kind: "tag", key: tag.id, name: segments[segments.length - 1], tag });
  }
  return nodesOf(root);
}

/** Sorted child nodes of a branch, branches before tags of the same name. */
// SDS-UI-167, SDS-UI-173 — Per level ordinal sort, branch before same-name tag
function nodesOf(branch: BuildBranch): TagTreeNode[] {
  const nodes: TagTreeNode[] = [
    ...[...branch.branches.values()].map(
      (child): TagTreeNode => ({ kind: "branch", key: child.key, name: child.name, children: nodesOf(child) }),
    ),
    ...branch.tags,
  ];
  return nodes.sort((a, b) => compareOrdinal(a.name, b.name) || (a.kind === b.kind ? 0 : a.kind === "branch" ? -1 : 1));
}
