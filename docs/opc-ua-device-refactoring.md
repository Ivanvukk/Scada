# OPC UA device service — architecture findings and refactoring guide

Scope: `src/Scada.OpcUaDeviceService`, at commit f56a4f6 plus the uncommitted work of EUROMAP 77 run 1.
Analysis 2026-12-17. The owner (@ivu) accepted refactorings R1 to R5 on 2026-12-17, with the condition **keep it minimal, no overengineering**.

This guide is for the `software-engineer`. Each refactoring has its own SDS lines in `opc-ua-device.sds.md` (and one in `euromap77.sds.md`); the SDS lines are the contract, and this guide explains the intent and limits behind them.

## Rules for every refactoring

1. **Behaviour stays the same.** No change to FDS behaviour, message formats, queue or exchange names, config keys, log texts, log EventIds, metrics, or timings.
2. **Smallest change that removes the problem.** Add only the types this guide names. No base classes, no generic helpers "for later", no new interfaces, no DI registrations, no new packages, unless a section below says so.
3. **Tests stay as they are.** Existing tests must pass. Where a test calls a member that moved, change only the reference. Never weaken or delete an assertion. Move tests together with the code they test.
4. **Trace comments move with the code.** A moved member keeps its `// SDS-…` comment, and the new SDS line of the refactoring is added where it applies.
5. **When in doubt, stop.** If a step seems to need a behaviour change, do not make it. Report `[RAISE TO SDS]`.
6. **Checks per run:** `dotnet build src/Scada.sln -c Release`, `dotnet format --verify-no-changes`, the unit tests, and the integration tests of the touched area.

## Findings

What is good and stays: `TimeProvider` everywhere, interfaces at the broker and configuration boundaries, the connection factory `Func<IOpcUaConnection>`, pure static helpers that are easy to test, bounded channels with back-pressure, careful cancellation.

The problems, most important first:

1. **Broker set-up is copied four times.** `RabbitMqTagValuePublisher`, `DeviceStatePublisher`, `WriteRequestConsumer`, and `ManagementMessageConsumer` each build the same `ConnectionFactory` and their own 5000 ms retry loop. Config key `Device:Id` is read in five places through `ManagementMessageConsumer.DeviceIdKey`. EUROMAP 77 phases 2 to 4 add four more broker users. → **R1**
2. **`OpcUaDeviceWorker` (912 lines) repeats itself.** `DriveConnectionAsync` handles `DeviceConfig` twice, with `goto case`. `WaitAfterLoadFailureAsync` and `WaitWhileMisconfiguredAsync` differ in one `case`. The missing-credential handling is written twice. → **R3**
3. **`OpcUaConnection` (894 lines) does too much.** It holds the tag rules (`TagError`), which belong with configuration. → **R5a**
4. **Address parsing exists twice and the two differ.** `AddTagAsync` resolves `nsu=` addresses, `WriteAsync` still calls `NodeId.Parse`, so a write to an `nsu=` Output tag fails. → **R2**
5. **The write path depends on the whole connection.** `WriteRequestHandler` needs two members of `IOpcUaConnection` but sees all of it. → **R4**
6. **`TagValuePipeline` mixes value processing with publishing.** Conversion, scaling, and the quality decision sit between the queues, batching, and broker state. → **R5b**
7. **Small repetitions.** The numeric type list `sbyte or byte or short …` is written four times. → **R5c**

Found but **not planned** (no owner decision to change them):
- [RISK] `OpcUaConnection.IsChanged` compares 10 `Tag` properties by hand. A new `Tag` property that is not added there will not reapply a changed tag.
- [RISK] `OpcUaDeviceWorker._activeTags` is replaced on the worker thread and read from SDK callbacks. A Bad publication can use the previous tag list.
- Tag and device rules are checked only at runtime in this service, while ManagementService accepts them on save. This is a product question for the FDS, not a refactoring.
- Logging mixes the generated `OpcUaLog` methods with about 40 direct `logger.LogError` calls.
- `TagValueConverter.NarrowChecked` has a `double` and a `decimal` twin. Merging them can change rounding at the edges, so they stay.

---

## R1 — One place for broker set-up and the device id

**Goal:** the `ConnectionFactory` settings, the start-up retry loop, and the `Device:Id` key exist once.

**Do:**
1. Add `Messaging/BrokerConnection.cs`, an `internal static class` with:
   - `ConnectionFactory CreateFactory(RabbitMqOptions options)`: `Uri`, `AutomaticRecoveryEnabled = true`, `RequestedHeartbeat = RabbitMqOptions.RequestedHeartbeat`, exactly as today.
   - `TimeSpan RetryDelay` = 5000 ms.
   - `Task<bool> RetryUntilSucceededAsync(Func<CancellationToken, Task> attempt, Action<Exception> logFailure, TimeProvider timeProvider, CancellationToken stoppingToken)`: calls `attempt`, returns true on success; on an exception calls `logFailure` and waits `RetryDelay`; returns false when `stoppingToken` is cancelled. The caller passes its own log call, so every log text stays as it is.
2. Use `CreateFactory` in all four classes. Use `RetryUntilSucceededAsync` in `RabbitMqTagValuePublisher.ExecuteAsync`, `DeviceStatePublisher.ConnectWithRetryAsync`, and `ManagementMessageConsumer.ExecuteAsync`.
3. `WriteRequestConsumer` keeps its own loop (`ConsumeUntilSucceededAsync`): it skips attempts while its connection recovers and drains restart signals (SDS-OPC-333 to 335). Use the helper there only if it fits **without** a new parameter; otherwise leave the loop.
4. Add `Configuration/DeviceIdConfiguration.cs`, an `internal static class` with `const string Key = "Device:Id"` and `bool TryRead(IConfiguration configuration, out Guid deviceId)`. Replace all five uses of `ManagementMessageConsumer.DeviceIdKey` and remove that constant.

**Do not:**
- Share one `IConnection` between the classes. SDS-OPC-334 lets `WriteRequestConsumer` react to events of its own connection, and the publishers' outage handling (SDS-OPC-105, 196) is per connection. Sharing would change failure behaviour.
- Add a base class such as `BrokerBackgroundService`, or an options class for the device id.

**Done when:**
- `grep -rn "new ConnectionFactory" src/Scada.OpcUaDeviceService` finds one hit.
- The text `"Device:Id"` appears once in the service code.
- All broker tests pass unchanged, apart from references to the moved constant.

**Why now:** the EUROMAP 77 broker users of phases 2 to 4 (`DiscoveryResultPublisher`, events, `MethodCallConsumer`, `FileTransferConsumer`) use these two helpers from the start.

---

## R2 — One address resolver for monitoring and writing

**Goal:** a tag address is turned into a `NodeId` by one method, used by `AddTagAsync` and `WriteAsync`.

**Do:**
1. Move the body of the private `OpcUaConnection.ParseAddress` into `TagAddressResolver` as `public static NodeId Resolve(string address, NamespaceTable namespaceUris)`:
   - not an `nsu=` address → `NodeId.Parse(address)`;
   - `nsu=` address → `ExpandedNodeId.ToNodeId(ExpandedNodeId.Parse(address), namespaceUris)`.
   It throws for a malformed address, as today.
2. `AddTagAsync` calls `TagAddressResolver.Resolve(tag.Address, NamespaceUris!)`. Keep its `try`/`catch` (SDS-OPC-73, 75) and its `IsNull` check (SDS-EMAP-15 to 17) where they are.
3. `WriteAsync` calls the same method with the namespace table of the current session (the `NamespaceUris` property set at connect). If the result `IsNull`, throw `InvalidOperationException`, the same way `WriteAsync` already throws with no open session. `WriteRequestHandler` already turns an exception from `WriteAsync` into a reply, so no new reject reason is needed. In practice an unresolved tag never reaches `WriteAsync`, because `AddTagAsync` stops before the data type of the tag is cached, and `WriteRequestHandler` rejects tags without a cached data type.
4. Add a unit test: a write to an Output tag with an `nsu=` address uses the namespace index of the current session, built like the existing `nsu=` monitoring tests.

**For later EUROMAP 77 runs (no code now):**
- Browse paths (SDS-EMAP-18 to 21) are resolved with a server call per session. When that run comes, `AddTagAsync` stores the resolved `NodeId` per tag id, and `WriteAsync` uses the stored value. `Resolve` stays the synchronous part.
- Value kinds (SDS-EMAP-33 to 41): `TagValueConverter.TryConvert` stays the single entry point. Each new converter (`EnumerationConverter`, `OptionSetConverter`, `MultiStateConverter`) is an `internal static class` with one `TryConvert` method, chosen by a `switch` in `TagValueConverter`. No converter interface, no DI registration, no registry.

**Do not:** add an `ITagAddressResolver` interface or a cache in this run.

**Done when:** `NodeId.Parse(` appears only in `TagAddressResolver`, and the new write test passes.

---

## R3 — Less repetition in the worker

**Goal:** each command is handled in one place. The state machine (`Step`) and its behaviour stay as they are.

**Do:**
1. Merge `WaitAfterLoadFailureAsync` and `WaitWhileMisconfiguredAsync` into one `WaitBeforeReloadAsync(bool misconfigured, CancellationToken cancellationToken)`. The only difference is `case DeviceCommand.Start when misconfigured:`, which logs the existing "ignored while Misconfigured" message. After a load failure a Start command stays silently ignored, as today.
2. In `DriveConnectionAsync`, move the `DeviceConfig` handling of both loops into one method:
   `Task<Step?> ReloadDeviceConfigAsync(IOpcUaConnection connection, Task other, Func<Task> beforeLeaving, CancellationToken cancellationToken)`
   - calls `ReloadAsync(DeviceCommand.DeviceConfig, other, cancellationToken)`;
   - on `Stop`: `await beforeLeaving()`, then `return await StopAsync(connection)`;
   - with no configuration: `return null`, and the loop continues;
   - with a configuration: `await beforeLeaving()`, then `return await RestartWithAsync(connection, configuration)`.
   While connecting, pass `() => CancelConnectAsync(connectCancellation, connect, device.Name)`. While connected, pass `() => Task.CompletedTask`.
3. Remove every `goto case`. In the connected loop, `TagConfig` followed by a stop calls `return await StopAsync(connection)` directly.
4. Move the duplicated missing-credential handling into one `void ReportMissingCredential(CredentialException exception, string deviceName)`, which logs the existing message and sets `Misconfigured`.

**Do not:** add classes, a command-handler interface, or a state-machine library. Do not change the order in which commands, reload timers, and connection completion are checked.

**Done when:**
- `grep -c "goto case" Hosting/OpcUaDeviceWorker.cs` gives 0.
- One wait method serves `Step.LoadFailed` and `Step.Misconfigured`.
- All worker unit tests and the system tests for start, stop, and reload pass without changes to their assertions.

---

## R4 — A narrow interface for writing

**Goal:** `WriteRequestHandler` depends only on what it uses.

**Do:**
1. Add `OpcUa/IOpcUaTagWriter.cs` with the two members moved out of `IOpcUaConnection`: `OutputDataTypes` and `WriteAsync`.
2. `IOpcUaConnection` extends `IOpcUaTagWriter`, so `OpcUaConnection` and the test fakes compile unchanged.
3. `OpcUaDeviceWorker` gets `internal IOpcUaTagWriter? TagWriter => Connection;`. `WriteRequestHandler` uses `worker.TagWriter` instead of `worker.Connection`.

**Changed from the analysis:** the interface keeps the OPC UA SDK types (`Variant`, `StatusCode`, `BuiltInType`). The write conversion (`WriteValueConverter`) is OPC UA-specific, and this service has one transport, so a mapping layer would add code with no second user.

**Done when:** `WriteRequestHandler` no longer mentions `IOpcUaConnection`.

---

## R5 — Tag rules out of the connection, and value processing out of the pipeline

### R5a — Tag rules

1. Move `OpcUaConnection.TagError` unchanged to `Configuration/TagValidator.cs` as `internal static string? Validate(Tag tag)`, next to `OpcUaDeviceValidator`.
2. `AddTagAsync` calls `TagValidator.Validate(tag)`. Move its unit tests into a `TagValidatorTests` class.

### R5b — Value processing

1. Add `Processing/TagValueProcessor.cs`, an `internal static class`, holding the pure part of `TagValuePipeline.Process`: the quality from the status code, the timestamp choice, the conversion, the "no scaling of a JSON value" rule, and scaling.
   - `TagValueProcessor.Evaluate(Tag tag, DataValue value, DateTime publishTime)` returns a small `readonly record struct` with the converted value, the scaled value, the quality, the timestamp, and a flag that a structure could not be converted.
   - Move `TryScale` and `ToUtc` there as well; `RepublishCurrentValues` calls `TagValueProcessor.TryScale`.
2. `TagValuePipeline.Process` calls `Evaluate`, logs `StructureNotConvertible` once per tag (it keeps `_structureWarned`), then updates `_current`, calls the deadband filter, and builds the queued message, as today.
3. Unit-test `Evaluate` directly. The existing pipeline tests stay and must pass.

**Do not:** move the current-value cache, the deadband filter, or the queues out of the pipeline, and do not split the pipeline into two hosted services. Those parts share state, and splitting them would spread that state over two classes.

### R5c — Numeric type check

1. Add `Processing/NumericValue.cs`, an `internal static class` with `bool TryToDouble(object? value, out double result)` for the types `sbyte` to `decimal`.
2. Use it in `DeadbandFilter` (in place of its private `TryToDouble`) and in `TagValueProcessor.TryScale`.
3. Leave the type switches in `TagValueConverter` as they are: they do something different per type.

**Done when:**
- `TagError` is gone from `OpcUaConnection`.
- `TagValuePipeline.Process` contains no conversion or scaling code.
- `sbyte or byte or short` appears only in `NumericValue` and `TagValueConverter`.

---

## Order of work

1. One `sds-writer` run records R1 to R5 as SDS design lines (R2's write line also in `euromap77.sds.md`).
2. `software-engineer` runs, one at a time, each one feature:
   - Run A: R4 and R2 (the write path and the connection interface).
   - Run B: R5 (tag rules, value processing, numeric check).
   - Run C: R3 (worker).
   - Run D: R1 (broker set-up), before EUROMAP 77 phase 2.
3. Checkpoint after run D: the full integration suite twice and one `tester` run.

R2, R4, and R5 come first because the next EUROMAP 77 runs (browse paths, discovery, value kinds) extend `OpcUaConnection` and the value conversion.

## Changelog
- 2026-12-17 @ivu — First version: findings, R1 to R5 accepted by the owner, kept minimal.
