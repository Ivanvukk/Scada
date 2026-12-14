#!/usr/bin/env python3
"""Build a browsable, cross-linked map of every URS, FDS and SDS, the code, and the tests.

Usage:
    python3 tools/spec-map.py                    # writes artifacts/spec-map.html (git-ignored)
    python3 tools/spec-map.py -o some/file.html
    python3 tools/spec-map.py --no-editor-links  # plain paths instead of vscode:// links

Open the HTML file in a browser. Every ID links up (what it traces to) and down (what traces
to it, down to code comments and tests). Read-only: it never changes a spec, code, or test file.

What it reads (the same conventions as tools/spec-trace.py):
  docs/requirements/*.urs.md           URS lines  `- **URS-AREA-NN** …`
  src/*/docs/specs/*.fds.md            FDS groups `### FDS-AREA-NN Title · from URS-…` and lines
  src/*/docs/specs/*.sds.md            SDS lines  `- **SDS-AREA-NN** (FDS-AREA-NN.N, NN.N) …`
  src/**/*.cs                          code comments `// SDS-AREA-NN — title`
  tests/**/*.cs                        [Trait("Requirement", "<ID>")]
Struck lines (`- ~~**ID** …~~ reason`) and Open questions (`- **Q-NN** …`) are read too.
"""
import argparse
import json
import re
from collections import defaultdict
from datetime import datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ID = r"(?:URS|FDS|SDS)-[A-Z]{2,4}-\d+(?:\.\d+)?"
ID_RE = re.compile(rf"\b{ID}\b")
LINE_RE = re.compile(rf"^- (~~)?\*\*({ID})\*\*(~~)?\s*(.*)$")
HEAD_RE = re.compile(r"^(#{2,6})\s+(.*?)\s*$")
GROUP_RE = re.compile(r"^((?:FDS|SDS)-[A-Z]{2,4}-\d+)\s+(.*)$")
Q_RE = re.compile(r"^- (~~)?\*\*(Q-\d+)\*\*(~~)?\s*(.*)$")
TERM_RE = re.compile(r"^- \*\*(.+?)\*\*\s*(.*)$")
COMMENT_RE = re.compile(rf"//\s*({ID}(?:\s*,\s*{ID})*)\s*(?:—\s*(.*))?$")
TRAIT_RE = re.compile(rf'\[Trait\("Requirement",\s*"({ID})"\)\]')
METHOD_RE = re.compile(r"\b(?:void|Task(?:<[^>]*>)?)\s+(\w+)\s*\(")


def rel(p):
    return p.relative_to(ROOT).as_posix()


def split_struck(struck_open, struck_closed, rest):
    """Return (text, reason) for a line; reason is the text after a closing ~~."""
    if struck_closed:
        return "", rest.strip()
    if struck_open and "~~" in rest:
        text, reason = rest.split("~~", 1)
        return text.strip(), reason.strip()
    return rest.strip(), ""


def expand_refs(refs):
    """'FDS-OPC-05.1, 05.2, 16.15' -> ['FDS-OPC-05.1', 'FDS-OPC-05.2', 'FDS-OPC-16.15']"""
    out, prefix = [], None
    for part in (p.strip() for p in refs.split(",")):
        m = re.fullmatch(r"((?:URS|FDS|SDS)-[A-Z]{2,4}-)(\d+)(?:\.(\d+))?", part)
        if m:
            prefix = m.group(1)
        else:
            m = re.fullmatch(r"()(\d+)(?:\.(\d+))?", part)
            if not m or not prefix:
                continue
        num = f"{int(m.group(2)):02d}" + (f".{m.group(3)}" if m.group(3) else "")
        out.append(prefix + num)
    return out


def parse_doc(path, index):
    lines = path.read_text(encoding="utf-8").splitlines()
    meta, start = {}, 0
    if lines and lines[0].strip() == "---":
        for i in range(1, len(lines)):
            if lines[i].strip() == "---":
                start = i + 1
                break
            m = re.match(r"^(\w+):\s*(.*)$", lines[i])
            if m:
                meta[m.group(1)] = m.group(2).strip().strip('"')
    level = path.name.split(".")[-2].upper()
    project = path.parts[len(ROOT.parts) + 1] if rel(path).startswith("src/") else ""
    doc = {
        "i": index, "path": rel(path), "level": level, "title": meta.get("title", path.stem),
        "status": meta.get("status", ""), "version": meta.get("version", ""),
        "area": meta.get("area", ""), "owner": meta.get("owner", ""), "project": project,
        "updated": meta.get("last_updated", ""), "intro": "",
        "groups": [], "questions": [], "terms": [],
    }
    items, section, group = [], None, None
    for n, line in enumerate(lines[start:], start + 1):
        h = HEAD_RE.match(line)
        if h:
            title = h.group(2)
            if len(h.group(1)) == 2:
                section, group = title.lower(), None
            elif section in ("requirements", "design"):
                parents = []
                if "· from" in title:
                    title, frm = title.split("· from", 1)
                    title, parents = title.strip(), ID_RE.findall(frm)
                gm = GROUP_RE.match(title)
                group = {"id": gm.group(1) if gm else None, "title": gm.group(2) if gm else title,
                         "parents": parents, "line": n, "items": []}
                doc["groups"].append(group)
            continue
        if not doc["intro"] and section is None and line.strip() and not line.startswith("#"):
            doc["intro"] = line.strip()
            continue
        if section in ("requirements", "design"):
            m = LINE_RE.match(line)
            if not m:
                continue
            ident = m.group(2)
            text, reason = split_struck(m.group(1), m.group(3), m.group(4))
            refs = []
            if level == "SDS":
                pm = re.match(r"^\(([^)]*)\)\s*(.*)$", text)
                if pm:
                    refs, text = expand_refs(pm.group(1)), pm.group(2)
            if group is None:
                group = {"id": None, "title": "", "parents": [], "line": n, "items": []}
                doc["groups"].append(group)
            group["items"].append(ident)
            items.append({"id": ident, "doc": index, "line": n, "text": text, "reason": reason,
                          "struck": bool(m.group(1)), "level": level, "refs": refs,
                          "groupParents": group["parents"], "group": group["id"]})
        elif section == "open questions":
            m = Q_RE.match(line)
            if m:
                text, reason = split_struck(m.group(1), m.group(3), m.group(4))
                doc["questions"].append({"id": m.group(2), "line": n, "resolved": bool(m.group(1)),
                                         "text": text or reason})
        elif section == "terms":
            m = TERM_RE.match(line)
            if m:
                doc["terms"].append({"term": m.group(1).rstrip(":").replace("**", ""), "def": m.group(2)})
    return doc, items


def scan_cs(folder):
    code, tests = defaultdict(list), defaultdict(list)
    for f in sorted((ROOT / folder).rglob("*.cs")):
        posix = f.as_posix()
        if "/obj/" in posix or "/bin/" in posix:
            continue
        src = f.read_text(encoding="utf-8").splitlines()
        for n, line in enumerate(src, 1):
            for ident in TRAIT_RE.findall(line):
                name = ""
                for nxt in src[n:n + 15]:
                    mm = METHOD_RE.search(nxt)
                    if mm:
                        name = mm.group(1)
                        break
                tests[ident].append({"file": rel(f), "line": n, "name": name})
            m = COMMENT_RE.search(line)
            if m:
                for ident in re.split(r"\s*,\s*", m.group(1)):
                    code[ident].append({"file": rel(f), "line": n, "text": (m.group(2) or "").strip()})
    return code, tests


def build():
    paths = sorted((ROOT / "docs/requirements").glob("*.urs.md"))
    paths += sorted(ROOT.glob("src/*/docs/specs/*.fds.md")) + sorted(ROOT.glob("src/*/docs/specs/*.sds.md"))
    docs, items = [], {}
    for p in paths:
        doc, its = parse_doc(p, len(docs))
        docs.append(doc)
        for it in its:
            items[it["id"]] = it
    groups = {}
    for doc in docs:
        for g in doc["groups"]:
            if g["id"]:
                groups[g["id"]] = {"doc": doc["i"], "line": g["line"], "title": g["title"],
                                   "parents": g["parents"], "items": g["items"]}

    code, tests = scan_cs("src")
    code2, tests2 = scan_cs("tests")
    for k, v in code2.items():
        code[k] += v
    for k, v in tests2.items():
        tests[k] += v

    problems = []
    for it in items.values():
        # Trace edges: an FDS line traces to its group's URS parents, an SDS line to the FDS lines it names.
        it["up"] = it["refs"] if it["level"] == "SDS" else list(it["groupParents"])
        it["down"], it["mentionedBy"], it["questions"] = [], [], []
        it["code"], it["tests"] = code.get(it["id"], []), tests.get(it["id"], [])
    for it in items.values():
        for p in it["up"]:
            target = items.get(p)
            if target is None and p not in groups:
                if not it["struck"]:
                    problems.append({"kind": "Unknown reference", "id": it["id"], "detail": f"traces to {p}, which does not exist"})
                continue
            if target is not None:
                target["down"].append(it["id"])
                if target["struck"] and not it["struck"]:
                    problems.append({"kind": "Struck reference", "id": it["id"], "detail": f"traces to struck {p}"})
        own = set(it["up"]) | {it["id"]}
        for m in set(ID_RE.findall(it["text"] + " " + it["reason"])) - own:
            if m in items:
                items[m]["mentionedBy"].append(it["id"])
    for doc in docs:
        for q in doc["questions"]:
            for m in set(ID_RE.findall(q["text"])):
                if m in items:
                    items[m]["questions"].append({"doc": doc["i"], "id": q["id"], "resolved": q["resolved"]})
    for what, found in (("Code", code), ("Test", tests)):
        for ident, locs in found.items():
            if ident not in items and ident not in groups:
                kind = f"{what} cites unknown ID"
            elif ident in items and items[ident]["struck"]:
                kind = f"{what} cites struck ID"
            else:
                continue
            problems += [{"kind": kind, "id": ident, "detail": f"{l['file']}:{l['line']}"} for l in locs]

    for it in items.values():
        for k in ("refs", "groupParents"):
            it.pop(k)
    return {"docs": docs, "items": items, "groups": groups, "problems": problems,
            "built": datetime.now().strftime("%Y-%m-%d %H:%M"), "root": ROOT.as_posix()}


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("-o", "--out", default=str(ROOT / "artifacts/spec-map.html"))
    ap.add_argument("--no-editor-links", action="store_true", help="do not emit vscode://file links")
    args = ap.parse_args()
    data = build()
    data["editorLinks"] = not args.no_editor_links
    payload = json.dumps(data, ensure_ascii=False).replace("</", "<\\/")
    page = (Path(__file__).with_name("spec-map.template.html").read_text(encoding="utf-8")
            .replace("/*__DATA__*/null", payload))
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(page, encoding="utf-8")
    n = data["items"]
    live = sum(1 for i in n.values() if not i["struck"])
    print(f"Wrote {out} — {len(data['docs'])} documents, {live} live lines, {len(data['problems'])} problems")


if __name__ == "__main__":
    main()
