# Scada quality evidence plan

As of 2026-12-13.

## Goal

The project proves engineering quality by publishing evidence a reviewer can check in 10 minutes, not by claims. The Scada product will likely have no production users, so the evidence must come from method, simulation and honest self-assessment.

Principles:

- **Evidence over claims.** Every quality statement links to a report, test, spec ID or measurement.
- **Honest gaps.** "Partial, gap: X" is more credible than "compliant". Known limits are written down.
- **Product, not site.** Evidence covers what the product does or enables, not plant procedures.
- **Reproducible.** Every number comes with the command and setup that produced it.

## Workstream 1: Traceability made visible

The chain URS → FDS → SDS → code → tests is the main thing that sets this project apart, and it already exists. The work is to make it visible and enforced.

- [ ] Run `tools/spec-trace.py` in CI and fail the build on lint errors
- [ ] Publish the coverage report per requirement (FDS line → SDS → code → test) as a CI artifact
- [ ] Show requirement coverage, not only line coverage, on the evidence page
- [ ] Keep ADRs, Open questions with owners, and Changelogs current: they record decisions

## Workstream 2: Standards self-assessment

Certification needs an accredited body, so it is out of reach. The substitute is a clause-by-clause compliance matrix per standard, with evidence links and honest status values.

Matrix columns: clause · how the product meets it · evidence (spec ID, test, doc) · status (Met / Partial / Not met / Site responsibility).

| Standard | Why | Register status | Plan |
| --- | --- | --- | --- |
| ISA-18.2 / IEC 62682 | Selected first target; separates product capability from site practice | Selected | Build the matrix first; gaps feed the URS |
| IEC 62443-4-1 | Covers the development process, which this project already runs | Not evaluated | Evaluate next; mostly evidence of existing practice |
| IEC 62443-4-2 | Concrete component requirements (CR 1.1, CR 3.1, …) map to testable FDS lines | Not evaluated | Evaluate after 4-1 |

- [ ] ISA-18.2 matrix, with the product vs site line drawn for every clause
- [ ] Owner decision on selecting IEC 62443-4-1 and 4-2 in [`standards/README.md`](standards/README.md)
- [ ] Check each matrix against the official text of the current edition before calling anything Met

## Workstream 3: Finding bugs without users

The bugs that matter in SCADA come from hostile conditions, not from casual users, and those conditions can be recreated. Each technique produces a number or a report for the evidence page.

| Technique | What it proves | Tooling | Output |
| --- | --- | --- | --- |
| Plant simulator | Works against many devices and tags | Own simulated OPC UA server, open62541, Prosys simulator | Reusable test rig |
| Fault injection | Recovers from network loss, broker failure, certificate expiry, clock jumps | Toxiproxy, container kills, `FakeTimeProvider` | Scenario pass/fail list |
| Soak test (24–72 h) | No memory, handle or connection leaks | dotnet-counters | Resource graphs over time |
| Load and latency | X devices × Y tags/s at a stated p99 | Custom harness, BenchmarkDotNet for hot paths | Results with method |
| Property-based tests | State machines keep invariants for any input sequence | CsCheck or FsCheck | Tests in CI |
| Mutation testing | Tests catch bugs, not just reach code | Stryker.NET | Mutation score |
| Fuzzing | Parsers and config survive malformed input | SharpFuzz | Crash count, corpus |
| Interop | Talks to real OPC UA tooling | UaExpert, other vendors' servers | Interop log |

- [ ] Log every real bug these methods find: how it was found, root cause, fix. Pick 2–3 for a write-up

Security checks run beside the tests:

- [ ] STRIDE threat model of the device service and its interfaces
- [ ] CodeQL and .NET analyzers in CI
- [ ] `dotnet list package --vulnerable` in CI
- [ ] CycloneDX SBOM per build

## Workstream 4: Real-world exposure

A few critical outside reviewers count for more than an empty user count. The aim is to make trying the product cheap and to ask domain people for feedback.

- [ ] Open-source the repository with a licence and a clear README
- [ ] One-command demo: `docker compose up` starts the product, the broker and the plant simulator
- [ ] Ask 3–5 automation engineers (r/PLC, OPC UA forums, LinkedIn) to review or try it
- [ ] Record their findings as issues and link fixes to them

## Workstream 5: Quality evidence page

All evidence lands on one page that a reviewer opens first. It links out to the source of every number.

- [ ] CI badges: build, tests, spec-trace check
- [ ] Requirement trace report and mutation score
- [ ] Load and soak results, each with method and setup
- [ ] Threat model and SBOM
- [ ] Compliance matrices, with gaps listed
- [ ] ADR index
- [ ] Known limitations
- [ ] Write-up of 2–3 real bugs found by these methods: the most convincing item on the page
- [ ] Note on AI use: what was AI-assisted, and the method, specs, guardrails (spec-guard hooks, independent tester agent) and verification the author defined

## Phases and milestones

The work runs in four phases. Phase 1 builds the rig that every later phase reuses. No dates are set: the next phase starts when a gate passes.

```mermaid
flowchart LR
    P1["<b>Phase 1: Foundation</b><br/>spec-trace in CI<br/>Plant simulator<br/>Stryker.NET baseline<br/>Requirement report"]
    G1{{"Gate: trace + score in CI"}}
    P2["<b>Phase 2: Hard testing</b><br/>Fault injection<br/>Soak and load tests<br/>Fuzz, property tests<br/>Security checks"]
    G2{{"Gate: first bugs logged"}}
    P3["<b>Phase 3: Standards</b><br/>ISA-18.2 matrix<br/>URS gaps from matrix<br/>62443-4-1 evaluation<br/>Owner selection"]
    G3{{"Gate: matrix with gaps"}}
    P4["<b>Phase 4: Exposure</b><br/>Open-source repo<br/>docker compose demo<br/>3–5 outside reviewers<br/>Evidence page live"]
    G4{{"Gate: outside review done"}}
    P1 --> G1 --> P2 --> G2 --> P3 --> G3 --> P4 --> G4
```

| Phase | Work | Gate |
| --- | --- | --- |
| 1 Foundation | spec-trace in CI, plant simulator, Stryker.NET baseline, requirement report | Trace report and mutation score in CI |
| 2 Hard testing | Fault injection, soak and load tests, fuzzing, property tests, security checks | First bugs logged |
| 3 Standards | ISA-18.2 matrix, URS gaps from the matrix, 62443-4-1 evaluation, owner selection | Matrix with gaps |
| 4 Exposure | Open-source repo, docker compose demo, 3–5 outside reviewers, evidence page live | Outside review done |

Each gate is a piece of evidence, not a date. Phase 2 needs the simulator from phase 1. Phase 4 publishes what phases 1–3 produced.

## Known limits and risks

Simulation and self-assessment cannot replace field conditions. These limits go on the evidence page as stated, not hidden.

| Limit or risk | Effect | Mitigation |
| --- | --- | --- |
| No real PLCs or field devices | Vendor firmware quirks stay untested | Interop with several third-party OPC UA servers; list what was tested |
| No multi-year uptime | Slow leaks and rare races may stay hidden | 72 h soak tests; state the longest run |
| No real operators | Usability under stress is unproven | Out of scope; ISA-101 stays reference only |
| Self-assessed compliance | No independent verification | Clause-level evidence links; outside reviewers |
| Summaries written without official texts | Matrix may cite clauses wrongly | Check against the current official edition first |
| Scope creep | Evidence work crowds out the product | One workstream per phase; stop at each gate |
