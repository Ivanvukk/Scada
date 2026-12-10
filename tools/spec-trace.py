#!/usr/bin/env python3
"""Trace and lint one feature's specs: FDS line -> SDS lines -> code comments -> tests.

Usage:
    python3 tools/spec-trace.py <path/to/feature>          # e.g. src/Scada.OpcUaDeviceService/docs/specs/opc-ua-device
    python3 tools/spec-trace.py <path/to/feature> --check  # lint only, exit 1 on errors

Reads <feature>.fds.md and <feature>.sds.md. Scans src/ for one-line `// SDS-…` code comments
and tests/ for [Trait("Requirement", "…")]. Replaces hand-kept coverage tables.
"""
import re
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LINE = re.compile(r"^- (~~)?\*\*((?:FDS|SDS)-[A-Z]+-[\d.]+)\*\*(?: \(([^)]*)\))?(.*)$", re.M)
COMMENT = re.compile(r"//\s*((?:SDS-[A-Z]+-\d+)(?:,\s*SDS-[A-Z]+-\d+)*)(?:\s+—\s+(.*))?$")
TRAIT = re.compile(r'\[Trait\("Requirement",\s*"([A-Z]+-[A-Z]+-[\d.]+)"\)\]')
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
    """'FDS-OPC-05.1, 05.2, 16.15' -> {'FDS-OPC-05.1', 'FDS-OPC-05.2', 'FDS-OPC-16.15'}"""
    out = set()
    for part in refs.split(","):
        m = re.search(r"(?:FDS-[A-Z]+-)?(\d+)\.(\d+)", part.strip())
        if m:
            out.add(f"FDS-{area}-{int(m.group(1)):02d}.{m.group(2)}")
    return out


def scan(folder, pattern, is_comment):
    hits = defaultdict(list)
    bad = []
    for f in (ROOT / folder).rglob("*.cs"):
        if "/obj/" in f.as_posix() or "/bin/" in f.as_posix():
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
    tests, _ = scan("tests", TRAIT, False)
    errors += [f"{loc}: requirement comment not one line `// SDS-… — title ≤ 10 words`" for loc in bad_comments]
    for sid in code:
        if sid in sds_struck:
            errors.append(f"code cites struck {sid}: {code[sid][0]}")
        elif sid.startswith(f"SDS-{area}-") and sid not in sds_live:
            errors.append(f"code cites unknown {sid}: {code[sid][0]}")

    if not check_only:
        print("| FDS | SDS | Code | Tests |\n|---|---|---|---|")
        for f in fds_live:
            sids = sorted(set(sds_by_fds.get(f, [])), key=lambda s: int(s.split("-")[2]))
            implemented = [s for s in sids if s in code]
            ntests = len(tests.get(f, [])) + sum(len(tests.get(s, [])) for s in sids)
            short = lambda s: s.split("-")[2]
            print(f"| {f} | {', '.join(map(short, sids)) or '—'} | "
                  f"{len(implemented)}/{len(sids)} | {ntests or '—'} |")
        done = sum(1 for f in fds_live if any(s in code for s in sds_by_fds.get(f, [])))
        print(f"\nFDS lines: {len(fds_live)} live, {len(fds_struck)} struck · SDS lines: {len(sds_live)} live, "
              f"{len(sds_struck)} struck · FDS lines with code: {done} · SDS IDs in code: {len(code)}\n")

    print("\n".join(f"ERROR {e}" for e in errors) or "OK: no errors")
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
