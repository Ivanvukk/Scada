# Integration test plan — OPC UA device service

As of 2026-12-17. Status: Draft. Owner decisions of 2026-12-15 applied (see *Decisions*). Phases 1–4 done. Phase 5 built (stub and container tests, 2026-12-17). Owner placed the last 13 lines on 2026-12-17. IT-SVC-24, IT-OPC-56, and IT-OPC-57 pass (full suite 129/129, 2026-12-17). Gate open: a green CI run on GitHub.

## Goal

Prove each FDS line of [`opc-ua-device.fds.md`](../src/Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md) against real dependencies, by watching the service from outside. Today 187 of 208 live FDS lines have tagged tests, but nearly all of them run against fakes (`FakeOpcUaConnection`, `FakeTagValuePublisher`). Only 2 test classes use a real broker, and no test uses a real OPC UA server. This plan closes that gap. It is the FAT / integration step of the V-model in [`way-of-working-specifications.md`](way-of-working-specifications.md), and it builds the fault-injection item of [`quality-evidence-plan.md`](quality-evidence-plan.md), Workstream 3.

The OPC UA side is detailed case by case in [`opc-ua-integration-test-plan.md`](opc-ua-integration-test-plan.md).

## Done when

Integration testing of the OPC UA device service is closed when every live FDS line is in one of three states, and the owner has accepted every entry in the two lists below:

- **System-tested:** at least one passing `[Trait("Category", "System")]` test, or a container test, cites the line, and that test is green in CI on GitHub.
- **Unit-only:** listed in *Unit-only lines*, with a reason.
- **Deferred:** listed in *Deferred lines*, with a reason and the test set-up that will cover it later.

Status on 2026-12-17 (phase 5 checkpoint, owner placement of the last 13 lines applied):

- 217 live FDS lines (14.24 added in FDS 0.24.0).
- 170 System-tested: 167 by System tests, plus 07.5, 20.6, and 22.2 by container tests only.
- Full suite 129/129 on the laptop, 2026-12-17. Second clean run: CI on GitHub.
- 38 unit-only (accepted): the 28 of 2026-12-16, plus 10.2, 10.3, 10.4, 10.8, 10.9, 10.10, 10.11, 14.24, 15.13, 20.11.
- 9 deferred (accepted): the 8 of 2026-12-16, plus 08.8.
- 16.21 (IT-SVC-24), 14.21 (IT-OPC-56), and 14.23 (IT-OPC-57) are among the System-tested lines. IT-OPC-56 found that standard OPC UA structures were published Bad; fixed by SDS-OPC-343 … 348.

`spec-trace.py` shows the System count. Lines covered only by container tests (07.5, 20.6, 22.2) are added by hand. The two lists are kept here by hand.

## Test projects

Unit tests and integration tests live in separate projects. A developer can then run the unit tests in seconds, with no Docker.

**`tests/Scada.OpcUaDeviceService.Tests`** (exists): unit tests.

- No network, no Docker, and no real clock. Uses fakes and `FakeTimeProvider`.
- Runs on every build.
- `dotnet test tests/Scada.OpcUaDeviceService.Tests`
- The 2 existing classes with `[Trait("Category", "Integration")]` (`RabbitMqTagValuePublisherIntegrationTests`, `DeviceStatePublisherIntegrationTests`) move to the integration project.
- The 1 existing `Performance` test stays here for now, excluded from CI with `--filter "Category!=Performance"`.

**`tests/Scada.OpcUaDeviceService.IntegrationTests`** [PROPOSED]: integration tests.

- Starts its own containers with Testcontainers for .NET: RabbitMQ, Microsoft OPC PLC, and Toxiproxy. Needs Docker, but nothing started by hand.
- Holds both tiers, told apart by the `Category` trait:
  - **`Integration`** (tier 1, component): one adapter class against one real dependency, for example `OpcUaConnection` against OPC PLC. Proves SDS lines, plus FDS lines whose assertion is visible from outside.
  - **`System`** (tier 2, black box): the real service host, configured from outside and observed from outside. Proves FDS lines only.
- Containers are shared per xUnit collection through fixtures. Each test uses its own device ID, queues, and PKI folder.
- `dotnet test tests/Scada.OpcUaDeviceService.IntegrationTests`, or `--filter "Category=System"` for tier 2 only.

Both projects use the same `[Trait("Requirement", "<ID>")]` tags, so `spec-trace.py` counts both.

## Configuration source for tests

The service has two configuration sources (FDS-OPC-01.6, 01.7, SDS-OPC-04):

- **Production:** ManagementService over HTTPS.
- **Development:** the `Device` and `Tags` sections of appsettings, through `AppSettingsDeviceConfigurationProvider`.

Integration tests run the host in **Development** and give it a per-test JSON file with `Device`, `Device:Settings`, and `Tags`. No ManagementService and no stub are needed. Rules:

- Each test runs with its own empty content root, so the shipped `appsettings*.json` files are not loaded. Configuration arrays merge by position, so the 2 tags in `appsettings.Development.json` would leak into tests with fewer tags. The test's JSON file therefore sets every setting the test relies on, including `Logging`.
- Configuration change tests edit the JSON file, then send the configuration change message over the broker. The provider reads `IConfiguration` again on reload.
- A reload failure is made by removing the `Device` section from the file, because the provider then throws.
- FDS lines that only hold in production wait for a ManagementService stub: 01.2, 01.6, and 19.7. They are listed as deferred in the coverage report. The stub is built when those lines, or ManagementService itself, are tested.

## Test rig

Each part is [PROPOSED] until built.

- **OPC UA server: Microsoft OPC PLC** (`mcr.microsoft.com/iotedge/opc-plc`, the image in `docker-compose.yml`), started by Testcontainers. It is configured by command-line options:
  - security modes offered
  - default user and password
  - anonymous, user name, or certificate login switched off
  - its own certificate store and extra DNS names
  - a user-defined node file with the test address space
  - slow and fast changing nodes
- **Test client:** a second OPC UA client in the test process, using the same SDK. It drives OPC PLC: it writes values (and status codes and timestamps, where OPC PLC allows), reads values back after a service write, subscribes to see the order of writes, and reads the server diagnostics nodes.
- **Fault proxy: Toxiproxy** in a container, between the service and OPC PLC, and between the service and RabbitMQ. It can cut or reset connections, add latency, or stop traffic while keeping the connection open (server silence). Stopping and starting the OPC PLC container behind the proxy simulates server loss without changing the port the service uses.
- **Broker:** RabbitMQ in a container. A test consumer reads value-changed and device state messages. Write requests and start and stop commands are sent to `scada.device.{id}` and `scada.device.{id}.write` (ADR-0002).
- **Observers.** The test may *add* these to the host, but it never replaces a service component:
  - a logger provider that captures structured log entries
  - an in-memory metrics exporter
  - HTTP calls to the health endpoints
- **Time.** Real time, with short settings. Lines with long periods stay unit-only on `FakeTimeProvider`.
- **Own OPC UA test server:** not now (owner decision 2026-12-15). Cases that OPC PLC cannot run are listed as deferred in the OPC UA plan. They are revisited when an own test server is built.

## What will be tested

One entry per FDS group. **T2** = system test, **T1** = component integration, **Unit** = stays unit-only. The OPC UA plan lists the cases.

- **01 Configuration loading:** T2 for 01.1, 01.3, 01.4, 01.5, and 01.7, from appsettings. 01.2 and 01.6 are deferred until the stub exists.
- **02 Settings validation, 03 Defaults:** Unit for the rules. T2 for one invalid setting, which leads to Misconfigured.
- **04 Credentials:** T2. UserName credentials come from the secret store. A missing or incomplete credential leads to Misconfigured.
- **05 Runtime configuration and control:** T2. Edit the appsettings file, then send configuration, start, and stop messages over the broker.
- **06 Connection and session:** T2, with Toxiproxy for loss and refusal, and an OPC PLC container stop for server loss.
- **07 Application certificate:** T2 for creation and contents. 07.5 waits for the container tests. 07.6–07.8 are Unit.
- **08 Server trust:** T2 with OPC PLC certificate variants, where OPC PLC accepts a given certificate. Otherwise deferred.
- **09 Authentication:** T2 for anonymous, user name, rejected user, and bad PKCS#12 file. Certificate login only if OPC PLC supports it.
- **10 Data acquisition:** T2 for the subscription and the first value. T1 for requested sampling interval, queue size, and policy, because OPC PLC does not expose them per monitored item.
- **11 Tag errors, 12 Quality and timestamps, 14 Conversion:** T2 against nodes in the OPC PLC node file.
- **13 Change filtering:** Unit.
- **15 Publishing:** T1 (exists) and T2, including a broker outage through Toxiproxy.
- **16 Writing:** T2 for writes, rejections, and arrival order. Late results use Toxiproxy latency.
- **17 Device state, 18 Reporting:** T2, driven by the faults above.
- **19 Error handling:** T2 for 19.3–19.6. 19.1, 19.2, and 19.7 are driven by the configuration source: 19.1 and 19.2 run from appsettings, and 19.7 waits for the stub.
- **20 Logging and health, 21 Metrics:** T2.
- **22 Deployment and performance:** later. Not part of this plan yet (see D-6).
- **23 Bad quality on loss and stop:** T2. Silence through Toxiproxy.
- **24, 25 Insecure setting warnings:** T2.

## Test rules

- One test proves one behaviour. Name it after the FDS behaviour, not after a method.
- Tier 2 tests carry FDS IDs only. Every test also carries `[Trait("TestCase", "IT-OPC-nn")]` when it implements a case of the OPC UA plan.
- Wait on conditions with a deadline, never with a bare `Task.Delay`. The deadline is the FDS limit where one exists, otherwise 5 s.
- Timing lines (within 1 s, within 3 s) assert the FDS number itself.
- No real secrets. Test certificates and passwords are generated at test start.
- On failure, the output includes the service log of that test, and the OPC PLC container log.
- Shared proxies: IT-SVC-22, 24, 42, and 43 switch off Toxiproxy links that other tests also use. This is safe only while the System and Container collections never run at the same time, which is the case today. Keep it that way, or give these tests their own proxies (owner note, 2026-12-17).

## CI

`.github/workflows/build.yml` builds the solution, checks the spec trace, runs every unit test project, then runs the integration project (System, Integration, and Container tests). Job limit 40 min (2026-12-17).

- **Every PR:**
  - unit tests
  - integration tests (both categories) on the Linux runner, which has Docker
  - `spec-trace.py --check`
- **Nightly:** later, once fault scenarios outgrow the PR time budget of 10 min.
- **Performance:** later (see D-6).

## Who does what

- **Owner (you):** decides open points, approves this plan, and decides about FDS wording when a test shows that a line cannot be tested as written.
- **Main session (Claude):** briefs the agents, and runs `spec-trace.py` and `spec-map.py`. Edits the CI workflow and `tools/` (D-5) when you ask, because `.github/` and `tools/` are outside the software-engineer's write access. Keeps both plans current.
- **fds-writer:** only when testing shows an FDS line is ambiguous or untestable. Those findings are batched.
- **sds-writer:** only when the rig needs a product change, for example a configuration hook. Test design stays in the plans and the test code.
- **software-engineer:** builds the integration project and rig, moves the 2 existing integration classes, and writes the T1 and T2 tests, each tagged. Reports `[RAISE TO SDS]` or `[RAISE TO FDS]` for defects or gaps found.
- **tester:** at each checkpoint (a phase gate, or after two or three feature runs), checks that every T2 test proves its FDS line from outside (no fakes inside the service, correct tags, assertions on the FDS number). It runs both test projects. Testcontainers starts the containers from `dotnet test`, which the tester's Bash allowlist already permits, provided the tester's environment can reach Docker.
- **spec-reviewer:** not needed for this work.

## Phases

The next phase starts when the previous phase's gate passes. Each phase is split into feature runs: one software-engineer run per feature (one SDS group, or one coherent set of test cases), each running its unit tests and the integration tests it touches. At the phase gate, or after two or three features, the full integration suite runs twice and one tester run follows (owner decision 2026-12-16, after the phase 4 runs proved too large). FDS or SDS fixes found in a phase are collected and done in one writer run at the start of the next phase.

1. **Rig** — done 2026-12-15 (commit 46a8557). IT-OPC-01, 02, 30, 50, with 13 FDS lines System-tested.
2. **Spec batch**, approved by the owner on 2026-12-16:
   - FDS: FDS-OPC-14.16 (new), publish an empty localized text as an empty string (owner decision).
   - SDS: SDS-OPC-305 (empty localized text), 306 (host name check on), 307 (subscription lifetime count).
   - Owner decision on SDS Q-32: state changes while the broker is down are dropped, not published later. FDS-OPC-18.2 and 18.3 apply only while connected to the broker (FDS 0.17.0). SDS-OPC-303 and 304 are struck.
3. **Happy paths:**
   - The product fixes of the spec batch.
   - The tester's phase 1 findings 1–6.
   - OPC UA plan sections A, C, D, F, I.
   - IT-SVC sections K and L.
   - Gate: those cases pass, and CI is green on GitHub.
4. **Failure paths:**
   - OPC UA plan sections B, E, G, H, J, and the T1 cases.
   - IT-SVC sections M, N, O, P.
   - Gate: those cases pass, and the first bugs found are logged (Quality evidence plan, Workstream 3).
5. **Stub and containers:** the ManagementService stub and the container tests for the lines in *Deferred lines*. Gate: *Done when* holds.

Load tests and an own OPC UA test server come later, under their own plan updates.

## Unit-only lines

Accepted by the owner on 2026-12-16. Each line is fully covered by unit tests, and a system test would add nothing that the unit tests and the end-to-end cases do not already show.

- **FDS-OPC-02.1–02.8, 02.12, 02.13 (settings validation):** pure rules on the settings. One invalid setting is shown end to end in IT-SVC-08.
- **FDS-OPC-03.1–03.5, 03.8 (defaults):** pure rules. Every system test sets all settings explicitly, so a default never shows from outside.
- **FDS-OPC-07.6, 07.7, 07.8 (certificate validity and expiry):** periods of 12 months, 7 days, and 30 days. These need `FakeTimeProvider`.
- **FDS-OPC-13.1–13.6 (change filtering):** a matrix of cases on values. The end-to-end path is shown in IT-OPC-34.
- **FDS-OPC-14.6, 14.15 (scaling outside the raw range, partial ranges):** arithmetic and a rule shown end to end in IT-OPC-53 and IT-OPC-42.
- **FDS-OPC-19.6 (one failing value does not stop the others):** a value cannot be made to fail from outside without replacing a service component.

Added by the owner on 2026-12-17:

- **FDS-OPC-10.2, 10.3, 10.8, 10.10 (requested and revised subscription settings):** OPC PLC does not show the revised values from outside. Integration tests against OPC PLC check the values the OPC UA client library reports as accepted (IT-OPC-31, 32, 33).
- **FDS-OPC-10.4 (Bad on reconnect):** a reconnect always publishes Bad first, so a system test cannot fail for this line.
- **FDS-OPC-10.9, 10.11 (revised discard policy):** OPC PLC reports no revised discard policy.
- **FDS-OPC-15.13 (value queue of 100,000):** the fixed capacity shows only through the test-only override of SDS-OPC-332.
- **FDS-OPC-20.11 (structure type that fails to load):** OPC PLC has no structure type that fails to load.
- **FDS-OPC-14.24 (Warning for a structure that cannot be converted):** no OPC PLC structure fails to convert since SDS-OPC-343.

## Deferred lines

Accepted by the owner on 2026-12-16, with the ManagementService stub and the container tests inside the closing scope (phase 5).

- **Performance** (outside the closing scope, D-6): FDS-OPC-22.4, 22.5, 22.6, 22.8, 22.10, 22.11.
- **Own OPC UA test server** (outside the closing scope, D-2):
  - FDS-OPC-09.3: user certificate login, IT-OPC-22.
  - FDS-OPC-23.10: the server revises the keep-alive.
  - FDS-OPC-08.8: revoked server certificate, IT-OPC-14. OPC PLC 2.15.16 will not start with a CA-signed certificate (added by the owner on 2026-12-17).

The ManagementService stub lines (01.2, 01.6, 19.7) and the container lines (07.5, 20.6, 22.2) were deferred until phase 5. They are now System-tested (sections Q and R).

## Service-level test cases

Cases for FDS lines that do not show on the OPC UA interface: the broker side, device state reporting, metrics, logging, error handling, and Misconfigured. They use the same rig, rules, and standard device settings as [`opc-ua-integration-test-plan.md`](opc-ua-integration-test-plan.md). The broker link runs through Toxiproxy (`ServiceBrokerUri`), so a test can delay or cut it. IDs are permanent.

### K. Startup and configuration

**IT-SVC-01 Startup state and configuration from appsettings** — Done (phase 3)
- FDS: 01.1, 01.7, 17.1
- Steps: start the service with 3 tags.
- Pass:
  - The first state-change log entry starts from Stopped.
  - All 3 tags from the test's JSON file publish values.
- Note: also tag every other System test with 01.1 and 01.7, because every test relies on them.

**IT-SVC-02 One device per instance** — Done (phase 3)
- FDS: 22.1
- Steps: start 2 service instances with different device IDs and different tags, on the same broker.
- Pass: each instance publishes state messages for its own device ID only, and values for its own tags only.

**IT-SVC-03 Maximum tag count** — Done (phase 3)
- FDS: 22.9
- Setup: 1,000 active tags on 1,000 nodes.
- Pass:
  - Connected.
  - The first value of each of the 1,000 tags is published within 10 s of Connected.

### L. Credentials

**IT-SVC-04 Credential not taken from the device settings** — Done (phase 3)
- FDS: 04.2
- Setup: authentication UserName. The user name and password are placed in `Device:Settings`, and the secret store is empty.
- Pass: Misconfigured, with an error naming the missing credential item.

**IT-SVC-05 Credential not written to disk** — Done (phase 3)
- FDS: 04.4
- Steps: run the user name case (IT-OPC-21) to Connected, then stop.
- Pass: no file under the content root or the PKI folder contains the password, searched as UTF-8 and as UTF-16.

### M. Misconfigured and load failures

All cases change the test's JSON file while the service runs. The service reads the configuration again after each reconnect period while Misconfigured (FDS-OPC-17.21).

**IT-SVC-08 Invalid settings** — Done (phase 4)
- FDS: 17.8, 19.2, 19.3
- Setup: publishing interval 0.
- Pass:
  - Misconfigured.
  - No session on OPC PLC.
  - The validation is retried after each reconnect period (log entries 500 ms ± 250 ms apart).
  - The host stays running.

**IT-SVC-09 Valid configuration loaded while Misconfigured** — Done (phase 4)
- FDS: 17.18, 17.21
- Steps: start with publishing interval 0, then fix it in the JSON file.
- Pass: Connecting within 1 reconnect period (+ 500 ms), then Connected.

**IT-SVC-10 Valid configuration loaded while Misconfigured and stopped** — Done (phase 4)
- FDS: 17.19
- Steps: start with publishing interval 0, send a stop command, then fix the JSON file.
- Pass: Stopped, and no session.

**IT-SVC-11 Disabled device loaded while Misconfigured** — Done (phase 4)
- FDS: 17.20
- Steps: start with publishing interval 0, then fix it and disable the device.
- Pass: Stopped, and no session.

**IT-SVC-12 Configuration cannot be loaded at start** — Done (phase 4)
- FDS: 17.23, 19.1, 19.3
- Setup: no `Device` section in the JSON file.
- Pass:
  - Faulted.
  - Load attempts are 5000 ms (± 500 ms) apart, because no configuration was ever loaded.
  - The host stays running.
  - After the `Device` section is added, Connected.

**IT-SVC-13 Load failure after a loaded configuration** — Done (phase 4)
- FDS: 19.1
- Setup: reconnect period 1000 ms.
- Steps: connect, then remove the `Device` section and send a device configuration change message.
- Pass: load attempts are 1000 ms (± 250 ms) apart, the reconnect period of the last loaded configuration.

### N. Device state reporting

**IT-SVC-15 State change logged and published** — Done (phase 4)
- FDS: 18.1, 18.2
- Steps: connect, then disable the OPC PLC proxy.
- Pass:
  - Every state change is logged with the previous and the new state.
  - While the broker link is up, every state change has a state message within 1 s.

**IT-SVC-17 No state changes published from a broker outage** — Done (phase 4)
- FDS: 18.2, 18.3
- Steps:
  1. Connect.
  2. Disable the broker link.
  3. Disable the OPC PLC proxy, so the state changes during the outage.
  4. Enable the OPC PLC proxy, and wait for Connected in the log.
  5. Enable the broker link.
- Pass:
  - After the broker is back, no state message carries a state other than Connected (Reconnecting and Faulted no longer occur on a lost connection).
  - The current state, Connected, arrives within 1 s (+ 200 ms) of the broker link coming back.
- Owner decision of 2026-12-16: state changes during a broker outage are not published later (FDS 0.17.0, Out of scope).

**IT-SVC-16 Periodic state message** — Done (phase 4)
- FDS: 18.3
- Steps: stay Connected for 10 s.
- Pass: no gap between state messages is longer than 1 s (+ 200 ms).

### O. Publishing and the broker

**IT-SVC-20 Value published on change** — Done (phase 4)
- FDS: 15.1
- Steps: change one value 5 times.
- Pass: 5 value-changed messages, in order.

**IT-SVC-21 Slow broker acknowledgements** — Done (phase 4)
- FDS: 15.4 (traits also 01.1, 01.7)
- Setup: a 10 s latency toxic on the broker link. One tag changes every 100 ms. The test device sets `QueueSize` 10 and scan rate 25 ms, so the server keeps every change.
- Pass: no missing value: consecutive source timestamps of the published values are at most 150 ms apart.

**IT-SVC-22 Current values after a broker outage** — Done (phase 4)
- FDS: 15.8, 20.8
- Steps: connect with 5 tags, disable the broker link for 5 s, then enable it.
- Pass:
  - After the broker is back, the current value of every tag is published, including tags that did not change.
  - Exactly 1 log entry at severity Error for the outage.

**IT-SVC-23 Value queue overflow** — Done (phase 4)
- FDS: 15.9, 15.10, 15.11, 15.12
- Setup: value queue capacity 100 (test-only override). A 10 s downstream latency toxic on the broker link for 6 s while 5 tags change every 100 ms. (A broker outage drops values before the queue, SDS-OPC-238, so it cannot fill the queue.)
- Steps: wait until more than 100 values are queued, then remove the toxic.
- Pass:
  - The published values after recovery are the newest ones, so the oldest were discarded.
  - Exactly 1 Warning naming the device when the discarding starts.
  - No further entries about discarded values during the episode.
  - 1 Warning at the end with the number of discarded values (SDS-OPC-330 ends the episode without a new write).
- "The newest values are published" is proven by tag 0 publishing its next-to-last value, which only a drop-oldest queue delivers. The capacity of 100 is passed by a test-only override in code (SDS-OPC-332). The service itself has a fixed 100,000 (FDS-OPC-15.13).

**IT-SVC-24 Write requests after a broker outage** — Done (phase 5)
- FDS: 16.21
- Steps: connect, disable the broker link for 5 s, then enable it. Then send a write request every 1 s.
- Pass: a write request is applied on the server within 30 s of enabling the link.

### P. Logging and metrics

**IT-SVC-25 Every error is a structured log entry** — Done (phase 4)
- FDS: 20.2
- Steps: run IT-SVC-08 and IT-OPC-41.
- Pass: every captured Error entry has a message template and the device name as a property.

**IT-SVC-26 Metrics** — Done (phase 4)
- FDS: 21.1, 21.2, 21.3, 21.4
- Steps: connect with 3 changing tags for 5 s, then cause 1 error with an unknown node.
- Pass:
  - The device state metric shows Connected.
  - The published-values counter equals the number of value-changed messages received.
  - The publish latency metric has values.
  - The error count is ≥ 1.

### Q. Configuration from ManagementService (phase 5, stub)

All cases run the host in Production, with `ManagementService:BaseUrl` set to a stub: a Kestrel HTTPS server in the test process that serves the ADR-0002 section 5 document at `GET /api/devices/{id}/configuration`. The stub's self-signed certificate is added to the user's .NET trust store while it runs, so the service validates it the same way as in production (owner decision 2026-12-17: stub, not the real ManagementService).

**IT-SVC-30 Configuration over HTTPS** — Done (phase 5)
- FDS: 01.2
- Setup: the stub serves device "Svc30" with 2 tags. The JSON file has no `Device` section and no tags. `Device:Id` is set as `Device__Id` would set it.
- Pass:
  - Connected, and both tags publish a Good value.
  - OPC PLC lists the session `Scada.Svc30`.
  - The stub received the request for that device id.

**IT-SVC-31 No other configuration source in production** — Done (phase 5)
- FDS: 01.6
- Setup: the JSON file has a `Device` section with the same id but the name "Svc31Local", and a tag the stub does not serve.
- Pass:
  - Connected, and the stub's tag publishes Good.
  - For 2 s more, the local tag publishes nothing.
  - No session `Scada.Svc31Local`, and no log entry with that device name.

**IT-SVC-32 ManagementService does not answer within 5000 ms** — Done (phase 5)
- FDS: 19.7, 17.23
- Setup: the stub delays its answer by 7 s.
- Pass, measured from the time the stub received the request:
  - The Error entry for the failed load comes between 4500 ms and 6000 ms.
  - Faulted within 6000 ms.
  - The logged exception shows the HttpClient timeout.

**IT-SVC-33 Configuration address not https** — Done (phase 5)
- FDS: 01.2, 17.23 (SDS-OPC-296)
- Setup: the stub's address with the scheme http.
- Pass: an Error entry for the failed load, Faulted, and the stub received no request.

### R. Container tests (phase 5)

Category `Container`. A fixture builds the image once per run with `dotnet publish -t:PublishContainer` (about 12 s, 105 MB), starts it on the rig's Docker network, and removes it at the end. The container reaches OPC PLC through the Toxiproxy alias `proxy` and the broker as `rabbitmq:5672`. Configuration comes from environment variables and a copied `appsettings.Development.json`.

**IT-SVC-40 Runs as a container image** — Done (phase 5)
- FDS: 22.2 (SDS-OPC-155, 245)
- Pass: Connected on the broker within 60 s, then a Good value for the tag within 5 s.

**IT-SVC-41 Same certificate after the container is re-created** — Done (phase 5)
- FDS: 07.5 (SDS-OPC-49, 50, 342)
- Setup: a named volume on `/home/app` (owned by the image's non-root `app` user) and host name `opcua-device-it41`.
- Steps: start, read the client certificate thumbprint from OPC PLC's session security diagnostics, remove the container, create a new one with the same volume and host name.
- Pass: the same thumbprint.

**IT-SVC-42 Exit code 0 when the session close fails** — Done (phase 5)
- FDS: 19.4, 19.5
- Steps: wait for Connected, set the silence toxic, then `docker stop --time 30`.
- Pass: exit code 0, and an Error entry for the failed session close.
- Shutdown with a silent server takes about 11 s, so the test uses a 30 s stop grace period, as the shipped Compose file does (SDS-OPC-341).

**IT-SVC-43 Health probe in the image** — Done (phase 5)
- FDS: 20.6 (SDS-OPC-339)
- Steps: run `Scada.HealthProbe` inside the running service container with `docker exec`.
- Pass: exit code 0 while the service is healthy.
- The Compose file itself (health check on the probe, nothing on `/health/ready`, stop grace 30 s, volume, host name) is checked by unit tests that read `deploy/opcua-device-service/compose.yaml`.

## Decisions

Owner decisions of 2026-12-15:

- **D-1 Container start:** Testcontainers for .NET.
- **D-2 Own OPC UA test server:** not yet. Test against Microsoft OPC PLC. Cases OPC PLC cannot run are deferred.
- **D-3 Separate project:** yes. `Scada.OpcUaDeviceService.IntegrationTests` holds tier 1 and tier 2. The unit project has no Docker dependency.
- **D-4 Run on every PR:** yes.
- **D-5 Tier in the trace report:** yes. Extend `tools/spec-trace.py` to show, per FDS line, whether it has a System test, or that it is unit-only or deferred. This is done in phase 1, by the main session.
- **D-6 Performance:** no performance testing yet.

Added by this plan:

- **Configuration source:** tests use the Development appsettings source. A ManagementService stub is built only when its lines are tested.

Owner decisions of 2026-12-16:

- **Unit-only and deferred lists:** accepted. The ManagementService stub and the container tests are inside the closing scope.
- **FDS-OPC-14.13:** an empty localized text is published as an empty string.
- **Spec batch (phase 2):** approved, although the FDS and the SDS are In Review.
