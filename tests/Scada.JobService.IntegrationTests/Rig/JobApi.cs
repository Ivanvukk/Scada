using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Scada.JobService.Persistence;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// Black-box helpers for the job operations, plus one helper that sets the send fields in the database.
/// </summary>
internal static class JobApi
{
    public const string Jobs = "/api/jobs";

    // Days between two unique days, left free for a test that also uses the days after its own.
    private const int DayStride = 10;

    private static int _calls;

    /// <summary>A planned day no other call returns, so day lists of the shared database hold only this test's jobs.</summary>
    public static DateOnly UniqueDay() => new DateOnly(2100, 1, 1).AddDays(Interlocked.Increment(ref _calls) * DayStride);

    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A valid job with every item set.</summary>
    public static JsonObject NewJob(Guid deviceId, DateOnly day, string? jobName = null, string plannedStart = "08:30") => new()
    {
        ["deviceId"] = deviceId.ToString(),
        ["plannedDay"] = Day(day),
        ["plannedStart"] = plannedStart,
        ["jobName"] = jobName ?? $"JOB_{Guid.NewGuid():N}",
        ["jobDescription"] = "Housing, black",
        ["customerName"] = "Example Customer",
        ["productionDatasetName"] = "DS-4711",
        ["productionDatasetDescription"] = "Dataset for housing",
        ["material"] = "PA6 GF30",
        ["productName"] = "Housing",
        ["productDescription"] = "Ünïcode ✓ and \"quotes\"",
        ["continueAtJobEnd"] = true,
        ["nominalParts"] = 5_000_000_000L,
        ["nominalBoxParts"] = 250,
        ["expectedCycleTime"] = 12.5,
        ["mouldId"] = "M-0815",
        ["numCavities"] = 4,
    };

    public static StringContent Json(string text) => new(text, Encoding.UTF8, "application/json");

    /// <summary>Asserts a ValidationProblemDetails response with status 422 and returns its errors member.</summary>
    public static async Task<JsonObject> AssertConfigurationErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonObject>();
        return problem!["errors"]!.AsObject();
    }

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, JsonObject body) =>
        client.PostAsync(Jobs, Json(body.ToJsonString()));

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, JsonObject body) =>
        client.PutAsync($"{Jobs}/{id}", Json(body.ToJsonString()));

    /// <summary>Creates a job and returns its identifier.</summary>
    public static async Task<Guid> CreateAsync(HttpClient client, JsonObject body)
    {
        using var response = await PostAsync(client, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonObject>();
        return Id(created!);
    }

    /// <summary>Reads one job as raw JSON, or null on 404.</summary>
    public static async Task<JsonObject?> GetAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{Jobs}/{id}");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonObject>();
    }

    /// <summary>Lists the jobs of one planned day as raw JSON.</summary>
    public static async Task<JsonArray> ListAsync(HttpClient client, DateOnly day)
    {
        using var response = await client.GetAsync($"{Jobs}?day={Day(day)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonArray>())!;
    }

    public static Guid Id(JsonNode job) => Guid.Parse(job["id"]!.GetValue<string>());

    /// <summary>The job data of <paramref name="job"/>, without its id and send fields.</summary>
    public static JsonObject Items(JsonObject job)
    {
        var copy = job.DeepClone().AsObject();
        copy.Remove("id");
        copy.Remove("sendState");
        copy.Remove("sentAt");
        copy.Remove("sendFailureReason");
        copy.Remove("runState");
        return copy;
    }

    /// <summary>Sets the send fields of a stored job directly in the database, as a send would.</summary>
    public static async Task SetSendStateAsync(
        JobServiceFactory service, Guid id, JobSendState state, DateTime? sentAt, string? reason)
    {
        await using var scope = service.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JobDbContext>();
        var job = await db.Jobs.FindAsync(id);
        job!.SendState = state;
        job.SentAt = sentAt;
        job.SendFailureReason = reason;
        await db.SaveChangesAsync();
    }
}
