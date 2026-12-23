using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scada.Domain.Devices;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Processing;
using Xunit.Abstractions;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// The real service host, started in the test process from <see cref="OpcUaDeviceServiceHost"/>, in environment Development
/// unless <see cref="ServiceStartOptions.Environment"/> names another.
/// The test only adds a log capture provider, a metrics observer, and its secret store. It replaces no service component,
/// except that <see cref="ServiceStartOptions.ValueQueueCapacity"/> builds the value pipeline with a smaller capacity.
/// </summary>
internal sealed class ServiceUnderTest : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TempDirectory _root;
    private readonly OpcPlcServer _server;
    private readonly ITestOutputHelper _output;
    private readonly bool _ownsRoot;
    private bool _stopped;

    private ServiceUnderTest(WebApplication app, TempDirectory root, bool ownsRoot, OpcPlcServer server, ITestOutputHelper output,
        LogCapture logs, MetricsCapture metrics)
    {
        _app = app;
        _root = root;
        _ownsRoot = ownsRoot;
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

    /// <summary>Base address of the service's HTTP endpoints, for example the health checks.</summary>
    public Uri BaseAddress => new(_app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());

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
        OpcPlcServer? server = null, TestSecretStore? secrets = null, ServiceStartOptions? options = null)
    {
        server ??= rig.OpcPlc;
        options ??= new ServiceStartOptions();
        var root = options.ContentRoot ?? new TempDirectory();
        var pkiRoot = Path.Combine(root.Path, "pki");
        if (options.TrustServer)
        {
            // OPC PLC's certificate is trusted up front, because auto-accept is off.
            var trusted = Directory.CreateDirectory(Path.Combine(pkiRoot, "trusted", "certs"));
            await File.WriteAllBytesAsync(Path.Combine(trusted.FullName, "opcplc.der"), server.Certificate);
        }

        device.Write(Path.Combine(root.Path, DeviceFileName), pkiRoot);

        // The content root is the per-test folder, so no appsettings file of the build output is loaded:
        // configuration arrays merge by index, and the Tags of appsettings.Development.json would leak into the test.
        var builder = OpcUaDeviceServiceHost.CreateBuilder(
        [
            $"--environment={options.Environment}",
            $"--contentRoot={root.Path}",
            "--urls=http://127.0.0.1:0"
        ]);
        if (options.LoadShippedAppSettings)
        {
            // The service's own appsettings.json from the build output, below the test's file.
            builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: false, reloadOnChange: false);
        }

        builder.Configuration.AddJsonFile(Path.Combine(root.Path, DeviceFileName), optional: false, reloadOnChange: true);
        // Not in a JSON file: broker credentials come only from the environment or memory (SDS-OPC-248).
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.Uri)}"] = rig.ServiceBrokerUri.ToString(),
            // SDS-CMP-223 — The rig's PostgreSQL as the event store
            [$"ConnectionStrings:{OpcUaDeviceServiceHost.EventStoreConnectionName}"] = rig.StoresConnectionString,
            // SDS-CMP-223 — The rig's PostgreSQL as the alarm store
            [$"ConnectionStrings:{OpcUaDeviceServiceHost.AlarmStoreConnectionName}"] = rig.StoresConnectionString
        });
        builder.Configuration.AddInMemoryCollection(options.ExtraConfiguration);
        ((IConfigurationBuilder)builder.Configuration).Add(secrets ?? new TestSecretStore());
        var logs = new LogCapture();
        builder.Logging.AddProvider(logs);
        options.ConfigureBuilder?.Invoke(builder);
        if (options.ValueQueueCapacity is { } capacity)
        {
            // SDS-OPC-332: the test-only constructor, registered after the host's own, so it replaces only the capacity.
            builder.Services.AddSingleton(sp => new TagValuePipeline(
                sp.GetRequiredService<ITagValuePublisher>(),
                sp.GetRequiredService<DeadbandFilter>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IOptions<PublishingOptions>>(),
                sp.GetRequiredService<OpcUaDeviceMetrics>(),
                sp.GetRequiredService<ILogger<TagValuePipeline>>(),
                capacity));
        }

        var app = OpcUaDeviceServiceHost.Build(builder);
        var metrics = new MetricsCapture(app.Services.GetRequiredService<IMeterFactory>(), OpcUaDeviceMetrics.MeterName);
        var service = new ServiceUnderTest(app, root, options.ContentRoot is null, server, output, logs, metrics);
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
            if (_ownsRoot)
            {
                _root.Dispose();
            }
        }
    }
}

/// <summary>One device state change, from the service log.</summary>
internal sealed record LoggedStateChange(DateTimeOffset At, DeviceState Previous, DeviceState New);

/// <summary>One connection event, from the service log. <see cref="Outcome"/> is for example <c>AttemptStarted</c> or <c>Connected</c>.</summary>
internal sealed record LoggedConnectionEvent(DateTimeOffset At, string Outcome);

/// <summary>
/// Optional start settings of <see cref="ServiceUnderTest"/> that differ from the standard set-up.
/// </summary>
internal sealed record ServiceStartOptions
{
    /// <summary>
    /// Host environment. Development by default, where the JSON file is the configuration source. Production loads the
    /// configuration from <c>ManagementService:BaseUrl</c>, which the test sets in <see cref="ExtraConfiguration"/>.
    /// </summary>
    public string Environment { get; init; } = Microsoft.Extensions.Hosting.Environments.Development;

    /// <summary>Whether OPC PLC's certificate is copied to <c>{PkiRoot}/trusted</c> before start. On by default.</summary>
    public bool TrustServer { get; init; } = true;

    /// <summary>Further configuration keys, for example <c>Publishing:MaxBatchSize</c>.</summary>
    public IReadOnlyDictionary<string, string?> ExtraConfiguration { get; init; } = new Dictionary<string, string?>();

    /// <summary>
    /// Capacity of the value queue in place of the fixed 100,000, passed in code to the pipeline's test-only constructor. None by default.
    /// </summary>
    public int? ValueQueueCapacity { get; init; }

    /// <summary>Content root to reuse, for a restart with the same PKI folder. The test owns and deletes it.</summary>
    public TempDirectory? ContentRoot { get; init; }

    /// <summary>
    /// Whether the shipped <c>appsettings.json</c> is loaded below the test's file, for a test of a shipped setting such as the
    /// OPC UA stack log level. Its <c>Device</c> and empty <c>Tags</c> are overridden by the test's file.
    /// </summary>
    public bool LoadShippedAppSettings { get; init; }

    /// <summary>Adds observers to the host builder, for example a log exporter. It never replaces a service component.</summary>
    public Action<WebApplicationBuilder>? ConfigureBuilder { get; init; }
}
