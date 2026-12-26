using System.Net.Http.Json;
using System.Text.Json;

namespace Scada.JobService.Devices;

/// <summary>
/// Reads event records from the HTTPS interface of the EventService.
/// A failed request or a status other than success throws <see cref="HttpRequestException"/>.
/// </summary>
/// <param name="httpClient">Typed client with <see cref="HttpClient.BaseAddress"/> set from <c>EventService:BaseUrl</c>.</param>
// SDS-JOB-169 — Typed HttpClient on EventService:BaseUrl
internal sealed class EventClient(HttpClient httpClient)
{
    /// <summary>Configuration key of the EventService base address.</summary>
    public const string BaseUrlKey = "EventService:BaseUrl";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Returns the latest event records of one event type, latest first.</summary>
    /// <param name="eventTypeName">BrowseName of the event type.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-169 — GET api/events/latest filtered by event type
    public async Task<IReadOnlyList<DeviceEventDto>> GetLatestAsync(string eventTypeName, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<List<DeviceEventDto>>($"api/events/latest?eventTypeName={Uri.EscapeDataString(eventTypeName)}", Web, ct)
            ?? throw new HttpRequestException("The event list of the EventService is null.");
}

/// <summary>
/// The JobService's copy of the event record fields it reads from the EventService.
/// </summary>
/// <param name="DeviceId">Id of the device that reported the event.</param>
/// <param name="EventId">Id of the event, unique within its device.</param>
// SDS-JOB-169 — Event copy with DeviceId and EventId
internal sealed record DeviceEventDto(Guid DeviceId, string EventId);
