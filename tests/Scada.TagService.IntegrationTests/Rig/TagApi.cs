using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// Calls of the TagService endpoints as the Production UI makes them.
/// </summary>
public static class TagApi
{
    /// <summary>Path of the current values endpoint.</summary>
    public const string TagValues = "/api/tag-values";

    /// <summary>Path of the configured tags endpoint.</summary>
    public const string Tags = "/api/tags";

    /// <summary>The current values URL with one <c>tagId</c> parameter per id.</summary>
    public static string ValuesUrl(params Guid[] tagIds) =>
        TagValues + "?" + string.Join("&", tagIds.Select(id => $"tagId={id:D}"));

    /// <summary>Reads the current values of <paramref name="tagIds"/>, and fails on any status other than 200.</summary>
    public static async Task<JsonArray> GetValuesAsync(HttpClient client, params Guid[] tagIds)
    {
        using var response = await client.GetAsync(ValuesUrl(tagIds));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonArray>())!;
    }
}
