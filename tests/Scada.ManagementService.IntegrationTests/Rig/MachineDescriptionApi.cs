using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.Messaging;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// Helpers for discovery result messages and the Machine description operations of the configuration interface.
/// </summary>
internal static class MachineDescriptionApi
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static string MachineDescription(Guid deviceId) => $"{DeviceApi.Devices}/{deviceId}/machine-description";

    /// <summary>A discovery result message body as the device service sends it (ADR-0002 amendment 11).</summary>
    public static byte[] NewResult(Guid deviceId, DateTime timestamp, string interfaceName = "IMM_Example")
    {
        var message = new DiscoveryResultMessage(
            deviceId,
            timestamp,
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
        return JsonSerializer.SerializeToUtf8Bytes(message, Web);
    }

    /// <summary>Reads the Machine description of a device, or null on 404.</summary>
    public static async Task<JsonObject?> GetAsync(HttpClient client, Guid deviceId)
    {
        using var response = await client.GetAsync(MachineDescription(deviceId));
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonObject>();
    }
}
