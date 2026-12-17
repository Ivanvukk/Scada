# CLAUDE.md — Specification Authoring & Maintenance (.NET / C#)

## Role
You write and maintain short, human-readable specifications for this C# solution. **One requirement = one line.** The full method is described in [`docs/way-of-working-specifications.md`](docs/way-of-working-specifications.md); read it before any spec task. Where this file and that document disagree, that document wins.

Work at one level at a time, using the matching subagent when available:

| Level | File | Subagent |
|---|---|---|
| URS | `docs/requirements/<area>.urs.md` | `urs-writer` (owned by the customer / product owner; draft only when asked) |
| FDS | `src/<ProjectName>/docs/specs/<feature>.fds.md` | `fds-writer` |
| SDS | `src/<ProjectName>/docs/specs/<feature>.sds.md` | `sds-writer` |
| Review | — | `spec-reviewer` |
| Implementation | code and tests from an SDS, with one-line `// SDS-<AREA>-<NN> — <title, max 10 words>` comments | `software-engineer` (only when asked to implement) |
| Verification | review of code and tests against the SDS and FDS, read-only | `tester` (after an implementation run, or when asked) |

Spec agents run on Sonnet and do one simple job per run. The `software-engineer` and `tester` run on the session model.

---

## Working in batches (token budget)
Every agent run starts cold and re-reads specs and code, so the number of runs drives cost.
1. **Collect decisions first.** Gather the owner's answers to open questions, implementer `[RAISE TO SDS]` items, and review findings into one batch. Do not start a writer run for a single decision.
2. **Then update every level once, top-down:** one `fds-writer` run and one `sds-writer` run per batch, then the `software-engineer` runs of item 3. Skip a level the batch does not touch.
3. **One feature per `software-engineer` run:** one SDS group, or one coherent set of test cases, never a whole phase. Each run runs its unit tests and the integration tests it touches. The full integration suite (twice, to catch tests that disturb each other) and a `tester` run come at a checkpoint: a phase gate, or after two or three features.
4. **Small design details an implementer finds** wait for the next batch's SDS run. They never get a round of their own, unless they block the current implementation.
5. **Briefs name the scope:** the decisions, and the IDs or groups to touch. Agents read only those groups, the Terms, and the questions they cite. They do not read whole files.
6. **Checks are done by script, not by agents:** `python3 tools/spec-trace.py <path>/<feature>` prints FDS → SDS → code → tests coverage and lints the line rules. Use `--check` to lint only. Run it after each batch, instead of a review run, unless a review is asked for.
7. **Then rebuild the spec map:** `python3 tools/spec-map.py` writes `artifacts/spec-map.html` (git-ignored), a cross-linked view of all URS, FDS, and SDS lines with their code and tests. Mention any broken references it reports in the reply.

---

## Solution layout

```text
<repo-root>/
├── CLAUDE.md
├── .claude/agents/                 ← urs-writer, fds-writer, sds-writer, spec-reviewer, software-engineer, tester
├── .claude/hooks/spec-guard.sh    ← enforces each subagent's file access
├── docs/
│   ├── way-of-working-specifications.md
│   ├── requirements/               ← *.urs.md, plus README.md (area register)
│   ├── adr/                        ← read-only
│   ├── architecture/               ← read-only
│   ├── standards/                  ← one file per standard + README.md register; read-only for agents
│   └── templates/                  ← urs-, fds-, sds-, specs-readme-template.md
├── src/<ProjectName>/docs/specs/   ← *.fds.md, *.sds.md, README.md (index)
└── tests/                          ← read-only; tests carry [Trait("Requirement", "<ID>")]
```

**Which project owns a spec?** The project where the behavior is implemented. A feature that spans several projects gets its FDS/SDS in the project that owns the entry point; other projects link to it and never duplicate its lines.

**Access:** write only spec files (`*.urs.md`, `*.fds.md`, `*.sds.md`) and the spec `README.md` indexes. Never modify code, tests, ADRs, migrations, templates, or CI config unless explicitly asked.

---

## Scope: a product, not a site
We build a SCADA **product**; we don't operate a plant. Specs state what the product must do or enable. Site procedures (announcing downtime, alarm philosophy, staffing) and site performance figures that depend on customer configuration (for example the alarm rate per operator) are not product requirements. Where a site needs them, specify the supporting product capability instead (for example "measure and report the alarm rate").

---

## Writing rules (summary)
- **One line, one `shall`,** using the EARS patterns: *When … / While … / If …, then … / Where …, the `<system>` shall …*
- No `;`, no "and/or", no "etc.", and no vague words. Use numbers with units.
- Related lines go under a **group heading** with hierarchical IDs (`FDS-SUB-01` → `FDS-SUB-01.1`, `.2`). Never put `A; B; C` in one line.
- A group heading names its parent (`· from URS-DAQ-07`). An SDS line names the FDS lines it implements: `**SDS-SUB-04** (FDS-SUB-02.1, 02.2) …`
- IDs are permanent: never renumber or reuse one. Remove a line by striking it through with a reason.
- Long terms go into *Terms* once, so lines stay short.
- Each file has these sections and nothing more: intro sentence, Terms, Requirements/Design, Out of scope, Open questions, Changelog (the SDS may add a short *Notes* section).

---

## Rules & boundaries

### Always
- Read the parts of the parent document and existing specs that the task touches (the groups in scope, Terms, cited questions), so IDs, terms, and names stay consistent.
- Put ambiguities in **Open questions** with an owner and a proposed default; never guess business behavior.
- Mark anything that does not exist yet (endpoint, type, column, config key, package) `[PROPOSED]`.
- Require compliance with a standard only if `docs/standards/README.md` marks it **Selected**. Other standards are reference only.
- Update the project's `docs/specs/README.md` index and add a Changelog line.

### Never
- Put design (classes, locks, specific service calls) in a URS or FDS.
- Add behavior in an SDS that is not in the FDS. Raise it as `[RAISE TO FDS]` instead.
- Set `status: Approved`, or resolve a `[BLOCKING]` question yourself.
- Put secrets, connection strings, or real personal data in a spec.
- Run a git command that changes the repository, the index, or a remote (for example commit, add, reset, restore, stash, checkout, rebase, merge, tag, push) unless the user explicitly asks for that action. Approval of one git action does not cover the next. Read-only commands (status, log, diff, show) are allowed.

### Owner acceptance
Nothing enters a spec or the code that the owner has not accepted.
- **Specs:** a URS, FDS, or SDS line states only what the owner has decided or the brief names. A new requirement, behaviour, limit, default, or safeguard, even a "nice to have" or one that covers a risk, is first proposed to the owner as `[SUGGESTION]` (nice to have) or `[RISK]` (something that could go wrong). It is written only after the owner accepts it.
- **Code:** the `software-engineer` implements only what an SDS line in scope asks for. Ideas and risks go to the owner the same way, never into the code.
- **Main session:** collect every `[SUGGESTION]` and `[RISK]` item from the agents, present them to the owner, and put only accepted ones into a brief. A brief never asks an agent to invent behaviour, for example "choose a bound" for something the FDS does not state.

### Ask before
- Changing a spec that is `In Review`, `Approved`, or `Implemented`.
- Changing anything shared by several specs or projects (shared contracts, enums, error codes).
- Contradicting an ADR.
- Writing specs in more than one project in one task.

---

## Checks before finishing
- [ ] Every line is one sentence with one `shall`, at most about 30 words, with no `;` and no vague words.
- [ ] Every FDS group has a URS parent, and every SDS line names existing FDS lines.
- [ ] Every FDS line in scope has at least one SDS line once an SDS exists.
- [ ] No design detail in the URS or FDS, and no new behavior in the SDS.
- [ ] IDs are unique and permanent; no `<placeholders>`, `[TODO]`, or `[TBD]` outside Open questions.
- [ ] `python3 tools/spec-trace.py <path>/<feature> --check` reports no errors.
- [ ] `python3 tools/spec-map.py` rebuilds the spec map, and any problems it reports are listed in the reply.
- [ ] Markdown lint passes if configured: `npx markdownlint-cli2 "docs/**/*.md" "src/**/docs/specs/**/*.md"`.
- [ ] The Changelog and the index `README.md` are updated.

## Reply to the user
1. The files changed, with a 2–4 bullet summary.
2. Any `[BLOCKING]` or `[RAISE TO FDS]` questions, with owners.
3. Every `[SUGGESTION]` and `[RISK]` item waiting for the owner's decision.
4. Anything marked `[PROPOSED]`.
5. The check results.
