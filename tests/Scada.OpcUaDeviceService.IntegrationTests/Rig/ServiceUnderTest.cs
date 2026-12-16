using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Messaging;
using Xunit.Abstractions;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// The real service host, started in the test process from <see cref="OpcUaDeviceServiceHost"/> in environment Development.
/// The test only adds a log capture provider, a metrics observer, and its secret store, it never replaces a service component.
/// </summary>
internal sealed class ServiceUnderTest : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TempDirectory _root;
    private readonly OpcPlcServer _server;
    private readonly ITestOutputHelper _output;
    private bool _stopped;

    private ServiceUnderTest(WebApplication app, TempDirectory root, OpcPlcServer server, ITestOutputHelper output, LogCapture logs,
        MetricsCapture metrics)
    {
        _app = app;
        _root = root;
        _server = server;
        _output = output;
        Logs = logs;
        Metrics = metrics;
    }

    /// <summary>Structured log entries of the service.</summary>
    public LogCapture Logs { get; }

    /// <summary>Measurements of the service's meter.</summary>
    public MetricsCapture Metrics { get; }

    /// <summary>Shutdown timeout of the host.</summary>
    public TimeSpan ShutdownTimeout => _app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.Extensions.Hosting.HostOptions>>().Value.ShutdownTimeout;

    /// <summary>The per-test content root.</summary>
    public string ContentRoot => _root.Path;

    /// <summary>Path of the per-test JSON file, for tests that change the configuration.</summary>
    public string ConfigurationFile => Path.Combine(_root.Path, DeviceFileName);

    /// <summary>Per-test PKI root, inside the content root.</summary>
    public string PkiRoot => Path.Combine(_root.Path, "pki");

    private const string DeviceFileName = "device.json";

    /// <summary>Device state changes from the service's state-change log entries, in log order.</summary>
    public IReadOnlyList<LoggedStateChange> StateChanges()
    {
        var changes = new List<LoggedStateChange>();
        foreach (var entry in Logs.Entries)
        {
            if (entry.Properties.TryGetValue("New", out var next) && next is DeviceState state
                && entry.Properties.TryGetValue("Previous", out var previous) && previous is DeviceState from)
            {
                changes.Add(new LoggedStateChange(entry.Timestamp, from, state));
            }
        }

        return changes;
    }

    /// <summary>Connection events (attempt start and outcome, SDK connection-state changes), in log order.</summary>
    public IReadOnlyList<LoggedConnectionEvent> ConnectionEvents()
    {
        var events = new List<LoggedConnectionEvent>();
        foreach (var entry in Logs.Entries)
        {
            if (entry.Properties.TryGetValue("Outcome", out var outcome) && outcome is string text
                && entry.Properties.ContainsKey("EndpointUrl"))
            {
                events.Add(new LoggedConnectionEvent(entry.Timestamp, text));
            }
        }

        return events;
    }

    /// <summary>Writes the per-test files and starts the host against the shared OPC PLC.</summary>
    /// <param name="rig">Rig with the broker and OPC PLC.</param>
    /// <param name="device">Device and tag configuration of the test.</param>
    /// <param name="output">Test output, which receives the service log and the OPC PLC log on dispose.</param>
    /// <param name="server">OPC PLC the device's endpoint points at, for its log. The shared one by default.</param>
    /// <param name="secrets">Secret store of the test. Empty by default.</param>
    public static async Task<ServiceUnderTest> StartAsync(RigFixture rig, TestDeviceConfiguration device, ITestOutputHelper output,
        OpcPlcServer? server = null, TestSecretStore? secrets = null)
    {
        server ??= rig.OpcPlc;
        var root = new TempDirectory();
        var pkiRoot = Path.Combine(root.Path, "pki");
        // OPC PLC's certificate is trusted up front, because auto-accept is off.
        var trusted = Directory.CreateDirectory(Path.Combine(pkiRoot, "trusted", "certs"));
        await File.WriteAllBytesAsync(Path.Combine(trusted.FullName, "opcplc.der"), server.Certificate);
        device.Write(Path.Combine(root.Path, DeviceFileName), pkiRoot);

        // The content root is the per-test folder, so no appsettings file of the build output is loaded:
        // configuration arrays merge by index, and the Tags of appsettings.Development.json would leak into the test.
        var builder = OpcUaDeviceServiceHost.CreateBuilder(
        [
            "--environment=Development",
            $"--contentRoot={root.Path}",
            "--urls=http://127.0.0.1:0"
        ]);
        builder.Configuration.AddJsonFile(Path.Combine(root.Path, DeviceFileName), optional: false, reloadOnChange: true);
        // Not in a JSON file: broker credentials come only from the environment or memory (SDS-OPC-248).
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.Uri)}"] = rig.ServiceBrokerUri.ToString()
        });
        ((IConfigurationBuilder)builder.Configuration).Add(secrets ?? new TestSecretStore());
        var logs = new LogCapture();
        builder.Logging.AddProvider(logs);

        var app = OpcUaDeviceServiceHost.Build(builder);
        var metrics = new MetricsCapture(app.Services.GetRequiredService<IMeterFactory>(), OpcUaDeviceMetrics.MeterName);
        var service = new ServiceUnderTest(app, root, server, output, logs, metrics);
        try
        {
            await app.StartAsync();
        }
        catch
        {
            await service.DisposeAsync();
            throw;
        }

        return service;
    }

    /// <summary>Rewrites the per-test JSON file, and waits until the configuration has reloaded it.</summary>
    /// <remarks>The JSON provider reloads a changed file after a debounce of 250 ms, so the next load sees the new file only then.</remarks>
    public async Task RewriteConfigurationAsync(TestDeviceConfiguration device)
    {
        var reloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = ((IConfiguration)_app.Configuration).GetReloadToken().RegisterChangeCallback(_ => reloaded.TrySetResult(), null);
        device.Write(ConfigurationFile, PkiRoot);
        await reloaded.Task.WaitAsync(Eventually.DefaultDeadline);
    }

    /// <summary>Stops the host as a shutdown does, within <paramref name="timeout"/>.</summary>
    public async Task StopAsync(TimeSpan timeout)
    {
        _stopped = true;
        using var stop = new CancellationTokenSource(timeout);
        await _app.StopAsync(stop.Token);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_stopped)
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await _app.StopAsync(stop.Token);
            }
        }
        finally
        {
            await _app.DisposeAsync();
            Metrics.Dispose();
            _output.WriteLine("----- Service log -----");
            _output.WriteLine(Logs.Dump());
            _output.WriteLine("----- OPC PLC log (tail) -----");
            _output.WriteLine(await _server.LogTailAsync());
            _root.Dispose();
        }
    }
}

/// <summary>One device state change, from the service log.</summary>
internal sealed record LoggedStateChange(DateTimeOffset At, DeviceState Previous, DeviceState New);

/// <summary>One connection event, from the service log. <see cref="Outcome"/> is for example <c>AttemptStarted</c> or <c>Connected</c>.</summary>
internal sealed record LoggedConnectionEvent(DateTimeOffset At, string Outcome);
