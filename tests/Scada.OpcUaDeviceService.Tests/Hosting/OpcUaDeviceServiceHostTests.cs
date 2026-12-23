using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using Npgsql;
using OpenTelemetry.Logs;
using Scada.Domain.Devices;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.Tests.Hosting;

/// <summary>
/// Checks the composed host: registrations, endpoints, telemetry, and logging, without starting it.
/// </summary>
public sealed class OpcUaDeviceServiceHostTests : IAsyncDisposable
{
    private static readonly Guid DeviceId = Guid.Parse("6f1c2d3e-4b5a-4c6d-8e7f-90a1b2c3d4e5");

    private const string EventStoreHost = "event-store.test";

    private const string AlarmStoreHost = "alarm-store.test";

    private readonly List<(IReadOnlyDictionary<string, object> Resource, string? Message)> _exported = [];
    private WebApplication? _app;

    private WebApplication Build(Action<WebApplicationBuilder>? configure = null, string environment = "Production")
    {
        var builder = OpcUaDeviceServiceHost.CreateBuilder(
            [$"--Device:Id={DeviceId}", $"--environment={environment}", $"--ConnectionStrings:EventStore=Host={EventStoreHost}",
                $"--ConnectionStrings:AlarmStore=Host={AlarmStoreHost}"]);
        configure?.Invoke(builder);
        _app = OpcUaDeviceServiceHost.Build(builder);
        return _app;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.7")]
    [Trait("Requirement", "SDS-OPC-261")]
    [Trait("Requirement", "SDS-OPC-279")]
    public void Exported_log_records_carry_the_device_id_from_the_configuration()
    {
        var app = Build(builder => builder.Services.ConfigureOpenTelemetryLoggerProvider(
            logging => logging.AddProcessor(new SimpleLogRecordExportProcessor(new CapturingExporter(_exported)))));

        app.Services.GetRequiredService<ILogger<OpcUaDeviceServiceHostTests>>().LogInformation("Entry without a device name");

        var (resource, message) = Assert.Single(_exported, e => e.Message == "Entry without a device name");
        Assert.Equal(DeviceId.ToString(), resource[OpcUaDeviceServiceHost.DeviceIdAttribute]);
        Assert.NotNull(message);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.4")]
    [Trait("Requirement", "FDS-OPC-20.5")]
    [Trait("Requirement", "SDS-OPC-143")]
    [Trait("Requirement", "SDS-OPC-144")]
    public async Task Health_endpoints_are_mapped_and_ready_runs_the_device_state_check()
    {
        var app = Build();
        var health = app.Services.GetRequiredService<HealthCheckService>();

        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText).ToArray();
        var ready = await health.CheckHealthAsync(HealthEndpoints.Ready.Predicate);
        var live = await health.CheckHealthAsync(HealthEndpoints.Live.Predicate);

        Assert.Contains(HealthEndpoints.LivePath, routes);
        Assert.Contains(HealthEndpoints.ReadyPath, routes);
        Assert.Equal(HealthStatus.Unhealthy, Assert.Single(ready.Entries, e => e.Key == "device-state").Value.Status);
        Assert.Equal(HealthStatus.Healthy, live.Status);
        Assert.Empty(live.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-21.1")]
    [Trait("Requirement", "SDS-OPC-148")]
    public void Device_state_gauge_reports_the_state_of_the_registered_worker()
    {
        var app = Build();
        var meterFactory = app.Services.GetRequiredService<IMeterFactory>();
        var observed = new List<int>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Scope == meterFactory && instrument.Name == OpcUaDeviceMetrics.DeviceStateName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<int>((_, value, _, _) => observed.Add(value));
        listener.Start();
        app.Services.GetRequiredService<OpcUaDeviceMetrics>();

        listener.RecordObservableInstruments();

        Assert.Equal([(int)app.Services.GetRequiredService<OpcUaDeviceWorker>().State], observed);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.1")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "SDS-OPC-140")]
    public void Console_logs_use_the_json_formatter()
    {
        var app = Build();

        var options = app.Services.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>().CurrentValue;

        Assert.Equal(ConsoleFormatterNames.Json, options.FormatterName);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-22.1")]
    [Trait("Requirement", "SDS-OPC-154")]
    public async Task One_worker_is_registered_for_the_device_of_the_configured_device_id()
    {
        var app = Build(environment: "Development");

        var workers = app.Services.GetServices<IHostedService>().OfType<OpcUaDeviceWorker>().ToArray();
        var configuration = await app.Services.GetRequiredService<IDeviceConfigurationProvider>().GetConfigurationAsync(CancellationToken.None);

        Assert.Same(app.Services.GetRequiredService<OpcUaDeviceWorker>(), Assert.Single(workers));
        Assert.Equal(DeviceId, configuration.Device.Id);
        Assert.Equal(DeviceState.Stopped, workers[0].State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "FDS-OPC-01.6")]
    [Trait("Requirement", "SDS-OPC-02")]
    [Trait("Requirement", "SDS-OPC-04")]
    public void Outside_development_the_configuration_comes_only_from_management_service()
    {
        var app = Build(environment: "Production");

        var provider = Assert.Single(app.Services.GetServices<IDeviceConfigurationProvider>());

        Assert.IsType<ManagementServiceConfigurationProvider>(provider);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "SDS-OPC-295")]
    public void Management_service_client_times_out_after_5000_ms()
    {
        var app = Build(environment: "Production");

        using var client = app.Services.GetRequiredService<System.Net.Http.IHttpClientFactory>().CreateClient(nameof(IDeviceConfigurationProvider));

        Assert.Equal(TimeSpan.FromMilliseconds(5000), client.Timeout);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "SDS-OPC-04")]
    public void In_development_the_configuration_comes_from_the_local_appsettings()
    {
        var app = Build(environment: "Development");

        var provider = Assert.Single(app.Services.GetServices<IDeviceConfigurationProvider>());

        Assert.IsType<AppSettingsDeviceConfigurationProvider>(provider);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "SDS-OPC-131")]
    [Trait("Requirement", "SDS-OPC-132")]
    public void Device_state_publisher_is_the_worker_boundary_and_runs_as_a_hosted_service()
    {
        var app = Build();

        var publisher = app.Services.GetRequiredService<DeviceStatePublisher>();

        Assert.Same(publisher, app.Services.GetRequiredService<IDeviceStatePublisher>());
        Assert.Contains(publisher, app.Services.GetServices<IHostedService>());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "SDS-CMP-189")]
    [Trait("Requirement", "SDS-CMP-194")]
    [Trait("Requirement", "SDS-CMP-137")]
    public void Event_store_writer_is_a_singleton_on_ConnectionStrings_EventStore_and_the_event_queue_runs_as_a_hosted_service()
    {
        var app = Build();

        var writer = app.Services.GetRequiredService<IEventStoreWriter>();
        var queue = app.Services.GetRequiredService<EventQueue>();

        Assert.IsType<NpgsqlEventStoreWriter>(writer);
        Assert.Same(writer, app.Services.GetRequiredService<IEventStoreWriter>());
        Assert.Contains($"Host={EventStoreHost}", app.Services.GetRequiredService<NpgsqlDataSource>().ConnectionString);
        Assert.Contains(queue, app.Services.GetServices<IHostedService>());
        Assert.Same(queue, app.Services.GetRequiredService<PublishEvent>().Target);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.15")]
    [Trait("Requirement", "SDS-CMP-194")]
    public void Worker_receives_the_registered_event_queue_singleton()
    {
        var app = Build();

        var worker = app.Services.GetRequiredService<OpcUaDeviceWorker>();

        Assert.Same(app.Services.GetRequiredService<EventQueue>(), worker.EventQueue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "SDS-CMP-193")]
    public void Start_up_without_the_event_store_connection_string_fails_naming_the_key(string? connectionString)
    {
        var args = new List<string> { $"--Device:Id={DeviceId}", "--environment=Production" };
        if (connectionString is not null)
        {
            args.Add($"--ConnectionStrings:EventStore={connectionString}");
        }

        var builder = OpcUaDeviceServiceHost.CreateBuilder([.. args]);

        var error = Assert.Throws<InvalidOperationException>(() => _app = OpcUaDeviceServiceHost.Build(builder));
        Assert.Contains("ConnectionStrings:EventStore", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.7")]
    [Trait("Requirement", "FDS-CMP-06.9")]
    [Trait("Requirement", "SDS-CMP-210")]
    [Trait("Requirement", "SDS-CMP-211")]
    [Trait("Requirement", "SDS-CMP-212")]
    [Trait("Requirement", "SDS-CMP-213")]
    public void Alarm_store_writer_uses_the_keyed_data_source_on_ConnectionStrings_AlarmStore_and_the_alarm_queue_runs_as_a_hosted_service()
    {
        var app = Build();

        var writer = app.Services.GetRequiredService<IAlarmStoreWriter>();
        var queue = app.Services.GetRequiredService<AlarmQueue>();

        Assert.IsType<NpgsqlAlarmStoreWriter>(writer);
        Assert.Same(writer, app.Services.GetRequiredService<IAlarmStoreWriter>());
        Assert.Contains($"Host={AlarmStoreHost}", app.Services.GetRequiredKeyedService<NpgsqlDataSource>("AlarmStore").ConnectionString);
        Assert.Contains($"Host={EventStoreHost}", app.Services.GetRequiredService<NpgsqlDataSource>().ConnectionString);
        Assert.Contains(queue, app.Services.GetServices<IHostedService>());
        Assert.Same(queue, app.Services.GetRequiredService<PublishAlarm>().Target);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.9")]
    [Trait("Requirement", "FDS-OPC-26.9")]
    [Trait("Requirement", "SDS-CMP-210")]
    [Trait("Requirement", "SDS-OPC-395")]
    public void Worker_receives_the_registered_alarm_queue_and_system_alarm_writer_singletons()
    {
        var app = Build();

        var worker = app.Services.GetRequiredService<OpcUaDeviceWorker>();

        Assert.Same(app.Services.GetRequiredService<AlarmQueue>(), worker.AlarmQueue);
        Assert.Same(app.Services.GetRequiredService<SystemAlarmWriter>(), worker.SystemAlarmWriter);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [Trait("Requirement", "FDS-CMP-06.7")]
    [Trait("Requirement", "SDS-CMP-214")]
    public void Start_up_without_the_alarm_store_connection_string_fails_naming_the_key(string? connectionString)
    {
        var args = new List<string> { $"--Device:Id={DeviceId}", "--environment=Production", $"--ConnectionStrings:EventStore=Host={EventStoreHost}" };
        if (connectionString is not null)
        {
            args.Add($"--ConnectionStrings:AlarmStore={connectionString}");
        }

        var builder = OpcUaDeviceServiceHost.CreateBuilder([.. args]);

        var error = Assert.Throws<InvalidOperationException>(() => _app = OpcUaDeviceServiceHost.Build(builder));
        Assert.Contains("ConnectionStrings:AlarmStore", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "SDS-CMP-190")]
    public void Service_has_no_event_message_publisher_no_event_message_and_no_device_events_exchange()
    {
        var types = typeof(OpcUaDeviceServiceHost).Assembly.GetTypes();

        Assert.DoesNotContain(types, t => t.Name is "EventMessagePublisher" or "EventMessage");
        Assert.DoesNotContain(typeof(MessageContracts).GetFields(), f => f.IsLiteral && Equals(f.GetRawConstantValue(), "scada.device-events"));
    }

    /// <summary>Keeps every exported log record with the resource attributes of its provider.</summary>
    private sealed class CapturingExporter(List<(IReadOnlyDictionary<string, object> Resource, string? Message)> exported)
        : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            var resource = ParentProvider!.GetResource().Attributes.ToDictionary(a => a.Key, a => a.Value);
            foreach (var record in batch)
            {
                exported.Add((resource, record.FormattedMessage ?? record.Body));
            }

            return ExportResult.Success;
        }
    }
}
