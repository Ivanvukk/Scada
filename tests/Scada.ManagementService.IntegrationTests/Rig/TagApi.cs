using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// Black-box helpers for the tag operations of the configuration interface.
/// </summary>
internal static class TagApi
{
    public const string Tags = "/api/tags";

    public static string DeviceTags(Guid deviceId) => $"{DeviceApi.Devices}/{deviceId}/tags";

    /// <summary>A valid tag configuration with a unique name and every item except the device reference set.</summary>
    public static JsonObject NewTag(string? name = null) => new()
    {
        ["name"] = name ?? UniqueName(),
        ["description"] = "Barrel temperature zone 1",
        ["tagType"] = 0,
        ["dataAccess"] = 0,
        ["dataType"] = 6,
        ["address"] = "ns=2;s=Barrel.Zone1",
        ["engineeringUnit"] = "degC",
        ["rawMin"] = 0.5,
        ["rawMax"] = 27648.5,
        ["scaledMin"] = -10.25,
        ["scaledMax"] = 400.75,
        ["decimalPlaces"] = 1,
        ["scanRate"] = 250,
        ["deadband"] = 0.5,
        ["isEnabled"] = true,
    };

    public static string UniqueName() => $"TAG_{Guid.NewGuid():N}";

    public static Task<HttpResponseMessage> PostForDeviceAsync(HttpClient client, Guid deviceId, JsonObject body) =>
        client.PostAsync(DeviceTags(deviceId), DeviceApi.Json(body.ToJsonString()));

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, JsonObject body) =>
        client.PostAsync(Tags, DeviceApi.Json(body.ToJsonString()));

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, JsonObject body) =>
        client.PutAsync($"{Tags}/{id}", DeviceApi.Json(body.ToJsonString()));

    /// <summary>Creates a tag for a device and returns its identifier.</summary>
    public static async Task<Guid> CreateForDeviceAsync(HttpClient client, Guid deviceId, JsonObject body)
    {
        using var response = await PostForDeviceAsync(client, deviceId, body);
        return await CreatedIdAsync(response);
    }

    /// <summary>Creates a tag without a device and returns its identifier.</summary>
    public static async Task<Guid> CreateAsync(HttpClient client, JsonObject body)
    {
        using var response = await PostAsync(client, body);
        return await CreatedIdAsync(response);
    }

    /// <summary>Reads one tag as raw JSON, or null on 404.</summary>
    public static async Task<JsonObject?> GetAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{Tags}/{id}");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonObject>();
    }

    /// <summary>Lists every tag, or the tags of one device, as raw JSON.</summary>
    public static async Task<JsonArray> ListAsync(HttpClient client, Guid? deviceId = null)
    {
        using var response = await client.GetAsync(deviceId is null ? Tags : DeviceTags(deviceId.Value));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonArray>())!;
    }

    /// <summary>The identifiers of the tags in <paramref name="list"/>.</summary>
    public static List<Guid> Ids(JsonArray list) => list.Select(t => Guid.Parse(t!["id"]!.GetValue<string>())).ToList();

    /// <summary>The tag configuration items of <paramref name="tag"/>, without its id and device reference.</summary>
    public static JsonObject Items(JsonObject tag)
    {
        var copy = tag.DeepClone().AsObject();
        copy.Remove("id");
        copy.Remove("deviceId");
        return copy;
    }

    /// <summary>The device reference of <paramref name="tag"/>, or null for a tag without a device.</summary>
    public static Guid? DeviceId(JsonObject tag) =>
        tag["deviceId"] is { } node ? Guid.Parse(node.GetValue<string>()) : null;

    private static async Task<Guid> CreatedIdAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(created!["id"]!.GetValue<string>());
    }
}
