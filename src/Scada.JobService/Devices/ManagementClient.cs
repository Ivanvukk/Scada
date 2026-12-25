using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scada.JobService.Devices;

/// <summary>
/// Reads device data from the HTTPS interface of the ManagementService.
/// Failures other than 404 throw <see cref="HttpRequestException"/>.
/// </summary>
/// <param name="httpClient">Typed client with <see cref="HttpClient.BaseAddress"/> set from <c>ManagementService:BaseUrl</c>.</param>
// SDS-JOB-114 — Typed HttpClient on ManagementService:BaseUrl
internal sealed class ManagementClient(HttpClient httpClient)
{
    /// <summary>Configuration key of the ManagementService base address.</summary>
    public const string BaseUrlKey = "ManagementService:BaseUrl";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Returns every device the ManagementService lists.</summary>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-115, SDS-JOB-118 — GET api/devices, other failures throw
    public async Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<List<DeviceDto>>("api/devices", Web, ct)
            ?? throw new HttpRequestException("The device list of the ManagementService is null.");

    /// <summary>Returns one device, or <c>null</c> if the ManagementService answers 404.</summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-115, SDS-JOB-117, SDS-JOB-118 — GET api/devices/{id}, null for 404
    public async Task<DeviceDto?> GetDeviceAsync(Guid deviceId, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync($"api/devices/{deviceId:D}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<DeviceDto>(Web, ct)
            ?? throw new HttpRequestException($"The ManagementService answered device {deviceId} with null.");
    }

    /// <summary>Returns the content of the Machine description of a device, or <c>null</c> if the ManagementService answers 404.</summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-116, SDS-JOB-118 — GET machine-description Content, null for 404
    public async Task<JsonElement?> GetMachineDescriptionAsync(Guid deviceId, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync($"api/devices/{deviceId:D}/machine-description", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<MachineDescriptionBody>(Web, ct)
            ?? throw new HttpRequestException($"The ManagementService answered the Machine description of device {deviceId} with null.");
        return body.Content;
    }

    /// <summary>The member of the Machine description response the JobService reads.</summary>
    /// <param name="Content">The stored discovery result message as JSON.</param>
    private sealed record MachineDescriptionBody(JsonElement Content);
}
