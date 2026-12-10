using System.Threading.Channels;
using Opc.Ua;
using Scada.OpcUaDeviceService;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;

var builder = Host.CreateApplicationBuilder(args);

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
builder.Services.AddSingleton<IDeviceConfigurationProvider, AppSettingsDeviceConfigurationProvider>();
builder.Services.AddSingleton<ICredentialProvider, ConfigurationCredentialProvider>();
builder.Services.AddSingleton(TimeProvider.System);

// SDS-OPC-100, SDS-OPC-101 — Value channel and batch settings from section Publishing
builder.Services.AddOptions<PublishingOptions>()
    .Bind(builder.Configuration.GetSection(PublishingOptions.SectionName))
    .Validate(o => o.QueueCapacity > 0 && o.MaxBatchSize > 0, "Publishing:QueueCapacity and Publishing:MaxBatchSize must be > 0.")
    .ValidateOnStart();
// SDS-OPC-247, SDS-OPC-248 — RabbitMq:Uri only from environment or user secrets
builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .ValidateOnStart();

// SDS-OPC-95 — RabbitMQ publisher replaces LoggingTagValuePublisher
builder.Services.AddSingleton<RabbitMqTagValuePublisher>();
builder.Services.AddSingleton<ITagValuePublisher>(sp => sp.GetRequiredService<RabbitMqTagValuePublisher>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<RabbitMqTagValuePublisher>());

// SDS-OPC-91 — Pipeline with its value and Bad readers
builder.Services.AddSingleton<TagValuePipeline>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TagValuePipeline>());

// SDS-OPC-41 — One new connection per attempt
builder.Services.AddSingleton<Func<IOpcUaConnection>>(sp => () => ActivatorUtilities.CreateInstance<OpcUaConnection>(sp));

// SDS-OPC-30 — Single-reader command channel from consumer to worker
builder.Services.AddSingleton(Channel.CreateUnbounded<DeviceCommand>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false }));
// SDS-OPC-29 — Consume configuration changes and start and stop commands
builder.Services.AddHostedService<ManagementMessageConsumer>();

builder.Services.AddHostedService<OpcUaDeviceWorker>();

var host = builder.Build();
host.Run();
