using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// Stands in for the HTTPS interface of the ManagementService: answers the tag list, the device list, and the Machine description
/// of a device, as the TagService's typed client reads them.
/// </summary>
public sealed class FakeManagementService
{
    /// <summary>Base address the TagService under test is given for the ManagementService.</summary>
    public static readonly Uri BaseUrl = new("https://management.test/");

    /// <summary>Settings of a EUROMAP 77 device.</summary>
    public const string Euromap77Settings = """{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"Euromap77"}""";

    private readonly ConcurrentDictionary<Guid, JsonObject> _tags = new();
    private readonly ConcurrentDictionary<Guid, JsonObject> _devices = new();
    private readonly ConcurrentDictionary<Guid, string> _machineDescriptions = new();

    /// <summary>When true, every request fails as a refused connection.</summary>
    public bool Unreachable { get; set; }

    /// <summary>When set, every request is answered with this status and no body.</summary>
    public HttpStatusCode? FailWith { get; set; }

    /// <summary>Adds a tag with all fields of the ManagementService tag and returns its id.</summary>
    /// <param name="name">Name of the tag.</param>
    /// <param name="deviceId">Device of the tag, or a new id when null.</param>
    /// <param name="address">Address of the tag.</param>
    public Guid AddTag(string name, Guid? deviceId = null, string address = "ns=2;s=Temp")
    {
        var id = Guid.NewGuid();
        _tags[id] = new JsonObject
        {
            ["id"] = id.ToString(),
            ["deviceId"] = (deviceId ?? Guid.NewGuid()).ToString(),
            ["name"] = name,
            ["description"] = "Barrel temperature",
            ["tagType"] = 0,
            ["dataAccess"] = 0,
            ["dataType"] = 6,
            ["address"] = address,
            ["engineeringUnit"] = "°C",
            ["rawMin"] = null,
            ["rawMax"] = null,
            ["scaledMin"] = null,
            ["scaledMax"] = null,
            ["decimalPlaces"] = 1,
            ["scanRate"] = 1000,
            ["deadband"] = 0.0,
            ["isEnabled"] = true,
        };
        return id;
    }

    /// <summary>Adds a device with all fields of the ManagementService device and returns its id.</summary>
    /// <param name="name">Name of the device.</param>
    /// <param name="settings">Device settings as a JSON string.</param>
    public Guid AddDevice(string name, string settings = Euromap77Settings)
    {
        var id = Guid.NewGuid();
        _devices[id] = new JsonObject
        {
            ["id"] = id.ToString(),
            ["name"] = name,
            ["description"] = "Injection moulding machine",
            ["deviceType"] = 1,
            ["isEnabled"] = true,
            ["reconnectPeriod"] = 2500,
            ["authentication"] = 0,
            ["credentialId"] = null,
            ["settings"] = settings,
        };
        return id;
    }

    /// <summary>Stores <paramref name="content"/> as the Machine description of a device.</summary>
    public void SetMachineDescription(Guid deviceId, string content) => _machineDescriptions[deviceId] = content;

    /// <summary>A new handler that answers from this fake, for the primary handler of the typed client.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (Unreachable)
        {
            throw new HttpRequestException("Connection refused (fake).", null, HttpStatusCode.ServiceUnavailable);
        }

        if (FailWith is { } status)
        {
            return new HttpResponseMessage(status);
        }

        var segments = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        if (request.Method != HttpMethod.Get || segments.Length < 2 || segments[0] != "api")
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        if (segments is [_, "tags"])
        {
            return Json(new JsonArray([.. _tags.Values.Select(t => t.DeepClone())]));
        }

        if (segments is [_, "devices"])
        {
            return Json(new JsonArray([.. _devices.Values.Select(d => d.DeepClone())]));
        }

        if (segments is [_, "devices", var id, "machine-description"] && Guid.TryParse(id, out var deviceId)
            && _machineDescriptions.TryGetValue(deviceId, out var content))
        {
            return Json(new JsonObject { ["reportTime"] = DateTime.UtcNow, ["content"] = JsonNode.Parse(content) });
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(new JsonObject { ["status"] = 404, ["title"] = "Not found" }.ToJsonString(), Encoding.UTF8, "application/problem+json"),
        };
    }

    private static HttpResponseMessage Json(JsonNode body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    private sealed class Handler(FakeManagementService fake) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fake.Answer(request));
    }
}
