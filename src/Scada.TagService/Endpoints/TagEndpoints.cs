using Microsoft.AspNetCore.Mvc;
using Scada.TagService.Tags;
using Scada.TagService.Values;

namespace Scada.TagService.Endpoints;

/// <summary>
/// The configured tags and the current values of tags for the Production UI.
/// </summary>
internal static class TagEndpoints
{
    /// <summary>Maps the tag endpoints.</summary>
    // SDS-TWT-15, SDS-TWT-16 — Map GET /api/tags and GET /api/tag-values
    public static IEndpointRouteBuilder MapTagEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tags", ListTagsAsync);
        app.MapGet("/api/tag-values", ListValues);
        return app;
    }

    // SDS-TWT-15, SDS-MLD-08 — Id, name, deviceId, address of each tag, ordinal by name
    private static async Task<IResult> ListTagsAsync(ManagementClient managementClient, CancellationToken cancellationToken)
    {
        var tags = await managementClient.GetTagsAsync(cancellationToken);
        var result = new List<TagNameDto>(tags.Count);
        foreach (var tag in tags)
        {
            result.Add(new TagNameDto(tag.Id, tag.Name, tag.DeviceId, tag.Address));
        }

        result.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
        return TypedResults.Ok(result);
    }

    // SDS-TWT-16, SDS-TWT-17 — Current value of each requested tag, 400 for a non-GUID
    private static IResult ListValues([FromQuery(Name = "tagId")] string[] tagIds, CurrentValueStore store)
    {
        var ids = new Guid[tagIds.Length];
        for (var i = 0; i < tagIds.Length; i++)
        {
            if (!Guid.TryParse(tagIds[i], out ids[i]))
            {
                return TypedResults.Problem($"The tagId '{tagIds[i]}' is not a GUID.", statusCode: StatusCodes.Status400BadRequest);
            }
        }

        var result = new List<TagValueMessage>(ids.Length);
        foreach (var id in ids)
        {
            if (store.TryGet(id, out var message))
            {
                result.Add(message);
            }
        }

        return TypedResults.Ok(result);
    }

    /// <summary>One entry of the tag list: id, name, device, and address.</summary>
    /// <param name="Id">Id of the tag.</param>
    /// <param name="Name">Name of the tag.</param>
    /// <param name="DeviceId">Id of the device of the tag.</param>
    /// <param name="Address">Address of the tag on its device.</param>
    // SDS-MLD-08 — Tag list entry adds deviceId and address
    private sealed record TagNameDto(Guid Id, string Name, Guid DeviceId, string Address);
}
