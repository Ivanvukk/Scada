using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.Messaging;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// Stands in for the HTTPS interface of the ManagementService: answers the device list, one device, and the Machine description
/// of a device, as the JobService's typed client reads them.
/// </summary>
public sealed class FakeManagementService
{
    /// <summary>Base address the JobService under test is given for the ManagementService.</summary>
    public static readonly Uri BaseUrl = new("https://management.test/");

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<Guid, JsonObject> _devices = new();
    private readonly ConcurrentDictionary<Guid, string> _machineDescriptions = new();

    /// <summary>When true, every request fails as a refused connection.</summary>
    public bool Unreachable { get; set; }

    /// <summary>Adds a device with <paramref name="settings"/> and returns its id.</summary>
    public Guid AddDevice(string settings = """{"endpointUrl":"opc.tcp://plc.example:4840"}""", string? name = null)
    {
        var id = Guid.NewGuid();
        _devices[id] = new JsonObject
        {
            ["id"] = id.ToString(),
            ["name"] = name ?? $"PLC_{id:N}",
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

    /// <summary>Removes a device, as an archive in the ManagementService hides it.</summary>
    public void RemoveDevice(Guid id) => _devices.TryRemove(id, out _);

    /// <summary>Stores <paramref name="content"/> as the Machine description of a device.</summary>
    public void SetMachineDescription(Guid deviceId, string content) => _machineDescriptions[deviceId] = content;

    /// <summary>A discovery result message as the device service sends it, with one Interface.</summary>
    public static string DiscoveryResult(Guid deviceId, string interfaceName = "IMM_Example")
    {
        var message = new DiscoveryResultMessage(
            deviceId,
            DateTime.UtcNow,
            InterfaceProfile.Euromap77,
            ["http://opcfoundation.org/UA-Profile/Euromap77/Basic"],
            [
                new DiscoveredInterface(
                    interfaceName,
                    new Dictionary<string, object?> { ["manufacturer"] = "ACME", ["serialNumber"] = "4711" },
                    new Dictionary<string, IReadOnlyList<string>> { ["Injection Units"] = ["InjectionUnit_1"] },
                    new Dictionary<string, IReadOnlyList<string>>()),
            ],
            []);
        return JsonSerializer.Serialize(message, Web);
    }

    /// <summary>A new handler that answers from this fake, for the primary handler of the typed client.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (Unreachable)
        {
            throw new HttpRequestException("Connection refused (fake).", null, HttpStatusCode.ServiceUnavailable);
        }

        var segments = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        if (request.Method != HttpMethod.Get || segments.Length < 2 || segments[0] != "api" || segments[1] != "devices")
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        if (segments.Length == 2)
        {
            return Json(new JsonArray([.. _devices.Values.Select(d => d.DeepClone())]));
        }

        if (!Guid.TryParse(segments[2], out var deviceId) || !_devices.TryGetValue(deviceId, out var device))
        {
            return NotFound("Device not found");
        }

        if (segments.Length == 3)
        {
            return Json(device.DeepClone());
        }

        if (segments.Length == 4 && segments[3] == "machine-description")
        {
            return _machineDescriptions.TryGetValue(deviceId, out var content)
                ? Json(new JsonObject { ["reportTime"] = DateTime.UtcNow, ["content"] = JsonNode.Parse(content) })
                : NotFound("Machine description not found");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(JsonNode body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage NotFound(string title) =>
        new(HttpStatusCode.NotFound)
        {
            Content = new StringContent(new JsonObject { ["status"] = 404, ["title"] = title }.ToJsonString(), Encoding.UTF8, "application/problem+json"),
        };

    private sealed class Handler(FakeManagementService fake) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fake.Answer(request));
    }
}
