#!/usr/bin/env python3
"""Trace and lint one feature's specs: FDS line -> SDS lines -> code comments -> tests.

Usage:
    python3 tools/spec-trace.py <path/to/feature>          # e.g. src/Scada.OpcUaDeviceService/docs/specs/opc-ua-device
    python3 tools/spec-trace.py <path/to/feature> --check  # lint only, exit 1 on errors

Reads <feature>.fds.md and <feature>.sds.md. Scans src/ for one-line `// SDS-…` code comments
and tests/ for [Trait("Requirement", "…")]. TypeScript UI code (*.ts, *.tsx) is scanned for the same
`// SDS-…` comments, and Vitest files (*.test.ts, *.test.tsx) count a test whose title starts with the IDs. Replaces hand-kept coverage tables.
The "System" column counts black-box tests ([Trait("Category", "System")]) that cite the FDS line itself.
"""
import re
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LINE = re.compile(r"^- (~~)?\*\*((?:FDS|SDS)-[A-Z]+-[\d.]+)\*\*(?: \(([^)]*)\))?(.*)$", re.M)
COMMENT = re.compile(r"//\s*((?:SDS-[A-Z]+-\d+)(?:,\s*SDS-[A-Z]+-\d+)*)(?:\s+—\s+(.*))?$")
TRAIT = re.compile(r'\[Trait\("Requirement",\s*"([A-Z]+-[A-Z]+-[\d.]+)"\)\]')
CATEGORY = re.compile(r'\[Trait\("Category",\s*"([^"]+)"\)\]')
CLASS_DECL = re.compile(r"\b(class|record)\s+\w+")
UI_TEST = re.compile(r"""\b(?:it|test)\(\s*["'`]((?:FDS|SDS)-[A-Z]+-[\d.]+(?:,\s*(?:FDS|SDS)-[A-Z]+-[\d.]+)*)""")
SKIP_DIRS = ("/obj/", "/bin/", "/node_modules/", "/wwwroot/", "/dist/")
METHOD_DECL = re.compile(r"^\s*(public|private|internal|protected)\b[^=;]*\(")
VAGUE = re.compile(r"\b(etc\.|and/or|fast|quickly|appropriate|user-friendly|robust|efficient)\b", re.I)


def parse(path):
    text = path.read_text(encoding="utf-8")
    live, struck = {}, set()
    for s, ident, refs, rest in LINE.findall(text):
        if s:
            struck.add(ident)
        else:
            live[ident] = (refs or "", rest)
    return live, struck


def expand_refs(refs, area):
    """'FDS-OPC-05.1, 05.2, FDS-EMAP-11.1, 11.2' -> {'FDS-OPC-05.1', 'FDS-OPC-05.2', 'FDS-EMAP-11.1', 'FDS-EMAP-11.2'}

    A full ID keeps its own area, and a short form takes the area of the last full ID before it
    (the area of this spec when there is none).
    """
    out = set()
    current = area
    for part in refs.split(","):
        m = re.search(r"(?:FDS-([A-Z]+)-)?(\d+)\.(\d+)", part.strip())
        if m:
            current = m.group(1) or current
            out.add(f"FDS-{current}-{int(m.group(2)):02d}.{m.group(3)}")
    return out


def source_files(folder, patterns):
    for pattern in patterns:
        for f in (ROOT / folder).rglob(pattern):
            if not any(d in f.as_posix() for d in SKIP_DIRS):
                yield f


def is_ui_test(f):
    return ".test." in f.name


def scan(folder, pattern, is_comment):
    hits = defaultdict(list)
    bad = []
    for f in source_files(folder, ("*.cs", "*.ts", "*.tsx")):
        if is_ui_test(f):
            continue
        for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
            loc = f"{f.relative_to(ROOT)}:{n}"
            if is_comment:
                if not re.search(r"//\s*SDS-", line):
                    continue
                m = COMMENT.search(line)
                if not m or (m.group(2) and len(m.group(2).split()) > 10):
                    bad.append(loc)
                    continue
                for i in re.split(r",\s*", m.group(1)):
                    hits[i].append(loc)
            else:
                for i in pattern.findall(line):
                    hits[i].append(loc)
    return hits, bad


def scan_tests(folder):
    """Requirement ID -> [(location, category)]. A test without a Category trait is Unit,
    or Integration inside an *IntegrationTests project."""
    hits = defaultdict(list)
    for f in (ROOT / folder).rglob("*.cs"):
        path = f.as_posix()
        if "/obj/" in path or "/bin/" in path:
            continue
        default = "Integration" if "IntegrationTests/" in path else "Unit"
        class_cat, reqs, cat = None, [], None
        depth, top = 0, None  # brace depth, and the depth of the first (outermost) type in the file
        for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
            at = depth
            depth += line.count("{") - line.count("}")
            reqs += [(i, f"{f.relative_to(ROOT)}:{n}") for i in TRAIT.findall(line)]
            cat = (CATEGORY.findall(line) or [cat])[-1]
            if line.lstrip().startswith("["):
                continue
            if CLASS_DECL.search(line):
                top = at if top is None else top
                if at <= top:  # a nested type keeps the outer class's Category
                    class_cat = cat
                reqs, cat = [], None
            elif METHOD_DECL.search(line):
                for i, loc in reqs:
                    hits[i].append((loc, cat or class_cat or default))
                reqs, cat = [], None
    # UI tests (Vitest): the test title starts with the requirement IDs, e.g. it("FDS-UI-02.5 sorts …").
    for f in [*source_files("src", ("*.test.ts", "*.test.tsx")), *source_files(folder, ("*.test.ts", "*.test.tsx"))]:
        for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
            for m in UI_TEST.finditer(line):
                for i in re.split(r",\s*", m.group(1)):
                    hits[i].append((f"{f.relative_to(ROOT)}:{n}", "Unit"))
    return hits


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    base = Path(sys.argv[1])
    check_only = "--check" in sys.argv
    fds_live, fds_struck = parse(Path(f"{base}.fds.md"))
    sds_path = Path(f"{base}.sds.md")
    sds_live, sds_struck = parse(sds_path) if sds_path.exists() else ({}, set())
    area = next(iter(fds_live)).split("-")[1]

    errors = []
    sds_by_fds = defaultdict(list)
    for sid, (refs, rest) in sds_live.items():
        cited = expand_refs(refs, area)
        if not cited:
            errors.append(f"{sid}: names no FDS line")
        for f in cited:
            if f.split("-")[1] != area:
                continue  # another spec's line: checked by that spec's run
            if f in fds_struck:
                errors.append(f"{sid}: cites struck {f}")
            elif f not in fds_live:
                errors.append(f"{sid}: cites unknown {f}")
            sds_by_fds[f].append(sid)
    for ident, (_, rest) in {**fds_live, **sds_live}.items():
        if rest.count(" shall ") != 1:
            errors.append(f"{ident}: {rest.count(' shall ')} × 'shall'")
        if ";" in rest:
            errors.append(f"{ident}: contains ';'")
        if len(rest.split()) > 32:
            errors.append(f"{ident}: {len(rest.split())} words")
        if VAGUE.search(rest):
            errors.append(f"{ident}: vague word '{VAGUE.search(rest).group(0)}'")
    if sds_live:
        nums = sorted(int(i.split("-")[2]) for i in sds_live.keys() | sds_struck)
        if len(nums) != len(set(nums)):
            errors.append("duplicate SDS IDs")
        for f in fds_live:
            if f not in sds_by_fds:
                errors.append(f"{f}: no SDS line")

    code, bad_comments = scan("src", None, True)
    tests = scan_tests("tests")
    errors += [f"{loc}: requirement comment not one line `// SDS-… — title ≤ 10 words`" for loc in bad_comments]
    for sid in code:
        if sid in sds_struck:
            errors.append(f"code cites struck {sid}: {code[sid][0]}")
        elif sid.startswith(f"SDS-{area}-") and sid not in sds_live:
            errors.append(f"code cites unknown {sid}: {code[sid][0]}")

    if not check_only:
        print("| FDS | SDS | Code | Tests | System |\n|---|---|---|---|---|")
        for f in fds_live:
            sids = sorted(set(sds_by_fds.get(f, [])), key=lambda s: int(s.split("-")[2]))
            implemented = [s for s in sids if s in code]
            ntests = len(tests.get(f, [])) + sum(len(tests.get(s, [])) for s in sids)
            nsys = sum(1 for _, c in tests.get(f, []) if c == "System")
            short = lambda s: s.split("-")[2]
            print(f"| {f} | {', '.join(map(short, sids)) or '—'} | "
                  f"{len(implemented)}/{len(sids)} | {ntests or '—'} | {nsys or '—'} |")
        done = sum(1 for f in fds_live if any(s in code for s in sds_by_fds.get(f, [])))
        sys_done = sum(1 for f in fds_live if any(c == "System" for _, c in tests.get(f, [])))
        print(f"\nFDS lines: {len(fds_live)} live, {len(fds_struck)} struck · SDS lines: {len(sds_live)} live, "
              f"{len(sds_struck)} struck · FDS lines with code: {done} · SDS IDs in code: {len(code)} · "
              f"FDS lines with a System test: {sys_done}\n")

    print("\n".join(f"ERROR {e}" for e in errors) or "OK: no errors")
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
