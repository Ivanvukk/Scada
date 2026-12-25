using Scada.Messaging;
using Scada.TagService.Endpoints;
using Scada.TagService.Messaging;
using Scada.TagService.Tags;
using Scada.TagService.Values;

// SDS-TWT-02 — Kestrel binds the Kestrel:Endpoints:Https endpoint of the configuration
var builder = WebApplication.CreateBuilder(args);

// SDS-TWT-04 — Broker options from section RabbitMq
builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .ValidateOnStart();

// SDS-TWT-10 — One current value store for the service
builder.Services.AddSingleton<CurrentValueStore>();
// SDS-TWT-05 — Tag value consumer as a hosted service
builder.Services.AddHostedService<TagValueConsumer>();
// SDS-TWT-12 — Typed ManagementClient on ManagementService:BaseUrl
builder.Services.AddHttpClient<ManagementClient>((services, client) =>
    client.BaseAddress = services.GetRequiredService<IConfiguration>().GetValue<Uri>(ManagementClient.BaseUrlKey));

// SDS-MLD-11 — One action call client for the service
builder.Services.AddSingleton<ActionCallClient>();
// SDS-MLD-12 — System clock for the reply wait
builder.Services.AddSingleton(TimeProvider.System);

// SDS-TWT-18 — Problem details for the exception handler
builder.Services.AddProblemDetails();

// SDS-TWT-03 — Origins of Cors:AllowedOrigins, any header and method
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

// SDS-TWT-18 — Exception handler before CORS, so a 500 keeps CORS headers
app.UseExceptionHandler();
// SDS-TWT-03 — CORS for the Production UI origin
app.UseCors();

app.MapTagEndpoints();
app.MapDeviceEndpoints();

await app.RunAsync();

/// <summary>Entry point of the TagService.</summary>
// SDS-TWT-01 — Entry point of the Web SDK project
public partial class Program
{
    /// <summary>Configuration key of the origins the CORS policy allows.</summary>
    internal const string AllowedOriginsKey = "Cors:AllowedOrigins";
}
