using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// Stands in for the HTTPS interface of the EventService: answers the latest event records of one event type.
/// </summary>
public sealed class FakeEventService
{
    /// <summary>Base address the JobService under test is given for the EventService.</summary>
    public static readonly Uri BaseUrl = new("https://events.test/");

    private readonly ConcurrentQueue<(Guid DeviceId, string EventId, string TypeName)> _events = new();
    private int _answers;

    /// <summary>When true, every request fails as a refused connection.</summary>
    public bool Unreachable { get; set; }

    /// <summary>Number of requests answered with event records.</summary>
    public int Answers => Volatile.Read(ref _answers);

    /// <summary>Adds an event record of a device.</summary>
    public void AddEvent(Guid deviceId, string typeName = "RequestCyclicJobListEventType") =>
        _events.Enqueue((deviceId, Guid.NewGuid().ToString("N"), typeName));

    /// <summary>A new handler that answers from this fake, for the primary handler of the typed client.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (Unreachable)
        {
            throw new HttpRequestException("Connection refused (fake).");
        }

        const string Prefix = "/api/events/latest?eventTypeName=";
        var path = request.RequestUri!.PathAndQuery;
        if (request.Method != HttpMethod.Get || !path.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var body = new JsonArray([.. _events.Reverse().Where(e => e.TypeName == path[Prefix.Length..]).Select(e => new JsonObject
        {
            ["deviceId"] = e.DeviceId.ToString(),
            ["eventId"] = e.EventId,
            ["eventTypeName"] = e.TypeName,
        })]);
        Interlocked.Increment(ref _answers);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private sealed class Handler(FakeEventService fake) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fake.Answer(request));
    }
}
