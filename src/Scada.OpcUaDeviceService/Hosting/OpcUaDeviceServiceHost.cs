using System.Diagnostics.Metrics;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using Opc.Ua;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Npgsql;
using Scada.EventStore;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Calling;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Hosting;

/// <summary>
/// Composes the service host: logging, telemetry, options, services, hosted services, and health endpoints.
/// </summary>
public static class OpcUaDeviceServiceHost
{
    /// <summary>
    /// Name of the OpenTelemetry resource attribute that carries the device id.
    /// </summary>
    public const string DeviceIdAttribute = "scada.device.id";

    /// <summary>
    /// Name of the event store connection string under <c>ConnectionStrings</c>.
    /// </summary>
    // SDS-CMP-189 — Connection string name EventStore
    public const string EventStoreConnectionName = "EventStore";

    /// <summary>
    /// Name of the alarm store connection string under <c>ConnectionStrings</c>, also the key of its data source.
    /// </summary>
    // SDS-CMP-212 — Connection string name and data source key AlarmStore
    public const string AlarmStoreConnectionName = "AlarmStore";

    /// <summary>
    /// Creates the web application builder with every service of the device service registered.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>The configured builder.</returns>
    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        // SDS-OPC-143 — Web host for the health check endpoints
        var builder = WebApplication.CreateBuilder(args);

        // SDS-OPC-140 — JSON console formatter, template properties as JSON fields
        builder.Logging.AddJsonConsole();
        // SDS-OPC-151 — Count Error entries in scada.opcua.errors
        builder.Logging.Services.AddSingleton<ILoggerProvider, ErrorCountingLoggerProvider>();

        // SDS-OPC-147, SDS-OPC-261 — OpenTelemetry metrics and logs with the device id resource attribute
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => ConfigureResource(resource, builder.Configuration))
            .WithMetrics(metrics => metrics.AddMeter(OpcUaDeviceMetrics.MeterName).AddOtlpExporter())
            .WithLogging(logging => logging.AddOtlpExporter());
        // SDS-OPC-148 — Device state gauge reads OpcUaDeviceWorker.State
        builder.Services.AddSingleton(sp => new OpcUaDeviceMetrics(
            sp.GetRequiredService<IMeterFactory>(), () => sp.GetRequiredService<OpcUaDeviceWorker>().State));

        // SDS-OPC-142 — SDK logs routed through ServiceProviderTelemetryContext, filtered by Opc.Ua
        builder.Services.AddSingleton<ITelemetryContext>(sp => new ServiceProviderTelemetryContext(sp));
        // SDS-OPC-48 — PKI root from section OpcUa
        builder.Services.AddOptions<OpcUaOptions>()
            .Bind(builder.Configuration.GetSection(OpcUaOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<OpcUaApplicationFactory>();
        // SDS-OPC-53 — Application certificate expiry warnings
        builder.Services.AddHostedService<CertificateExpiryMonitor>();
        builder.Services.AddSingleton<DeadbandFilter>();
        builder.Services.AddSingleton<OpcUaUserIdentityFactory>();
        AddConfigurationProvider(builder);
        builder.Services.AddSingleton<ICredentialProvider, ConfigurationCredentialProvider>();
        builder.Services.AddSingleton(TimeProvider.System);

        // SDS-OPC-101 — Batch size from section Publishing
        builder.Services.AddOptions<PublishingOptions>()
            .Bind(builder.Configuration.GetSection(PublishingOptions.SectionName))
            .Validate(o => o.MaxBatchSize > 0, "Publishing:MaxBatchSize must be > 0.")
            .ValidateOnStart();
        // SDS-OPC-247, SDS-OPC-248 — RabbitMq:Uri only from environment or user secrets
        builder.Services.AddOptions<RabbitMqOptions>()
            .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
            .ValidateOnStart();

        // SDS-OPC-95 — RabbitMQ publisher replaces LoggingTagValuePublisher
        builder.Services.AddSingleton<RabbitMqTagValuePublisher>();
        builder.Services.AddSingleton<ITagValuePublisher>(sp => sp.GetRequiredService<RabbitMqTagValuePublisher>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<RabbitMqTagValuePublisher>());

        // SDS-OPC-131, SDS-OPC-132 — Device state publisher on changes and heartbeat
        builder.Services.AddSingleton<DeviceStatePublisher>();
        builder.Services.AddSingleton<IDeviceStatePublisher>(sp => sp.GetRequiredService<DeviceStatePublisher>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<DeviceStatePublisher>());

        // SDS-CMP-41 — Discovery result publisher for the EUROMAP 77 sessions
        builder.Services.AddSingleton<DiscoveryResultPublisher>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<DiscoveryResultPublisher>());
        // SDS-OPC-376 — Connections get the publish delegate, not the publisher
        builder.Services.AddSingleton<PublishDiscoveryResult>(sp => sp.GetRequiredService<DiscoveryResultPublisher>().PublishAsync);

        // SDS-CMP-189 — Event store writer on ConnectionStrings:EventStore from environment or user secrets
        builder.Services.AddSingleton(sp => NpgsqlDataSource.Create(
            sp.GetRequiredService<IConfiguration>().GetConnectionString(EventStoreConnectionName) ?? string.Empty));
        builder.Services.AddSingleton<IEventStoreWriter, NpgsqlEventStoreWriter>();
        // SDS-CMP-194, SDS-CMP-190 — Event queue singleton replaces the broker publisher
        builder.Services.AddSingleton<EventQueue>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<EventQueue>());
        // SDS-CMP-137 — Connections get the event delegate, not the queue
        builder.Services.AddSingleton<PublishEvent>(sp => sp.GetRequiredService<EventQueue>().EnqueueAsync);

        // SDS-CMP-212 — Keyed alarm store data source on ConnectionStrings:AlarmStore
        builder.Services.AddKeyedSingleton(AlarmStoreConnectionName, (sp, _) => NpgsqlDataSource.Create(
            sp.GetRequiredService<IConfiguration>().GetConnectionString(AlarmStoreConnectionName) ?? string.Empty));
        // SDS-CMP-213 — Alarm store writer on the keyed data source
        builder.Services.AddSingleton<IAlarmStoreWriter>(sp =>
            new NpgsqlAlarmStoreWriter(sp.GetRequiredKeyedService<NpgsqlDataSource>(AlarmStoreConnectionName)));
        // SDS-CMP-210 — Alarm queue singleton as a hosted service
        builder.Services.AddSingleton<AlarmQueue>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<AlarmQueue>());
        // SDS-CMP-211 — Connections get the alarm delegate, not the queue
        builder.Services.AddSingleton<PublishAlarm>(sp => sp.GetRequiredService<AlarmQueue>().EnqueueAsync);
        // SDS-OPC-395 — System alarm writer singleton for the worker
        builder.Services.AddSingleton<SystemAlarmWriter>();

        // SDS-OPC-91 — Pipeline with its value and Bad readers
        builder.Services.AddSingleton<TagValuePipeline>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<TagValuePipeline>());

        // SDS-OPC-41 — One new connection per attempt
        builder.Services.AddSingleton<Func<IOpcUaConnection>>(sp => () => ActivatorUtilities.CreateInstance<OpcUaConnection>(sp));

        // SDS-OPC-30 — Single-reader command channel from consumer to worker
        builder.Services.AddSingleton(Channel.CreateUnbounded<DeviceCommand>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false }));
        // SDS-OPC-29 — Consume configuration changes and start and stop commands
        builder.Services.AddHostedService<ManagementMessageConsumer>();

        // SDS-OPC-106 — Consume write requests and hand them to the handler
        builder.Services.AddSingleton<WriteRequestHandler>();
        builder.Services.AddHostedService<WriteRequestConsumer>();

        // SDS-CMP-07, SDS-CMP-70 — Call consumer, started by the worker for a companion profile
        builder.Services.AddSingleton<MethodCallHandler>();
        builder.Services.AddSingleton<MethodCallConsumer>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<MethodCallConsumer>());
        builder.Services.AddSingleton<Func<MethodCallConsumer>>(sp => sp.GetRequiredService<MethodCallConsumer>);

        // SDS-OPC-154 — One worker serving the single device of Device:Id
        builder.Services.AddSingleton<OpcUaDeviceWorker>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<OpcUaDeviceWorker>());

        // SDS-OPC-144 — Device state check tagged ready
        builder.Services.AddHealthChecks().AddCheck<DeviceStateHealthCheck>("device-state", tags: [DeviceStateHealthCheck.ReadyTag]);

        return builder;
    }

    /// <summary>
    /// Registers the configuration source: local appsettings in Development, ManagementService everywhere else.
    /// </summary>
    /// <param name="builder">Builder whose environment decides the source.</param>
    // SDS-OPC-04 — ManagementService outside Development, appsettings only in Development
    private static void AddConfigurationProvider(WebApplicationBuilder builder)
    {
        if (builder.Environment.IsDevelopment())
        {
            builder.Services.AddSingleton<IDeviceConfigurationProvider, AppSettingsDeviceConfigurationProvider>();
            return;
        }

        builder.Services.AddOptions<ManagementServiceOptions>().Bind(builder.Configuration.GetSection(ManagementServiceOptions.SectionName));
        // SDS-OPC-02, SDS-OPC-295 — Typed HttpClient with the base URL and 5000 ms timeout
        builder.Services.AddHttpClient<IDeviceConfigurationProvider, ManagementServiceConfigurationProvider>((sp, client) =>
        {
            client.BaseAddress = sp.GetRequiredService<IOptions<ManagementServiceOptions>>().Value.BaseUrl;
            client.Timeout = ManagementServiceConfigurationProvider.RequestTimeout;
        });
    }

    /// <summary>
    /// Builds the application and maps the health endpoints.
    /// </summary>
    /// <param name="builder">Builder from <see cref="CreateBuilder"/>.</param>
    /// <returns>The application, ready to run.</returns>
    public static WebApplication Build(WebApplicationBuilder builder)
    {
        // SDS-CMP-193 — Connection string ConnectionStrings:EventStore is required at start-up
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(EventStoreConnectionName)))
        {
            throw new InvalidOperationException($"ConnectionStrings:{EventStoreConnectionName} is not set.");
        }

        // SDS-CMP-214 — Connection string ConnectionStrings:AlarmStore is required at start-up
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(AlarmStoreConnectionName)))
        {
            throw new InvalidOperationException($"ConnectionStrings:{AlarmStoreConnectionName} is not set.");
        }

        var app = builder.Build();
        // SDS-OPC-143 — Map /health/live and /health/ready
        app.MapHealthEndpoints();
        return app;
    }

    /// <summary>
    /// Sets the service name and the device id resource attribute of every exported signal.
    /// </summary>
    /// <param name="resource">Resource builder of the OpenTelemetry providers.</param>
    /// <param name="configuration">Configuration holding <c>Device:Id</c>.</param>
    /// <returns>The same resource builder.</returns>
    // SDS-OPC-261 — Resource attribute scada.device.id from Device:Id
    internal static ResourceBuilder ConfigureResource(ResourceBuilder resource, IConfiguration configuration) => resource
        .AddService(OpcUaDeviceMetrics.MeterName)
        .AddAttributes([new KeyValuePair<string, object>(DeviceIdAttribute, configuration[DeviceIdConfiguration.Key] ?? string.Empty)]);
}
