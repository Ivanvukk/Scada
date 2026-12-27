using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// Stands in for the HTTPS interface of the TagService: the tags of the active job of one machine per device and their values.
/// </summary>
public sealed class FakeTagService
{
    /// <summary>Base address the JobService under test is given for the TagService.</summary>
    public static readonly Uri BaseUrl = new("https://tags.test/");

    private const string Jobs = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#Jobs/";
    private const string General = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#";

    private readonly Lock _lock = new();
    private readonly Dictionary<(Guid DeviceId, string Name), (Guid TagId, JsonNode? Value)> _tags = [];

    /// <summary>When true, every request fails as a refused connection.</summary>
    public bool Unreachable { get; set; }

    /// <summary>Quality of every value, 0 for Good.</summary>
    public int Quality { get; set; }

    /// <summary>Name of a value that has no tag, or null.</summary>
    public string? MissingTag { get; set; }

    /// <summary>Sets what the machine of <paramref name="deviceId"/> reports about its active job.</summary>
    public void Report(Guid deviceId, int status, string jobName, string mouldId = "M-0815", string recipe = "DS-4711")
    {
        lock (_lock)
        {
            Set("JobStatus", new JsonObject { ["value"] = status, ["name"] = "X" });
            Set("JobName", jobName);
            Set("MouldId", mouldId);
            Set("ProductionDatasetName", recipe);
        }

        void Set(string name, JsonNode value) =>
            _tags[(deviceId, name)] = (_tags.TryGetValue((deviceId, name), out var tag) ? tag.TagId : Guid.NewGuid(), value);
    }

    /// <summary>A new handler that answers from this fake, for the primary handler of the typed client.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (Unreachable)
        {
            throw new HttpRequestException("Connection refused (fake).");
        }

        lock (_lock)
        {
            var body = request.RequestUri!.AbsolutePath switch
            {
                "/api/tags" => new JsonArray([.. _tags.Where(t => t.Key.Name != MissingTag).Select(t => new JsonObject
                {
                    ["id"] = t.Value.TagId.ToString(),
                    ["name"] = t.Key.Name,
                    ["deviceId"] = t.Key.DeviceId.ToString(),
                    ["address"] = $"imm=IMM_A/{Jobs}{General}{(t.Key.Name == "JobStatus" ? "ActiveJobValues" : "ActiveJob")}/{General}{t.Key.Name}",
                })]),
                "/api/tag-values" => new JsonArray([.. _tags.Values.Where(t => request.RequestUri.Query.Contains($"tagId={t.TagId:D}")).Select(t => new JsonObject
                {
                    ["tagId"] = t.TagId.ToString(),
                    ["value"] = t.Value?.DeepClone(),
                    ["quality"] = Quality,
                    ["timestamp"] = "2026-12-27T08:00:00Z",
                })]),
                _ => null,
            };
            return body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Handler(FakeTagService fake) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fake.Answer(request));
    }
}
