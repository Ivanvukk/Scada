---
name: dotnet-engineering
description: .NET 10 / C# engineering playbook for this Scada solution — build, test, format, and analyze commands, coding conventions (hosting, DI, options, async, logging, channels, TimeProvider), the OPC UA SDK, RabbitMQ, OpenTelemetry, and xUnit test patterns with Requirement traits. Use whenever writing, changing, building, or testing C# code in this repository.
---

# .NET engineering in this repository

## Toolchain
- **SDK:** .NET 10 (`net10.0`, SDK 10.0.4xx). Solution: `src/Scada.sln`. CI (`.github/workflows/build.yml`) runs `dotnet restore src/Scada.sln`, then `dotnet build src/Scada.sln -c Release --no-restore`. Your change must pass the same.
- **Inner loop:**
  - `dotnet build src/Scada.sln -c Release`: run with zero new warnings, and treat nullable warnings as errors in your own code.
  - `dotnet test src/Scada.sln --filter "Category!=Performance"`
  - `dotnet test src/Scada.sln --filter "Requirement=SDS-OPC-41"`: runs the tests for one ID.
  - `dotnet format src/Scada.sln --verify-no-changes`: run it, then `dotnet format src/Scada.sln` to fix.
  - `dotnet list src/Scada.sln package --vulnerable --include-transitive` after you add a package.
- **Packages:** `dotnet add <csproj> package <Id> --version <x.y.z>`. Pin exact versions, as the existing csproj files do. Prefer `Microsoft.Extensions.*` and the BCL over third-party libraries. Add a package only when an SDS line names it.
- **New projects:** `dotnet new xunit -o tests/<Project>.Tests -f net10.0`, then `dotnet sln src/Scada.sln add tests/<Project>.Tests/<Project>.Tests.csproj`, then `dotnet add tests/<Project>.Tests reference src/<Project>/<Project>.csproj`.
- **Docs lookup:** for BCL and ASP.NET APIs, use Microsoft Learn (`learn.microsoft.com/dotnet/api/...`). For the OPC UA SDK, use the `OPCFoundation/UA-.NETStandard` GitHub sources at the version tag in the csproj (2.0.3), or the XML docs under `~/.nuget/packages/opcfoundation.netstandard.opc.ua.*/<version>/lib/`. Verify a member exists before you use it. Never guess SDK names.

## Coding conventions (match the existing code)
- File-scoped namespaces that mirror folders (`Scada.OpcUaDeviceService.OpcUa`), `sealed` classes by default, primary constructors for DI, `<Nullable>enable</Nullable>`, and implicit usings.
- XML doc comments (`/// <summary>`) on public and internal types and members, as in the existing code.
- **Hosting:** `Host.CreateApplicationBuilder`, `BackgroundService` for long-running loops, and registrations in `Program.cs`. A long-running loop must never end on an exception: catch, log, and retry per the SDS.
- **Options:** bind config with `services.AddOptions<T>().Bind(section).ValidateOnStart()`, and inject `IOptions<T>` or `IOptionsMonitor<T>`. No magic strings for config keys.
- **Async:** pass the `CancellationToken` through every async call, use no `.Result` or `.Wait()`, and add `ConfigureAwait(false)` only in library-style code. Use `ValueTask` only where the hot path warrants it. Use `await using` for `IAsyncDisposable`.
- **Concurrency:** use `System.Threading.Channels` for producer/consumer (bounded, with an explicit `BoundedChannelFullMode`). Prefer `SemaphoreSlim` over `lock` around awaits, because you cannot await inside a `lock`. Use `Interlocked` or `Volatile` for single-field state. Never call user callbacks while holding a lock.
- **Time:** inject `TimeProvider` (and use `PeriodicTimer` / `timeProvider.CreateTimer`). Never use `DateTime.Now`. Use UTC everywhere. Tests use `Microsoft.Extensions.TimeProvider.Testing` (`FakeTimeProvider`).
- **Logging:** use `ILogger<T>` with structured templates (`"Device {DeviceName} entered {State}"`) and no string interpolation. For hot paths, use `[LoggerMessage]` source-generated methods in a `static partial class Log`. Never log secrets: passwords, private keys, or PFX passwords.
- **Errors:** throw specific exceptions, and catch narrowly unless you are at a loop or host boundary. Map OPC UA `StatusCode`s in one place (`OpcUaMapper`).
- **Performance:** avoid LINQ and allocations in per-value paths. Prefer `TryXxx` patterns, reuse buffers, and serialize with `System.Text.Json` using cached `JsonSerializerOptions` (never one per call).
- **Telemetry:** `System.Diagnostics.Metrics.Meter` and `ActivitySource` named after the service, wired through `OpenTelemetry.Extensions.Hosting`.
- **Health:** `Microsoft.Extensions.Diagnostics.HealthChecks`, with tags `live` and `ready` mapped to `/health/live` and `/health/ready`.

## Library notes
- **OPC UA (`OPCFoundation.NetStandard.Opc.Ua.Client` 2.0.3):** read the existing `OpcUa/OpcUaConnection.cs` and `OpcUa/Security/OpcUaApplicationFactory.cs` first, and reuse their session-builder style (`ManagedSession`, `UseEndpoint`, `WithSessionName`, `WithReconnectPolicy`). Subscription and monitored-item callbacks run on SDK threads, and they must never block. No I/O, no awaiting, no long locks. CPU-only per-value work (conversion, filtering, scaling) is fine there. Hand the result to a channel for broker I/O, and catch exceptions per value.
- **RabbitMQ (`RabbitMQ.Client` 7.x):** the API is async-only (`CreateConnectionAsync`, `CreateChannelAsync`, `BasicPublishAsync`). Enable publisher confirms with `CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true)`. One channel per publishing loop, because a channel is not thread-safe for concurrent publishes.
- **Domain:** `src/Scada.Domain` is shared by several services. Changing it needs approval from the caller.

## Tests (xUnit)
- One test project per production project: `tests/<Project>.Tests`. Name test classes `<TypeUnderTest>Tests`, and name methods as the behaviour, with underscores (`Bad_quality_is_published_within_3_s_after_connection_loss`).
- Trace every test: `[Trait("Requirement", "FDS-OPC-12.6")]` and `[Trait("Requirement", "SDS-OPC-167")]`, one attribute per ID.
- Put fakes at the boundaries (OPC UA connection, `ITagValuePublisher`, credential and config providers, `TimeProvider`). Hand-written fakes are preferred. Add NSubstitute only if the fakes get heavy.
- Avoid `Task.Delay` in tests. Advance `FakeTimeProvider` instead. Timing tests assert against the requirement's number.
- Integration tests against a real OPC UA server or broker get `[Trait("Category", "Integration")]`. Load tests get `[Trait("Category", "Performance")]`.

## Requirement comments
- One line, directly above the implementing member or block: `// SDS-OPC-41, SDS-OPC-127 — Reconnect loop with retry delay`.
- IDs, then an optional title of at most 10 words after ` — `. No requirement text, no FDS IDs, and never wrap onto a second line.
