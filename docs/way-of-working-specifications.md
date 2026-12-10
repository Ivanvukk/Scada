# Way of Working — Requirements & Specifications

How we write, split, implement, and verify requirements across the solution. It applies to every C# project and to everyone who writes or reviews specs, including AI agents (see [`CLAUDE.md`](../CLAUDE.md)).

**The core rule: one requirement = one line.** If it needs a second sentence, it is a second requirement.

---

## 1. Three levels

| Level | Answers | Written for | Verified by |
|---|---|---|---|
| **URS** (User Requirements) | *What does the user need?* | Customer, operations | Acceptance test (SAT / UAT) |
| **FDS** (Functional Design) | *What does the system do, as seen from outside?* | Engineers, testers, customer | Functional test (FAT, integration) |
| **SDS** (Software Design) | *How is it built?* | Developers | Unit / integration tests, code review |

**Which level is it?**
- It states a need without a solution → **URS**.
- A tester can check it by observing the system from outside → **FDS**.
- It names code, components, or a specific technical mechanism → **SDS**.

| | URS | FDS | SDS |
|---|---|---|---|
| Classes, threads, locks, libraries | ✗ | ✗ | ✓ |
| OPC UA concepts (session, subscription, monitored item) | Only if users care | ✓ | ✓ |
| Specific service calls (`ModifyMonitoredItems`) | ✗ | ✗ | ✓ |

---

## 2. Writing a requirement (one line)

We use **EARS** (Easy Approach to Requirements Syntax), the industry-standard set of sentence patterns for short, unambiguous requirements:

| Pattern | Template | Use when |
|---|---|---|
| Ubiquitous | The `<system>` shall `<response>`. | Always true |
| Event | **When** `<trigger>`, the `<system>` shall `<response>`. | Something happens |
| State | **While** `<state>`, the `<system>` shall `<response>`. | Something is ongoing |
| Unwanted | **If** `<problem>`, **then** the `<system>` shall `<response>`. | Errors and faults |
| Option | **Where** `<feature is present>`, the `<system>` shall `<response>`. | Optional features or configurations |

Patterns can be combined: *While `<state>`, when `<trigger>`, the `<system>` shall `<response>`.*

**Line rules**
- One sentence and one **shall**. Use **should** only for non-binding goals.
- About 30 words at most. If it's longer, split it or move a term into *Terms*.
- No `;`, no "and/or", no "etc.". A semicolon means two requirements.
- Numbers with units: "within 1 publishing interval", "≤ 300 ms", "max 100 items".
- No vague words: *fast, robust, user-friendly, gracefully, handle, support, without affecting*. Say what is measured.
- A list of values in one line is fine **only if they all pass or fail by the same test**. For example, "publishing interval, keep-alive count, or priority" is one line, but "add, remove, or modify" is three, because each action is tested separately.
- Use *Terms* for anything that would make lines long: define it once and use the short name.
- Rationale doesn't go in the line. If it's needed, put it in the group title or a decision in the Changelog.

---

## 3. Grouping related requirements

The standard is **hierarchical numbering**: a short **group heading** (the parent) with numbered one-line children under it. Do not join requirements with `;`.

```markdown
### FDS-SUB-01 Change subscriptions at runtime · from URS-DAQ-07
- **FDS-SUB-01.1** When a subscription is added, the device shall create it on the existing session without reconnecting.
- **FDS-SUB-01.2** When a subscription is removed, the device shall stop its notifications within 1 publishing interval.
```

- The **group heading** is a title, not a requirement. It names its parent (`· from URS-…`) and is verified when all its lines pass.
- Each **line** is atomic and testable. Only lines get tests.

**When to split a line**
- It has more than one action ("add, remove, or edit").
- It uses an ambiguous verb (*edit, manage, handle*). Ask "edit what, exactly?"
- It has an unmeasurable qualifier (*without affecting*). Ask what you would measure.
- Its parts are tested differently, or delivered separately.

When a group gets large (more than about 7 lines), or its lines fall into themes, make two groups.

---

## 4. Files and locations

| Level | Location | File | Template |
|---|---|---|---|
| URS | `docs/requirements/` | `<area>.urs.md` | `docs/templates/urs-template.md` |
| FDS | `src/<ProjectName>/docs/specs/` | `<feature>.fds.md` | `docs/templates/fds-template.md` |
| SDS | `src/<ProjectName>/docs/specs/` (next to its FDS) | `<feature>.sds.md` | `docs/templates/sds-template.md` |

- Names are kebab-case. Each FDS has one SDS, both in the project that owns the behavior.
- Each project's `docs/specs/README.md` lists its features (template: `docs/templates/specs-readme-template.md`).
- Every file has the same short sections: one-sentence intro, Terms, Requirements (or Design), Out of scope, Open questions, Changelog.
- **Keep files lean.** Every reader (human or agent) pays for every line:
  - A struck line keeps its ID with a short reason: `- ~~**FDS-SUB-01.3** …~~ Removed in 0.3.0 — replaced by 01.5.` The long story goes in the Changelog.
  - A resolved question shrinks to one line: `- ~~**Q-07**~~ Resolved in 0.4.0: <decision in ≤ 15 words>.`
  - Each Changelog entry is one line of at most about 40 words. It lists IDs, not explanations.
  - No coverage tables in specs. Coverage comes from `tools/spec-trace.py`.

---

## 5. IDs

| Level | Group | Line | Example |
|---|---|---|---|
| URS | — | `URS-<AREA>-<NN>` | `URS-DAQ-07` |
| FDS | `FDS-<AREA>-<NN>` | `FDS-<AREA>-<NN>.<n>` | `FDS-SUB-01.2` |
| SDS | — | `SDS-<AREA>-<NN>` followed by the FDS lines it implements | `SDS-SUB-04 (FDS-SUB-02.1, 02.2)` |

- `<AREA>` comes from the area register in `docs/requirements/README.md` (e.g. `DAQ`, `SUB`, `CON`, `SEC`).
- **IDs are permanent:** never renumber or reuse one. A new line gets the next free number.
- To remove a line, strike it through and add a reason: `- ~~**FDS-SUB-01.3** …~~ Removed in 0.3.0 — replaced by FDS-SUB-01.5.`

---

## 6. Traceability

```text
URS-DAQ-07 → FDS-SUB-03.1 → SDS-SUB-05 → test tagged FDS-SUB-03.1 / SDS-SUB-05
```

- **Up:** every FDS group names its URS parent, and every SDS line names the FDS lines it implements. An SDS line with no FDS parent is gold-plating.
- **Down:** every FDS line needs at least one SDS line and at least one test.
- **Tests carry the IDs,** so the trace to tests is never maintained by hand:

```csharp
[Fact]
[Trait("Requirement", "FDS-SUB-03.1")]
[Trait("Requirement", "SDS-SUB-05")]
public async Task Changing_subscription_A_does_not_interrupt_notifications_on_B() { /* ... */ }
```

`dotnet test --filter "Requirement=FDS-SUB-03.1"` runs exactly the tests for that line. `python3 tools/spec-trace.py <path>/<feature>` prints the coverage FDS → SDS → code comment → test, and lints the line rules (`--check` to lint only).

---

## 7. Workflow & status

1. **URS** is written with the customer or product owner, then approved.
2. **FDS** is written from the approved URS. Ambiguity is resolved here, in Open questions.
3. **SDS** is written from the approved FDS by the developers who implement it.
4. **Code and tests** are written from the SDS; tests are tagged with IDs.
5. **Verification** runs bottom-up: unit (SDS) → FAT / integration (FDS) → SAT / UAT (URS).

Status: `Draft` → `In Review` → `Approved` → `Implemented` → (`Deprecated`)

| Gate | Condition |
|---|---|
| → In Review | No `[BLOCKING]` or `[RAISE TO FDS]` questions; every line is traced up |
| → Approved | Signed off (§8); the parent document is `Approved` |
| → Implemented | Every line has a passing, tagged test |

**Changes come in batches.** Collect owner decisions, review findings, and implementation feedback first. Then update each affected level once, top-down (FDS → SDS → code), instead of one round per decision.

**Changes:** raise them at the highest affected level, follow the trace links down to find what else changes, bump versions, and add a Changelog line in each file. A design change that alters behavior visible from outside is an FDS change, not an SDS change.

---

## 8. Roles

| | Customer / PO | System engineer | Developer | Tester | AI agent |
|---|---|---|---|---|---|
| URS | **Writes, approves** | Supports | — | Reviews | `urs-writer` drafts |
| FDS | **Approves** | **Writes, approves** | Supports | Reviews | `fds-writer` drafts |
| SDS | — | **Approves** | **Writes** | — | `sds-writer` drafts |
| Review | — | ✓ | ✓ | ✓ | `spec-reviewer` checks |
| Code and tests | — | — | **Writes** | Verifies | `software-engineer` builds, `tester` verifies |
| `[BLOCKING]` decisions | **Decides** | Decides (technical) | — | — | ✗ Never |

---

## 9. Worked example — runtime subscription management

**`docs/requirements/data-acquisition.urs.md`**

```markdown
### Signal collection
- **URS-DAQ-07** Operators shall be able to change which signals are collected without interrupting collection of the other signals.
```

**`src/Company.Product.OpcUa/docs/specs/runtime-subscription-management.fds.md`**

```markdown
## Terms
- **Runtime change:** adding, removing, or modifying a subscription or monitored item on an active session.
- **Requester:** the user or system that asked for the runtime change.

## Requirements

### FDS-SUB-01 Change subscriptions at runtime · from URS-DAQ-07
- **FDS-SUB-01.1** When a subscription is added, the device shall create it on the existing session without reconnecting.
- **FDS-SUB-01.2** When a subscription is removed, the device shall stop its notifications within 1 publishing interval.
- **FDS-SUB-01.3** When a subscription's publishing interval, keep-alive count, lifetime count, priority, or publishing mode is changed, the device shall apply it without recreating the subscription.

### FDS-SUB-02 Change monitored items at runtime · from URS-DAQ-07
- **FDS-SUB-02.1** When monitored items are added, the device shall report their values within 1 publishing interval.
- **FDS-SUB-02.2** When monitored items are removed, the device shall stop reporting them within 1 publishing interval.
- **FDS-SUB-02.3** When a monitored item's sampling interval, queue size, deadband, or monitoring mode is changed, the device shall apply it without removing the item.

### FDS-SUB-03 Isolation · from URS-DAQ-07
- **FDS-SUB-03.1** While a runtime change is applied, the device shall keep delivering notifications of other subscriptions with no gap longer than 1 publishing interval.
- **FDS-SUB-03.2** While a runtime change is applied, the device shall not lose queued values of other subscriptions.
- **FDS-SUB-03.3** When a runtime change is applied, the device shall leave the settings of other subscriptions unchanged.
- **FDS-SUB-03.4** When runtime changes to different subscriptions are requested at the same time, the device shall apply all of them.

### FDS-SUB-04 Failures · from URS-DAQ-07
- **FDS-SUB-04.1** If the server rejects a runtime change, then the device shall report the server status code to the requester.
- **FDS-SUB-04.2** If the server rejects a runtime change, then the device shall keep the affected subscription in its previous state.
- **FDS-SUB-04.3** If some monitored items in one change are rejected, then the device shall keep the accepted items and report each rejected item. (see Q-01)

## Out of scope
- Transferring subscriptions between sessions — not needed by URS-DAQ-07.

## Open questions
- **Q-01** [BLOCKING] @product-owner — On partial rejection, keep the accepted items or roll back all? Default: keep accepted (FDS-SUB-04.3).
```

**`src/Company.Product.OpcUa/docs/specs/runtime-subscription-management.sds.md`**

```markdown
### Subscription lifecycle
- **SDS-SUB-01** (FDS-SUB-01.1) `SubscriptionManager` [PROPOSED] shall add subscriptions with `Session.AddSubscription` and `Subscription.Create()` on the existing session.
- **SDS-SUB-02** (FDS-SUB-01.2) `SubscriptionManager` shall remove subscriptions with `Session.RemoveSubscriptionAsync` without closing the session.
- **SDS-SUB-03** (FDS-SUB-01.3) Subscription settings shall be changed with `Subscription.Modify()` on the live subscription.

### Monitored items
- **SDS-SUB-04** (FDS-SUB-02.1, 02.2, 02.3) Monitored item changes shall be applied with `Subscription.ApplyChanges()`, never by recreating the subscription.

### Concurrency & errors
- **SDS-SUB-05** (FDS-SUB-03.1, 03.2, 03.4) Runtime changes shall be serialized per subscription with one `SemaphoreSlim` each, never per session.
- **SDS-SUB-06** (FDS-SUB-04.1, 04.3) Per-item `StatusCode`s shall be mapped to `DeviceError` values and returned to the requester.
- **SDS-SUB-07** (FDS-SUB-04.2, 04.3) Rejected items shall be removed from the client-side model, and accepted items shall be kept.
```

---

## 10. Common pitfalls

| Pitfall | Instead |
|---|---|
| `A; B; C` in one line | One line each, under a group heading |
| A paragraph of explanation under a requirement | A *Terms* entry, or a decision in the Changelog |
| Design in the FDS ("uses `ModifyMonitoredItems`") | Describe the observable behavior; put the mechanism in the SDS |
| An SDS line that adds behavior | Raise it as `[RAISE TO FDS]` |
| Renumbering after a split | Keep the IDs; new lines get the next free number |
| Testing the group heading | Test the lines; the group passes when all its lines pass |
