---
title: <Feature name>
level: SDS
area: <AREA>
project: <Company.Product.ProjectName>   # must match the .csproj name
parents: [<feature>.fds.md]
status: Draft                            # Draft | In Review | Approved | Implemented | Deprecated
owner: "@username"
version: 0.1.0
last_updated: YYYY-MM-DD
---

# <Feature name> — Software Design

<One sentence: how the FDS is implemented, and in which namespaces.>

## Design

### <Short group title, e.g. "Subscription lifecycle">
- **SDS-<AREA>-01** (FDS-<AREA>-01.1) `<Type>` shall <mechanism>.
- **SDS-<AREA>-02** (FDS-<AREA>-01.2, 01.3) <Mechanism> shall <constraint>.

## Notes
<!-- Optional. Only what a one-liner cannot show: a short Mermaid diagram or a few C# signatures. No coverage tables (use tools/spec-trace.py). Delete if empty. -->

## Open questions
- **Q-01** [RAISE TO FDS] @owner — <behavior question>? Default: <proposal>.

## Changelog
- 0.1.0 YYYY-MM-DD @username — Initial draft.
