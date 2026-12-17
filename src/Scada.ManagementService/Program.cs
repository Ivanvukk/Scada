using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scada.ManagementService.Endpoints;
using Scada.ManagementService.Persistence;
using Scada.ManagementService.Requests;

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
// SDS-CFG-17, SDS-CFG-18 — Clock for UpdatedAt and ArchivedAt
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

// SDS-CFG-11 — Migrate once before the endpoints accept requests
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().Database.MigrateAsync();
}

app.MapDeviceEndpoints();

await app.RunAsync();

/// <summary>Entry point of the ManagementService.</summary>
// SDS-CFG-01 — Entry point of the Web SDK project
public partial class Program
{
    /// <summary>Connection string name of the ManagementService database.</summary>
    internal const string ManagementDb = "ManagementDb";
}
