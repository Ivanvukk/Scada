using Microsoft.EntityFrameworkCore;
using Scada.JobService.Devices;
using Scada.JobService.Endpoints;
using Scada.JobService.Jobs;
using Scada.JobService.Messaging;
using Scada.JobService.Persistence;
using Scada.JobService.Requests;
using Scada.Messaging;

// SDS-JOB-111 — Kestrel binds only the Kestrel:Endpoints:Https endpoint of appsettings.json
var builder = WebApplication.CreateBuilder(args);

// SDS-JOB-07, SDS-JOB-113 — Npgsql context on ConnectionStrings:JobDb
builder.Services.AddDbContext<JobDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString(JobDb)));

// SDS-JOB-34 — Job validator per request
builder.Services.AddScoped<JobRequestValidator>();
// SDS-JOB-34 — Job sender per request
builder.Services.AddScoped<JobSender>();
// SDS-JOB-145 — Recipe reader per request
builder.Services.AddScoped<RecipeReader>();
// SDS-JOB-34 — One call client for the service
builder.Services.AddSingleton<JobCallClient>();
// SDS-JOB-34, SDS-JOB-114 — Typed ManagementClient on ManagementService:BaseUrl
builder.Services.AddHttpClient<ManagementClient>((services, client) =>
    client.BaseAddress = services.GetRequiredService<IConfiguration>().GetValue<Uri>(ManagementClient.BaseUrlKey));
// SDS-JOB-169 — Typed EventClient on EventService:BaseUrl
builder.Services.AddHttpClient<EventClient>((services, client) =>
    client.BaseAddress = services.GetRequiredService<IConfiguration>().GetValue<Uri>(EventClient.BaseUrlKey));
// SDS-JOB-189 — Typed TagClient on TagService:BaseUrl
builder.Services.AddHttpClient<TagClient>((services, client) =>
    client.BaseAddress = services.GetRequiredService<IConfiguration>().GetValue<Uri>(TagClient.BaseUrlKey));
// SDS-JOB-190, SDS-JOB-192, SDS-JOB-193 — Job queues of the devices
builder.Services.AddSingleton<JobQueueMemory>();
builder.Services.AddScoped<MachineJobReader>();
builder.Services.AddScoped<JobQueueStepper>();
builder.Services.AddHostedService<JobQueueRunner>();
// SDS-JOB-170 — Job list requests of the machines
builder.Services.AddHostedService<JobListRequestWatcher>();
// SDS-JOB-55 — Clock of the request timestamp and SentAt
builder.Services.AddSingleton(TimeProvider.System);

// SDS-JOB-48 — Broker options of the call client
builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .ValidateOnStart();

// SDS-JOB-120 — Origins of Cors:AllowedOrigins, any header and method
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

// SDS-JOB-08 — Migrate once before the endpoints accept requests
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<JobDbContext>().Database.MigrateAsync();
}

// SDS-JOB-120 — CORS for the Production UI origin
app.UseCors();

app.MapJobEndpoints();
app.MapJobQueueEndpoints();
app.MapDeviceEndpoints();

await app.RunAsync();

/// <summary>Entry point of the JobService.</summary>
// SDS-JOB-111 — Entry point of the Web SDK project
public partial class Program
{
    /// <summary>Connection string name of the JobService database.</summary>
    // SDS-JOB-113 — Connection string key ConnectionStrings:JobDb
    internal const string JobDb = "JobDb";

    /// <summary>Configuration key of the origins the CORS policy allows.</summary>
    internal const string AllowedOriginsKey = "Cors:AllowedOrigins";
}
