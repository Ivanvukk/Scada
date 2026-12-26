using Npgsql;
using Scada.AlarmService.Diagnostics;
using Scada.AlarmService.Endpoints;
using Scada.AlarmService.Partitions;
using Scada.AlarmService.Projection;
using Scada.AlarmService.Schema;

// SDS-ALM-01 — Web host with schema initializer, maintenance loop, and projector
var builder = WebApplication.CreateBuilder(args);

// SDS-ALM-02, SDS-ALM-04 — Connection string from ConnectionStrings:AlarmStore, required
var connectionString = builder.Configuration.GetConnectionString(AlarmStoreConnectionName);
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException($"ConnectionStrings:{AlarmStoreConnectionName} is not set.");
}

// SDS-ALM-03 — One NpgsqlDataSource and the system clock
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SchemaInitializer>();
// SDS-ALM-23 — Partition maintenance loop
builder.Services.AddHostedService<PartitionMaintenanceService>();
// SDS-ALM-28 — Projector loop
builder.Services.AddHostedService<AlarmProjectionService>();
// SDS-ALM-21 — Health check services for MapHealthChecks
builder.Services.AddHealthChecks();

// SDS-ALM-72 — Origins of Cors:AllowedOrigins, any header and method
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));
// SDS-ALM-72 — Problem details for the exception handler
builder.Services.AddProblemDetails();
// SDS-ALM-72 — Invalid parameters answer 400 in every environment
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

var app = builder.Build();

// SDS-ALM-72 — Exception handler before CORS, so a 500 keeps CORS headers
app.UseExceptionHandler();
// SDS-ALM-72 — CORS for the Production UI origin
app.UseCors();

// SDS-ALM-05 — Schema scripts run before the maintenance loop and projector start
await app.Services.GetRequiredService<SchemaInitializer>().RunAsync(CancellationToken.None);

app.MapHealthEndpoints();
// SDS-ALM-69 — Latest alarms endpoint beside the health endpoint
app.MapAlarmEndpoints();

await app.RunAsync();

/// <summary>Entry point of the AlarmService.</summary>
// SDS-ALM-01 — Entry point of the Web SDK project
public partial class Program
{
    /// <summary>Name of the Alarm store connection string under <c>ConnectionStrings</c>.</summary>
    // SDS-ALM-02 — Connection string name AlarmStore
    internal const string AlarmStoreConnectionName = "AlarmStore";

    /// <summary>Configuration key of the origins the CORS policy allows.</summary>
    internal const string AllowedOriginsKey = "Cors:AllowedOrigins";
}
