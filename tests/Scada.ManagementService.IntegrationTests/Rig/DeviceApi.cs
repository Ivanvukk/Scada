using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// Black-box helpers for the device operations of the configuration interface.
/// </summary>
internal static class DeviceApi
{
    public const string Devices = "/api/devices";

    /// <summary>A valid device configuration with a unique name and every item set.</summary>
    public static JsonObject NewDevice(string? name = null) => new()
    {
        ["name"] = name ?? UniqueName(),
        ["description"] = "Injection moulding machine",
        ["deviceType"] = 1,
        ["isEnabled"] = true,
        ["reconnectPeriod"] = 2500,
        ["authentication"] = 1,
        ["credentialId"] = Guid.NewGuid().ToString(),
        ["settings"] = """{"endpointUrl":"opc.tcp://plc.example:4840"}""",
    };

    public static string UniqueName() => $"PLC_{Guid.NewGuid():N}";

    public static StringContent Json(string text) => new(text, Encoding.UTF8, "application/json");

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, JsonObject body) =>
        client.PostAsync(Devices, Json(body.ToJsonString()));

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, JsonObject body) =>
        client.PutAsync($"{Devices}/{id}", Json(body.ToJsonString()));

    /// <summary>Creates a device and returns its identifier.</summary>
    public static async Task<Guid> CreateAsync(HttpClient client, JsonObject body)
    {
        using var response = await PostAsync(client, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(created!["id"]!.GetValue<string>());
    }

    /// <summary>Reads one device as raw JSON, or null on 404.</summary>
    public static async Task<JsonObject?> GetAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{Devices}/{id}");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonObject>();
    }

    /// <summary>Lists every device as raw JSON.</summary>
    public static async Task<JsonArray> ListAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Devices);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonArray>())!;
    }

    /// <summary>The device configuration items of <paramref name="device"/>, without its id.</summary>
    public static JsonObject Items(JsonObject device)
    {
        var copy = device.DeepClone().AsObject();
        copy.Remove("id");
        return copy;
    }

    /// <summary>Asserts a ValidationProblemDetails response with status 422 and returns its errors member.</summary>
    public static async Task<JsonObject> AssertConfigurationErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonObject>();
        return problem!["errors"]!.AsObject();
    }
}
