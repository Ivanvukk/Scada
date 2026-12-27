using System.Net.Http.Json;
using System.Text.Json;

namespace Scada.JobService.Devices;

/// <summary>
/// Reads the tags and their current values from the HTTPS interface of the TagService.
/// A failed request or a status other than success throws <see cref="HttpRequestException"/>.
/// </summary>
/// <param name="httpClient">Typed client with <see cref="HttpClient.BaseAddress"/> set from <c>TagService:BaseUrl</c>.</param>
// SDS-JOB-189 — Typed HttpClient on TagService:BaseUrl
internal sealed class TagClient(HttpClient httpClient)
{
    /// <summary>Configuration key of the TagService base address.</summary>
    public const string BaseUrlKey = "TagService:BaseUrl";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Returns every configured tag, ordered by name.</summary>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-189 — GET api/tags
    public async Task<IReadOnlyList<TagDto>> GetTagsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<List<TagDto>>("api/tags", Web, ct)
            ?? throw new HttpRequestException("The tag list of the TagService is null.");

    /// <summary>Returns the current value of each tag that has one.</summary>
    /// <param name="tagIds">Ids of the tags.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-189 — GET api/tag-values with one tagId per tag
    public async Task<IReadOnlyList<TagValueDto>> GetValuesAsync(IEnumerable<Guid> tagIds, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<List<TagValueDto>>($"api/tag-values?{string.Join('&', tagIds.Select(id => $"tagId={id:D}"))}", Web, ct)
            ?? throw new HttpRequestException("The tag values of the TagService are null.");
}

/// <summary>The JobService's copy of a tag of the TagService.</summary>
/// <param name="Id">Id of the tag.</param>
/// <param name="DeviceId">Id of the device of the tag.</param>
/// <param name="Address">Address of the tag on its device.</param>
// SDS-JOB-189 — Tag copy with Id, DeviceId, and Address
internal sealed record TagDto(Guid Id, Guid DeviceId, string Address);

/// <summary>The JobService's copy of a current tag value of the TagService.</summary>
/// <param name="TagId">Id of the tag.</param>
/// <param name="Value">The published value.</param>
/// <param name="Quality">0 for Good.</param>
// SDS-JOB-189 — Value copy with TagId, Value, and Quality
internal sealed record TagValueDto(Guid TagId, JsonElement Value, int Quality);
