using Npgsql;
using Scada.EventService.Diagnostics;
using Scada.EventService.Endpoints;
using Scada.EventService.Partitions;
using Scada.EventService.Schema;

// SDS-EVT-34, SDS-EVT-38 — Web host, port from standard ASP.NET Core configuration
var builder = WebApplication.CreateBuilder(args);

// SDS-EVT-40 — Connection string from ConnectionStrings:EventStore, required
var connectionString = builder.Configuration.GetConnectionString(EventStoreConnectionName);
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException($"ConnectionStrings:{EventStoreConnectionName} is not set.");
}

// SDS-EVT-03 — One NpgsqlDataSource and the system clock
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SchemaInitializer>();
// SDS-EVT-14 — Partition maintenance loop
builder.Services.AddHostedService<PartitionMaintenanceService>();
// SDS-EVT-36 — Health check services for MapHealthChecks
builder.Services.AddHealthChecks();

var app = builder.Build();

// SDS-EVT-04 — Schema scripts run before the maintenance loop starts
await app.Services.GetRequiredService<SchemaInitializer>().RunAsync(CancellationToken.None);

app.MapHealthEndpoints();
// SDS-EVT-48 — Latest records endpoint beside the health endpoint
app.MapEventEndpoints();

await app.RunAsync();

/// <summary>Entry point of the EventService.</summary>
// SDS-EVT-34 — Entry point of the Web SDK project
public partial class Program
{
    /// <summary>Name of the Event store connection string under <c>ConnectionStrings</c>.</summary>
    // SDS-EVT-40 — Connection string name EventStore
    internal const string EventStoreConnectionName = "EventStore";
}
