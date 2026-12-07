using Opc.Ua;
using Scada.OpcUaDeviceService;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<ITelemetryContext>(sp => new ServiceProviderTelemetryContext(sp));
builder.Services.AddSingleton<OpcUaApplicationFactory>();
builder.Services.AddSingleton<DeadbandFilter>();
builder.Services.AddSingleton<OpcUaUserIdentityFactory>();
builder.Services.AddSingleton<IDeviceConfigurationProvider, AppSettingsDeviceConfigurationProvider>();
builder.Services.AddSingleton<ICredentialProvider, ConfigurationCredentialProvider>();
builder.Services.AddSingleton<ITagValuePublisher, LoggingTagValuePublisher>();
builder.Services.AddHostedService<OpcUaDeviceWorker>();

var host = builder.Build();
host.Run();
