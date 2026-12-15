# Integration test plan — OPC UA device service

As of 2026-12-15. Status: Draft. Owner decisions of 2026-12-15 applied (see *Decisions*).

## Goal

Prove each FDS line of [`opc-ua-device.fds.md`](../src/Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md) against real dependencies, by watching the service from outside. Today 187 of 208 live FDS lines have tagged tests, but nearly all of them run against fakes (`FakeOpcUaConnection`, `FakeTagValuePublisher`). Only 2 test classes use a real broker, and no test uses a real OPC UA server. This plan closes that gap. It is the FAT / integration step of the V-model in [`way-of-working-specifications.md`](way-of-working-specifications.md), and it builds the fault-injection item of [`quality-evidence-plan.md`](quality-evidence-plan.md), Workstream 3.

The OPC UA side is detailed case by case in [`opc-ua-integration-test-plan.md`](opc-ua-integration-test-plan.md).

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

## CI

`.github/workflows/build.yml` builds the solution but runs no tests today.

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
- **tester:** after each engineer run, checks that every T2 test proves its FDS line from outside (no fakes inside the service, correct tags, assertions on the FDS number). It runs both test projects. Testcontainers starts the containers from `dotnet test`, which the tester's Bash allowlist already permits, provided the tester's environment can reach Docker.
- **spec-reviewer:** not needed for this work.

## Phases

The next phase starts when the previous phase's gate passes. Each phase is one software-engineer run, then one tester run. FDS or SDS fixes found in a phase are collected and done in one writer run at the start of the next phase.

1. **Rig.**
   - Create the integration project, and move the 2 existing integration classes.
   - Add the Testcontainers fixtures (RabbitMQ, OPC PLC, Toxiproxy), the test client, the appsettings fixture, and the observers.
   - First cases: IT-OPC-01, 02, 30, 50.
   - Spike the risks listed in the OPC UA plan.
   - Gate: green in CI on a PR, and the spike results recorded in the OPC UA plan.
2. **Happy paths:** OPC UA plan sections A, C, D, F, I. Gate: those cases pass.
3. **Failure paths:** sections B, E, G, H, J. Gate: those cases pass, and the first bugs found are logged (Quality evidence plan, Workstream 3).

Container tests, the ManagementService stub, an own OPC UA test server, and load tests come later. Each gets its own plan update when it is needed.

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
