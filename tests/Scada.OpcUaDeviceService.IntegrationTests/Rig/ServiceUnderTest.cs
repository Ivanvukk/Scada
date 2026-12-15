using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scada.OpcUaDeviceService.Messaging;
using Xunit.Abstractions;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// The real service host, started in the test process from <see cref="OpcUaDeviceServiceHost"/> in environment Development.
/// The test only adds a log capture provider and a metrics observer, it never replaces a service component.
/// </summary>
internal sealed class ServiceUnderTest : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TempDirectory _root;
    private readonly RigFixture _rig;
    private readonly ITestOutputHelper _output;

    private ServiceUnderTest(WebApplication app, TempDirectory root, RigFixture rig, ITestOutputHelper output, LogCapture logs, MetricsCapture metrics)
    {
        _app = app;
        _root = root;
        _rig = rig;
        _output = output;
        Logs = logs;
        Metrics = metrics;
    }

    /// <summary>Structured log entries of the service.</summary>
    public LogCapture Logs { get; }

    /// <summary>Measurements of the service's meter.</summary>
    public MetricsCapture Metrics { get; }

    /// <summary>Path of the per-test JSON file, for tests that change the configuration.</summary>
    public string ConfigurationFile => Path.Combine(_root.Path, DeviceFileName);

    /// <summary>Per-test PKI root.</summary>
    public string PkiRoot => Path.Combine(_root.Path, "pki");

    private const string DeviceFileName = "device.json";

    /// <summary>Writes the per-test files and starts the host.</summary>
    /// <param name="rig">Rig with the broker and OPC PLC.</param>
    /// <param name="device">Device and tag configuration of the test.</param>
    /// <param name="output">Test output, which receives the service log and the OPC PLC log on dispose.</param>
    public static async Task<ServiceUnderTest> StartAsync(RigFixture rig, TestDeviceConfiguration device, ITestOutputHelper output)
    {
        var root = new TempDirectory();
        var pkiRoot = Path.Combine(root.Path, "pki");
        // OPC PLC's certificate is trusted up front, because auto-accept is off.
        var trusted = Directory.CreateDirectory(Path.Combine(pkiRoot, "trusted", "certs"));
        await File.WriteAllBytesAsync(Path.Combine(trusted.FullName, "opcplc.der"), rig.OpcPlcCertificate);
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
        var logs = new LogCapture();
        builder.Logging.AddProvider(logs);

        var app = OpcUaDeviceServiceHost.Build(builder);
        var metrics = new MetricsCapture(app.Services.GetRequiredService<IMeterFactory>(), OpcUaDeviceMetrics.MeterName);
        var service = new ServiceUnderTest(app, root, rig, output, logs, metrics);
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

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await _app.StopAsync(stop.Token);
        }
        finally
        {
            await _app.DisposeAsync();
            Metrics.Dispose();
            _output.WriteLine("----- Service log -----");
            _output.WriteLine(Logs.Dump());
            _output.WriteLine("----- OPC PLC log (tail) -----");
            _output.WriteLine(await _rig.OpcPlcLogTailAsync());
            _root.Dispose();
        }
    }
}
