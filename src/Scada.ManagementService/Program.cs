using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scada.ManagementService.Endpoints;
using Scada.ManagementService.Jobs;
using Scada.ManagementService.Messaging;
using Scada.ManagementService.Persistence;
using Scada.ManagementService.Requests;
using Scada.Messaging;

// SDS-CFG-02 — Kestrel binds only the Kestrel:Endpoints:Https endpoint of appsettings.json
var builder = WebApplication.CreateBuilder(args);

// SDS-CFG-03 — Web defaults: camelCase names, enums as integers
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Clear();
});

// SDS-CFG-06, SDS-CFG-07 — Npgsql context on ConnectionStrings:ManagementDb
builder.Services.AddDbContext<ManagementDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString(ManagementDb)));

// SDS-CFG-24, SDS-CFG-26 — Validator per request, on the request's context
builder.Services.AddScoped<DeviceRequestValidator>();
// SDS-CFG-45, SDS-CFG-46 — Tag validator per request, on the request's context
builder.Services.AddScoped<TagRequestValidator>();
// SDS-JOB-34 — Job validator per request
builder.Services.AddScoped<JobRequestValidator>();
// SDS-JOB-34 — Job sender per request
builder.Services.AddScoped<JobSender>();
// SDS-JOB-34 — One call client for the service
builder.Services.AddSingleton<JobCallClient>();
// SDS-CFG-17, SDS-CFG-18 — Clock for UpdatedAt and ArchivedAt
builder.Services.AddSingleton(TimeProvider.System);

// SDS-MD-02 — RabbitMq:Uri, default amqp://localhost:5672/
builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .ValidateOnStart();
// SDS-MD-29 — Consume discovery result messages
builder.Services.AddHostedService<DiscoveryResultConsumer>();

var app = builder.Build();

// SDS-CFG-11 — Migrate once before the endpoints accept requests
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().Database.MigrateAsync();
}

// SDS-UI-01 — Serve the built UI from wwwroot, no authentication
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapDeviceEndpoints();
app.MapTagEndpoints();
// SDS-JOB-22 — Job endpoints beside the tag endpoints
app.MapJobEndpoints();
app.MapConfigurationEndpoint();
app.MapMachineDescriptionEndpoints();

// SDS-UI-02 — Client routes outside api/ load index.html
app.MapFallbackToFile(UiFallbackPattern, "index.html");

await app.RunAsync();

/// <summary>Entry point of the ManagementService.</summary>
// SDS-CFG-01 — Entry point of the Web SDK project
public partial class Program
{
    /// <summary>Connection string name of the ManagementService database.</summary>
    internal const string ManagementDb = "ManagementDb";

    /// <summary>Route pattern of the UI fallback: any non-file path that does not start with <c>api/</c>.</summary>
    // SDS-UI-02 — Fallback pattern excluding api/ paths
    internal const string UiFallbackPattern = "{*path:nonfile:regex(^(?!api/))}";
}
