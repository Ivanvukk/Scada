# OPC UA integration test plan — OPC UA device service

As of 2026-12-17. Status: Draft. This plan details the OPC UA side of [`integration-test-plan.md`](integration-test-plan.md): the tests that put the service in front of a real OPC UA server, Microsoft OPC PLC. It cites lines of [`opc-ua-device.fds.md`](../src/Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md) (version 0.21.0). Phases 1–4 are done (phase 4 checkpoint 2026-12-17): no case is skipped any more.

## Scope

In scope: every FDS line whose behaviour shows on the OPC UA interface. These are connection, session, security, trust, authentication, subscription, monitored items, value and status mapping, writing, server loss, and the device states and warnings they cause.

Out of scope here:

- Broker-only behaviour, such as FDS-OPC-15.4 and 15.8–15.12. It is covered in the general plan.
- Rules that need no server and are fully covered by unit tests: settings validation (02.1–02.8), defaults (03), change filtering (13), and scaling arithmetic (14.3, 14.6, 14.8).
- Long time periods, which stay unit-only on `FakeTimeProvider`: 07.6, 07.7, and 07.8.
- Production-only configuration lines (01.2, 01.6, 19.7), which wait for the ManagementService stub.
- Performance (22.x), which comes later.

## Case status

Every case has one of these statuses:

- **Done (phase n):** built, and passing in the full suite.
- **Ready:** runs on OPC PLC as written.
- **Verify:** depends on an OPC PLC capability that phase 1 checks. If the check fails, the case becomes Deferred, or moves to tier 1, and this plan records why.
- **Deferred:** needs an own OPC UA test server, the ManagementService stub, or the container tests. The case keeps its ID.

## Test set-up

### Parts

- **Service under test:** the real host from `OpcUaDeviceServiceHost.CreateBuilder(args)`, in the test process, with environment Development. Configuration comes from a per-test JSON file with `Device`, `Device:Settings`, `Tags`, and `Logging` (FDS-OPC-01.7). The broker URI is passed in memory (SDS-OPC-248). The test may *add* a logger provider and a metrics exporter, but it never replaces a service component.
- **Content root:** each test gets its own empty content root, so the shipped `appsettings*.json` files are not loaded. Configuration arrays merge by position, so the 2 tags in `appsettings.Development.json` would leak into any test with fewer tags.
- **OPC PLC:** container `mcr.microsoft.com/iotedge/opc-plc`, with a pinned tag [PROPOSED], started by Testcontainers. Options are listed below.
- **Toxiproxy:** a container on the same Docker network. The service connects to Toxiproxy, and Toxiproxy forwards to OPC PLC by its network alias. Toxics used:
  - **Down:** disable the proxy, so the connection is refused and the open one is reset.
  - **Silence:** a `timeout` toxic with timeout 0, which keeps the connection open and drops all data.
  - **Latency:** add a fixed delay upstream.
- **Test client:** a second OPC UA client in the test process (same SDK). It connects to OPC PLC directly. It sets values, reads back the values the service wrote, subscribes to a node to see the order of writes, and reads diagnostics.
- **RabbitMQ:** a container. A test consumer reads value-changed and device state messages. Write requests and start, stop, and configuration change messages are sent per ADR-0002.
- **PKI:** a new temporary folder per test for `OpcUa:PkiRoot`.

### OPC PLC options

Image `mcr.microsoft.com/iotedge/opc-plc:2.15.16`, checked in phase 1. Options marked † exist on this image but are not used by a test yet.

- `--pn=50000`: port.
- `--ut`: offer security mode None as well as Sign and SignAndEncrypt.
- `--aa`: auto-accept the service's certificate. Trust on the *server* side is not under test.
- `--cdn=toxiproxy`: the Toxiproxy alias as the only extra DNS name. Do not add `localhost`, and do not use `--ph`. OPC PLC advertises every `--cdn` name, and with `localhost` the client keeps the advertised port 50000 and bypasses the proxy (spike 1).
- `--du`, `--dc`: the default user name and password, for user name login.
- `--au`, `--ac`: the admin user name and password. Only the admin user may read the diagnostics arrays.
- `--daa`: switch anonymous login off. † `--dua` and `--dca` switch user name and certificate login off.
- `--af`, `--pk`: test-made server certificates (IT-OPC-14, 15).
- † `--ap`, `--at`, `--cp`: certificate store options.
- `--nf=/config/nodes.json`: the test address space below.
- `--fn=5 --fr=1`: 5 fast nodes changing every 1 s, for "values flowing" checks.
- There is no `--ctb` option. Boiler options exist only as `--b2*`.

### Standard device settings

Every test uses these values unless it says otherwise:

- Endpoint URL: `opc.tcp://127.0.0.1:<Toxiproxy mapped port>`
- Security mode: SignAndEncrypt
- Authentication mode: None
- Auto-accept: off. OPC PLC's certificate is copied to `{PkiRoot}/trusted` before start. The JSON file sets auto-accept to false explicitly, because `appsettings.Development.json` sets it to true.
- Publishing interval: 100 ms
- Session timeout: 10000 ms
- Reconnect period: 500 ms
- Silence limit: 1500 ms
- Tags: scan rate 100 ms and deadband 0, enabled, type Input unless the test says Output

### Test address space

Defined in `Rig/nodes.json` for OPC PLC's `--nf` option. The nodes appear in namespace `http://microsoft.com/Opc/OpcPlc/`, and the fixture resolves its index at start.

- `Scalar.<Type>`: one read-write node per type: Boolean, SByte, Byte, Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double, String, DateTime, LocalizedText. All 14 work.
- `ReadOnly.Double`: access level CurrentRead.
- `Array.Double`: a Double array. It starts as null, because the node file cannot set array values, so the test client writes the array first.
- Structure: Boiler #1's `BoilerStatus` (Boiler #2, `--b2*`, has no structure variable).

### What the tests can observe on the server

OPC PLC has no API that lists what a client requested. The tests use:

- **Session count:** `ServerDiagnosticsSummary.CurrentSessionCount`, read by the test client.
- **Session details** (name, timeout, security mode, user): `SessionDiagnosticsArray` and `SessionSecurityDiagnosticsArray`. The test client reads them as the admin user over SignAndEncrypt. Anonymous reads get `BadUserAccessDenied`.
- **Subscription details** (publishing interval, keep-alive count, monitored item count): `SubscriptionDiagnosticsArray`, with the same condition.
- **Writes:** the node value read by the test client, and for order, a test client subscription on the node with queue size 100.
- **Not observable:** per monitored item sampling interval, queue size, and discard policy. These are checked at tier 1, on the revised values the client SDK holds (tagged with SDS and FDS IDs).

### Rules for these tests

- Tier 2 assertions use only OPC PLC (through the test client), the broker, logs, health, and metrics.
- Waits poll a condition with a deadline: the FDS limit where one exists, otherwise 5 s.
- Each test has its own device ID and PKI folder. Tests that stop OPC PLC or change its options get their own OPC PLC container. The others share one per collection.
- Attributes: `[Trait("Category", "System")]` (or `Integration` for tier 1), one `[Trait("Requirement", "FDS-OPC-xx.y")]` per line proven, and `[Trait("TestCase", "IT-OPC-nn")]`.
- On failure, the output includes the service log and the OPC PLC container log.

## Test cases

IDs are permanent. Each case lists its status, the FDS lines it proves, its setup (only where it differs from the standard settings), its steps, and its pass criteria.

### A. Connection and session

**IT-OPC-01 Connect with each security mode** — Done (phase 1), with a deviation
- FDS: 06.1, 17.2, 17.3
- Setup: run once per security mode, as a theory: None, Sign, SignAndEncrypt.
- Pass:
  - `CurrentSessionCount` rises by 1 within 5 s.
  - Device state messages show Connecting, then Connected.
  - The session's security mode, from session diagnostics, equals the configured one.
- The Connecting-then-Connected order is read from the state-change log. On the broker, only Connected is asserted, because state changes before the broker connection opens are dropped by design (owner decision 2026-12-16, FDS-OPC-18.2 in 0.17.0).

**IT-OPC-02 Session parameters** — Done (phase 1)
- FDS: 06.2, 06.3
- Steps: start the service with device name `Line1`.
- Pass: the session is named `Scada.Line1`, with a session timeout of 10000 ms (the revised timeout, if only that is visible).

**IT-OPC-03 Initial connection fails, then succeeds** — Done (phase 4)
- FDS: 06.5, 17.25, 20.1, 20.9, 20.10
- Setup: Toxiproxy down.
- Steps:
  1. Start the service. Wait for the first failed attempt.
  2. Wait 2 s, then enable the proxy.
- Pass:
  - The device stays Connecting, and is never Faulted.
  - At least 3 attempts while the proxy is down.
  - Each next attempt starts 500 ms (± 250 ms) after the previous attempt failed, measured from the failure.
  - Exactly one outcome entry per failed attempt.
  - The failed-attempt Error entry carries `DeviceName`, `StatusCode`, and `ErrorMessage`.
  - Connected within 1500 ms after the proxy is enabled.

**IT-OPC-04 Connection lost, then restored** — Done (phase 3)
- FDS: 06.4, 17.24, 12.6, 12.7, 23.11
- Steps:
  1. Connect, with 5 tags on the fast nodes.
  2. Disable the proxy for 3 s.
  3. Enable it.
- Pass:
  - Connecting within 3 s.
  - Every active tag is published with Bad quality within 3 s after the loss.
  - Each Bad timestamp is ≤ the time the proxy was disabled, and ≥ that time minus 1 s.
  - Reconnect attempts are 500 ms apart (± 250 ms), measured from the failure.
  - Connected again.

**IT-OPC-05 Server down longer than the session timeout** — Done (phase 4)
- FDS: 06.4, 17.24 (06.6, 17.6, and 17.17 are struck)
- Setup: session timeout 2000 ms. The test has its own OPC PLC container.
- Steps:
  1. Connect.
  2. Stop the OPC PLC container for 5 s, longer than the session timeout.
  3. Start it again.
- Pass:
  - The first state change after the stop is Connecting, and no Faulted follows.
  - Connected within 10 s after OPC PLC is back.
  - Exactly 1 session named `Scada.It05`.
- The time to reconnect after OPC PLC restarts is only logged, not asserted.

**IT-OPC-06 Session closed on shutdown** — Done (phase 3)
- FDS: 06.7, 23.3, 17.14
- Steps:
  1. Connect, with 5 tags.
  2. Stop the host.
- Pass:
  - All 5 tags are published with Bad quality.
  - The state is Stopped.
  - `CurrentSessionCount` drops by 1. A dropped session count proves an explicit close, because a session that is not closed stays until its timeout of 10000 ms.

**IT-OPC-07 Session close fails on shutdown** — Done (phase 4)
- FDS: 19.4, 19.5
- Steps:
  1. Connect.
  2. Set the silence toxic.
  3. Stop the host.
- Pass:
  - An error is logged for the failed close.
  - The host stops within its shutdown timeout without throwing.
- The exit code 0 check is part of the container tests.

### B. Application certificate and server trust

**IT-OPC-10 Application certificate created on first start** — Done (phase 4)
- FDS: 07.1, 07.2, 07.3, 07.4
- Setup: empty PKI folder.
- Pass: `{PkiRoot}/own` holds one certificate with:
  - an RSA 2048-bit key
  - CN `Scada.OpcUaDeviceService`
  - DC equal to the host name
  - application URI `urn:<host name>:Scada.OpcUaDeviceService`
  - self-signed (subject equals issuer)

**IT-OPC-11 Same certificate after restart** — Done (phase 4)
- FDS: 08.6
- Steps:
  1. Start the service.
  2. Stop it.
  3. Start it again with the same PKI folder.
- Pass: the same thumbprint, and the trust lists are unchanged.
- 07.5 itself is part of the container tests.

**IT-OPC-12 Untrusted server, auto-accept off** — Done (phase 4)
- FDS: 08.1, 08.3, 17.25
- Setup: OPC PLC's certificate is not in `trusted`.
- Pass:
  - No session.
  - OPC PLC's certificate is in `{PkiRoot}/rejected`.
  - No Connected or Faulted for 3 reconnect periods, and the last state is Connecting.

**IT-OPC-13 Untrusted server, auto-accept on** — Done (phase 4)
- FDS: 08.2, 24.1
- Steps: a connection drop forces a second attempt.
- Pass:
  - Connected.
  - Each attempt start has a Warning within the next 5 log entries that names the device and says auto-accept is on.

**IT-OPC-14 Certificate refused even with auto-accept on** — Done for wrong host name, expired, and not yet valid (phase 4). The revoked variant is Deferred
- FDS: 08.5, 08.7, 17.25. 08.8 (revoked) is Deferred: OPC PLC 2.15.16 will not start with a CA-signed certificate (`BadCertificateChainIncomplete`).
- Setup: auto-accept on. OPC PLC runs with a test-made certificate (`--af`, `--pk`). Run once per variant, as a theory: wrong host name, expired, not yet valid.
- Pass: no session, and the device stays Connecting, in every variant.

**IT-OPC-15 Trusted, valid certificate accepted** — Done (phase 4)
- FDS: 08.4
- Pass: Connected. (This is the standard set-up, asserted explicitly.)

### C. Authentication

**IT-OPC-20 Anonymous session** — Done (phase 4), both variants
- FDS: 09.1
- Pass:
  - Connected while OPC PLC allows anonymous login, and `AuthenticationMechanism` is "Anonymous" in the session security diagnostics.
  - With `--daa`, the same settings end Faulted (identity rejected, the 09.4 exception in 17.25), which proves no user token is sent.

**IT-OPC-21 User name** — Done (phase 3)
- FDS: 09.2, 04.1, 04.3
- Setup: authentication UserName. The credential is in the secret store, and matches OPC PLC's default user. OPC PLC runs with anonymous login off.
- Pass:
  - Connected.
  - The password does not appear anywhere in the captured log text.

**IT-OPC-22 User certificate** — Deferred (OPC PLC user certificate login not confirmed)
- FDS: 09.3

**IT-OPC-23 Identity rejected** — Done (phase 4)
- FDS: 09.4, 09.5, 20.9, 20.10
- Setup: authentication UserName, with a wrong password.
- Pass:
  - Faulted.
  - An Error entry with `DeviceName`.
  - `StatusCode` is `BadUserAccessDenied` or `BadIdentityTokenRejected`.
  - An `ErrorMessage` property, which may be empty.

**IT-OPC-24 Bad PKCS#12 file or password** — Done (phase 3)
- FDS: 09.6, 09.7, 04.3
- Setup: authentication Certificate. Run once each, as a theory: missing file, corrupt file, wrong password.
- Pass:
  - Faulted, and no session.
  - No password in the log.
- The failure happens before login, so OPC PLC's support for certificate login does not matter.

**IT-OPC-25 Missing or incomplete credential** — Done (phase 3)
- FDS: 04.5, 04.6, 04.7, 04.8, 17.10, 17.12
- Setup: authentication UserName, with no password in the secret store.
- Steps:
  1. Start the service.
  2. After 2 s, add the password.
- Pass:
  - Misconfigured, and no session.
  - The error names the device and the missing item.
  - Connected within 1 reconnect period (+ 500 ms) after the password is added.

**IT-OPC-26 UserName over security mode None** — Done (phase 3)
- FDS: 25.1, 25.2, 25.3, 24.2
- Setup: security mode None, and authentication UserName.
- Pass:
  - Connected.
  - On each connection attempt, a Warning that names the device and says the user name and password may cross the network unencrypted.
  - A Warning for security mode None.

### D. Subscription and monitored items

**IT-OPC-30 One subscription for all active tags** — Done (phase 1)
- FDS: 10.1, 10.7, 01.5
- Setup: 10 tags: 8 active, 1 disabled, 1 not active.
- Pass:
  - All 8 active tags publish values.
  - The disabled and the inactive tag publish nothing.
  - Subscription diagnostics: 1 subscription with 8 monitored items.

**IT-OPC-31 Publishing and sampling intervals** — Done (T1, Integration)
- FDS: 10.2, 10.3
- Setup: `OpcUaConnection` against OPC PLC. Tags with scan rates 100, 250, and 1000 ms.
- Pass: the subscription's publishing interval is 100 ms, and the monitored items' sampling intervals are 100, 250, and 1000 ms, as accepted by OPC PLC.

**IT-OPC-32 Queue size and overflow policy set** — Done (T1, Integration) for 10.8
- FDS: 10.8. 10.9 (discard policy) is unit-only: the server returns no revised value for it.
- Pass: every monitored item has queue size 10.

**IT-OPC-33 Queue size and policy not set** — Done (T1, Integration) for 10.10
- FDS: 10.10. 10.11 is unit-only.
- Pass: the service sends no explicit queue size, so the server default queue size of 1 applies.

**IT-OPC-34 First value after (re)connect ignores deadband** — Done (phase 4), but cannot fail for 10.4 (tester finding 2, see *Open findings*)
- FDS: 10.4
- Setup: deadband 100 on `Scalar.Double`. The test client sets the value 5 and leaves it.
- Steps:
  1. Connect.
  2. Disable and enable the proxy.
- Pass: value 5 is published after the connect, and again after the reconnect.

**IT-OPC-35 Keep-alive requested and revised** — Done (T1) for the requested value, Deferred for the revised value
- FDS: 23.9 (T1). 23.10 is Deferred, because OPC PLC cannot be made to revise the keep-alive.
- Pass (T1): the requested keep-alive is ≤ 1000 ms at publishing interval 100 ms, and equals 2000 ms at publishing interval 2000 ms.

**IT-OPC-36 Slow-interval warning** — Done (phase 3)
- FDS: 22.7
- Setup: publishing interval 1000 ms, and one tag at scan rate 600 ms.
- Pass: Warnings name the device and the tag.

### E. Tag errors

**IT-OPC-40 Invalid NodeId** — Done (phase 4)
- FDS: 11.1, 11.2, 11.3
- Setup: tag address `ns=2;x=bad`, plus 3 valid tags.
- Pass:
  - The invalid tag is published with Bad quality, the detection time, and no value.
  - An Error log names the tag.
  - The 3 valid tags keep publishing.

**IT-OPC-41 Unknown node** — Done (phase 4)
- FDS: 11.4, 11.5
- Setup: tag address `ns=3;s=DoesNotExist`.
- Pass:
  - Published with Bad quality and no value.
  - An Error log contains the tag and `BadNodeIdUnknown`.

**IT-OPC-42 Invalid tag settings are not monitored** — Done (phase 4)
- FDS: 11.6, 11.7, 02.9, 02.10, 02.11, 14.4, 14.5
- Setup: one tag each with scan rate 0, deadband −1, RawMin = RawMax, and only a raw range. Plus 1 valid tag.
- Pass:
  - The 4 invalid tags are published with Bad quality, the detection time, and no value.
  - The valid tag publishes values.
  - The subscription has 1 monitored item.
  - Connected.

### F. Values, quality, and timestamps

**IT-OPC-50 Every scalar type end to end** — Done (phase 1)
- FDS: 14.1, 14.13, 14.14, 14.16, 15.2, 15.3
- Setup: one tag per `Scalar.<Type>` node. Run as a theory over the types.
- Steps: the test client writes a typical value, then the minimum and the maximum of the type.
- Pass:
  - The published value equals the written value, converted to the tag type.
  - Localized text is published as its text, and an empty localized text as "", not null.
  - A DateTime is published as UTC.
  - The timestamp is in UTC.

**IT-OPC-51 Conversion to a different tag type** — Done (phase 3)
- FDS: 14.1, 14.2, 14.7, 14.8
- Setup:
  - `Scalar.Double` read as an Int16 tag, with values 2.5, −2.5, and 40000.
  - `Scalar.String` with `"abc"`, read as a Double tag.
- Pass:
  - 2.5 is published as 3, and −2.5 as −3.
  - 40000 gives Bad quality.
  - `"abc"` gives Bad quality.

**IT-OPC-52 Non-finite, array, and structure values** — Done (phases 3 and 4)
- FDS: 14.9, 14.17, 14.18, 14.19, 14.20, 14.22
- Pass:
  - NaN and ∞ are published with Bad quality and no value.
  - The array is published as a JSON array.
  - Boiler #1 `BoilerStatus` is published as a JSON object, with nested structure fields as nested objects.

**IT-OPC-53 Scaling end to end** — Done (phase 3)
- FDS: 14.3, 14.10
- Setup: raw range 0–1000 and scaled range 0–100.
- Pass:
  - 500 is published as 50.
  - `Double.MaxValue` with scaled range 0–1E308, which overflows to ∞, gives Bad quality and no value.

**IT-OPC-54 Status code to quality** — Done (phase 3)
- FDS: 12.1, 12.2, 12.3
- Steps: the test client writes a DataValue with status `Good`, then `UncertainLastUsableValue`, then `BadSensorFailure`.
- Pass: the published quality is Good, then Uncertain, then Bad.
- A status must be written together with a value. A status-only write gets `BadTypeMismatch`.

**IT-OPC-55 Source timestamp and publish time** — Done (phase 3)
- FDS: 12.4, 12.5
- Steps: write with source timestamp 2026-01-01T00:00:00Z, then write with none.
- Pass:
  - The first value's timestamp equals the source timestamp.
  - The second value's timestamp is within 1 publishing interval of the time the test received it.

### G. Writing

All write cases use Output tags and send write requests over the broker.

**IT-OPC-60 Write succeeds** — Done (phase 4)
- FDS: 16.1, 16.3, 16.15
- Setup: run as a theory over 12 `Scalar.<Type>` nodes (DateTime and LocalizedText are not written).
- Pass:
  - The test client reads back the written value, with the node's data type.
  - The reply holds status `Good` within 5000 ms (+ 200 ms for the broker).

**IT-OPC-61 Integer rounding on write** — Done (phase 4)
- FDS: 16.20
- Steps: write 2.5, then −2.5, through a Double tag on the `Scalar.Int32` node.
- Pass: the test client reads 3, then −3.

**IT-OPC-62 Rejected without a server write** — Done (phase 4), but the reason is not asserted (tester finding 5, see *Open findings*)
- FDS: 16.2, 16.5, 16.6, 16.7, 16.8, 16.10, 16.13, 16.14
- Setup: run as a theory, one case per reason:
  - read-only tag (DataAccess ReadOnly on a writable node)
  - unknown tag
  - disabled tag
  - `"abc"` to an Int32
  - an Input tag
  - 70000 to an Int16
  - device not Connected (the test waits for the change from Connected to Connecting)
  - request age 6000 ms
- Pass:
  - The reply holds a rejection reason.
  - The node value, read by the test client, is unchanged.

**IT-OPC-63 Arrival order** — Done (phase 4)
- FDS: 16.9
- Steps:
  1. The test client subscribes to `Scalar.Int32` with sampling interval 0 and queue size 100.
  2. Wait for the subscription's initial value.
  3. Send 20 writes with values 1 … 20, back to back.
- Pass: the test client sees 1 … 20 in order.

**IT-OPC-64 Server result late** — Done (phase 4)
- FDS: 16.18, 16.19
- Setup: silence limit 20000 ms, so the delay does not count as silence. After connecting, add an upstream latency toxic of 7000 ms.
- Pass:
  - The reply says outcome unknown within 5000 ms (+ 200 ms).
  - The late result is logged at Warning, with the tag and the status code.

**IT-OPC-65 Not sent before the deadline** — Done (phase 4). Rejection reason and timing are loosely checked (tester finding 4, see *Open findings*)
- FDS: 16.16, 16.17
- Steps: make the service busy with an earlier, delayed write (latency toxic), then send a second write to the same tag. Writes to one tag are sent one after another, which holds the second write back. Remove the toxic after 6 s.
- Pass:
  - The second write is rejected within 5000 ms.
  - The test client never sees its value 2222, up to 3 s after the toxic is removed.

**IT-OPC-66 Connection lost during a write** — Done (phase 4), but the built check cannot detect a repeated write (tester finding 1, see *Open findings*)
- FDS: 16.12
- Steps:
  1. Add a 2000 ms upstream latency, and send a write.
  2. Disable the proxy after 500 ms.
  3. Enable it again.
- Pass: the test client's subscription sees the value at most once, and no write after the reconnect.
- Built: "count of 6666 at most 1 for 3 s after reconnect", which does not meet "no write after the reconnect".

### H. Server silence

**IT-OPC-70 Silence detected** — Done (phase 4)
- FDS: 23.7, 17.26, 12.6, 12.7
- Steps:
  1. Connect, with 5 tags.
  2. Add the silence toxic (a downstream timeout toxic).
- Pass:
  - The connection is treated as lost after 1500 ms (+ 500 ms), and no earlier than the silence limit after the last contact.
  - Connecting, never Faulted.
  - Bad quality for all 5 tags, with the last server contact as timestamp.
  - A new session after the toxic is removed.

**IT-OPC-71 Quiet tags are not silence** — Done (phase 4)
- FDS: 23.7, 23.9
- Steps: connect to `Scalar.Double` only, with no value change for 10 s.
- Pass: the device stays Connected, because keep-alive messages arrive, and no extra value is published during the quiet period.

### I. Control and configuration

**IT-OPC-80 Stop command** — Done (phase 3)
- FDS: 05.4, 05.5, 23.2, 17.22
- Steps:
  1. Connect, with 5 tags.
  2. Send a stop command.
  3. Wait 3 reconnect periods.
- Pass:
  - Bad quality for all 5 tags.
  - Stopped.
  - `CurrentSessionCount` drops by 1 and stays there.

**IT-OPC-81 Start command** — Done (phase 3)
- FDS: 05.8, 05.6, 05.7
- Steps:
  1. After IT-OPC-80, send a start command.
  2. Set the device to disabled in the JSON file, send a configuration change message, then send a start command.
- Pass:
  - A new session after the first start.
  - No session after the second start, and a Warning naming the device.

**IT-OPC-82 Device configuration change** — Done (phase 3)
- FDS: 05.1, 05.10, 17.15
- Steps: change the publishing interval to 200 ms in the JSON file, then send a device configuration change message.
- Pass:
  - States: Stopped, then Connecting, then Connected, within 1 reconnect period.
  - Values keep flowing with the new configuration.
  - With subscription diagnostics †: the new subscription has 200 ms.

**IT-OPC-83 Tag configuration change** — Done (phase 3)
- FDS: 05.2
- Steps: add 1 tag and disable 1 tag in the JSON file, then send a tag configuration change message.
- Pass:
  - No state change, so the session is kept.
  - The added tag publishes, and the disabled tag stops, within 1 reconnect period.

**IT-OPC-84 Reload fails while running** — Done (phase 4)
- FDS: 05.9, 18.4
- Steps: remove the `Device` section from the JSON file, then send a device configuration change message.
- Pass:
  - Still Connected, and values keep flowing.
  - State messages are marked configuration outdated.

**IT-OPC-85 Device disabled, or not OPC UA** — Done (phase 3)
- FDS: 01.3, 01.4, 17.9
- Setup: run as a theory: device disabled, and device type not OPC UA.
- Pass:
  - No session within 3 reconnect periods.
  - Misconfigured in the not-OPC-UA case.

### J. Health and logging

**IT-OPC-90 Ready follows Connected** — Done (phase 4)
- FDS: 20.4, 20.5
- Steps:
  1. Connect.
  2. Disable the proxy.
  3. Enable it.
- Pass:
  - The ready endpoint reports healthy only while Connected.
  - The live endpoint reports healthy throughout.

**IT-OPC-91 Stack log level and device name** — Done (phase 4)
- FDS: 20.3, 20.7
- Steps: run the steps of IT-OPC-04.
- Pass:
  - No OPC UA stack entry below Warning.
  - Every exported OpenTelemetry log record carries the device id resource attribute.

## Deferred, and why

- **Own test server needed:**
  - IT-OPC-22 (user certificate login, 09.3)
  - IT-OPC-35 revised keep-alive (23.10)
  - IT-OPC-14 revoked certificate (08.8): OPC PLC 2.15.16 will not start with a CA-signed certificate
- **ManagementService stub needed:** 01.2, 01.6, 19.7.
- **Container tests needed:** 07.5, 19.5 exit code, 20.6, 22.2.
- **Unit only:** 07.6, 07.7, 07.8, 10.9, 10.11.

## Phase 1 spike results

Checked on 2026-12-15 with OPC PLC 2.15.16, Testcontainers 4.17.0, and client SDK 2.0.3.

1. **Endpoint through the proxy: works, with a set-up rule.** The SDK replaces the advertised host and port only when the advertised host differs from the one it dialled. With `localhost` in `--cdn`, OPC PLC advertises `opc.tcp://localhost:50000`, and the client keeps port 50000, bypassing the proxy. Rule: `--cdn=toxiproxy` only, no `--ph`, and the service dials `127.0.0.1:<proxy port>`.
2. **OPC PLC options:**
   - `--du`, `--dc`, `--daa`, and `--nf` work, and so do all 14 scalar types.
   - Diagnostics need the admin user (`--au`, `--ac`) over SignAndEncrypt.
   - `--ctb` does not exist.
   - `--dua`, `--dca`, `--ap`, `--at`, `--af`, `--pk`, and `--cp` exist but are not tried yet.
3. **Status and timestamp writes:** value, status, and source timestamp written together read back exactly. A status-only write gets `BadTypeMismatch`.
4. **OPC PLC certificate across container restarts:** unchanged. The mapped port changes, but the service reaches OPC PLC through Toxiproxy, so it is not affected.
5. **Testcontainers from `dotnet test`:** works locally. Not yet confirmed on the GitHub runner.

Findings for the product, raised in phase 1:

- **SDS-OPC-131 (FDS-OPC-18.2):** a device state change is dropped while the broker connection is not open yet. Resolved by an owner decision of 2026-12-16: this is intended, and FDS-OPC-18.2 now applies only while connected to the broker.
- **SDS-OPC-37, 56 (FDS-OPC-08.4, 08.5):** the server host name check was off, because `ManagedSessionBuilder` defaults to `CheckDomain = false`. Fixed: the check is now set through `WithCheckDomain`.
- **FDS-OPC-14.13:** an empty localized text arrived as null. Resolved by FDS-OPC-14.16: it is published as "".
- SDS Q-33, Q-34, Q-35 (phase 2 defects behind IT-OPC-03, 05, 07, 20, 23) are resolved in SDS 0.18.0.
- **SDS-OPC-67:** no subscription lifetime count is set. The SDK warns that the lifetime is shorter than the session timeout, and OPC PLC revises the count to 100.

## Open findings (phase 4 checkpoint, 2026-12-17)

The tester found that some built tests cannot fail for the requirement their traits claim. These are test fixes, waiting for the owner:

1. **IT-OPC-66 (16.12):** a repeated write after the reconnect would still pass. Fix: record the value count when Connected again, and assert that no 6666 appears after that point for 3 s.
2. **IT-OPC-34 (10.4):** every reconnect publishes Bad first (23.11), so the Good value passes by 13.4 anyway. Fix: drop the 10.4 trait and rely on the unit tests for SDS-OPC-69 and 328. `[RAISE TO FDS]`: 10.4 cannot be shown on its own at system level.
3. **IT-SVC-23 (15.9):** does not prove "discard the oldest" (general plan).
4. **IT-OPC-65 (16.16, 16.17):** accepts any rejection reason. Fix: assert `Timeout`, and wait until 1111 is seen before the "never 2222" check.
5. **IT-OPC-62:** asserts only "rejected with a reason". The disabled-tag and Input-tag cases would pass as `ConversionFailed`. Fix: assert the expected reason per case, with a unique value per run.
6. **SDS-OPC-282 integration test:** does not assert that the write queue is exclusive.

## Coverage

`spec-trace.py` will show, per FDS line, whether it has a System test, or that it is unit-only or deferred (general plan, D-5). Until then, the *Deferred, and why* list above is kept by hand.
