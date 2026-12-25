using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scada.TagService.Tags;

/// <summary>
/// Reads the configured tags from the HTTPS interface of the ManagementService.
/// A failed request or a status other than 200 throws <see cref="HttpRequestException"/>.
/// </summary>
/// <param name="httpClient">Typed client with <see cref="HttpClient.BaseAddress"/> set from <c>ManagementService:BaseUrl</c>.</param>
// SDS-TWT-12 — Typed HttpClient on ManagementService:BaseUrl
internal sealed class ManagementClient(HttpClient httpClient)
{
    /// <summary>Configuration key of the ManagementService base address.</summary>
    public const string BaseUrlKey = "ManagementService:BaseUrl";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Returns every configured tag the ManagementService lists.</summary>
    /// <param name="ct">Cancellation token.</param>
    // SDS-TWT-13, SDS-TWT-14 — GET api/tags, anything but 200 throws
    public async Task<IReadOnlyList<TagDto>> GetTagsAsync(CancellationToken ct)
    {
        using var response = await httpClient.GetAsync("api/tags", ct);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException($"The ManagementService answered the tag list with {(int)response.StatusCode}.", null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<List<TagDto>>(Web, ct)
            ?? throw new HttpRequestException("The tag list of the ManagementService is null.");
    }

    /// <summary>Returns every device the ManagementService lists.</summary>
    /// <param name="ct">Cancellation token.</param>
    // SDS-MLD-01, SDS-MLD-03 — GET api/devices, anything but 200 throws
    public async Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken ct)
    {
        using var response = await httpClient.GetAsync("api/devices", ct);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException($"The ManagementService answered the device list with {(int)response.StatusCode}.", null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<List<DeviceDto>>(Web, ct)
            ?? throw new HttpRequestException("The device list of the ManagementService is null.");
    }

    /// <summary>Returns the content of the Machine description of a device, or <c>null</c> if the ManagementService answers 404.</summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-MLD-02, SDS-MLD-03 — GET machine-description content, null for 404, else 200
    public async Task<JsonElement?> GetMachineDescriptionAsync(Guid deviceId, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync($"api/devices/{deviceId:D}/machine-description", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException(
                $"The ManagementService answered the Machine description of device {deviceId} with {(int)response.StatusCode}.", null, response.StatusCode);
        }

        var body = await response.Content.ReadFromJsonAsync<MachineDescriptionBody>(Web, ct)
            ?? throw new HttpRequestException($"The ManagementService answered the Machine description of device {deviceId} with null.");
        return body.Content;
    }

    /// <summary>The member of the Machine description response the TagService reads.</summary>
    /// <param name="Content">The stored discovery result message as JSON.</param>
    private sealed record MachineDescriptionBody(JsonElement Content);
}
