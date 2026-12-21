using Microsoft.EntityFrameworkCore;
using Scada.Domain.Tags;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Endpoints;

/// <summary>
/// Tag operations of the configuration interface under <c>/api/tags</c> and <c>/api/devices/{deviceId}/tags</c>.
/// </summary>
internal static class TagEndpoints
{
    /// <summary>Maps the tag endpoints.</summary>
    public static IEndpointRouteBuilder MapTagEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/devices/{deviceId:guid}/tags", CreateForDeviceAsync);
        app.MapGet("/api/devices/{deviceId:guid}/tags", ListForDeviceAsync);

        var tags = app.MapGroup("/api/tags");
        tags.MapPost("", CreateWithoutDeviceAsync);
        tags.MapGet("/{tagId:guid}", GetAsync);
        tags.MapGet("", ListAsync);
        tags.MapPut("/{tagId:guid}", UpdateAsync);
        tags.MapDelete("/{tagId:guid}", DeleteAsync);
        tags.MapPut("/{tagId:guid}/enabled", SetEnabledAsync);
        return app;
    }

    // SDS-CFG-35, SDS-CFG-36 — Device looked up first, then store the tag
    private static async Task<IResult> CreateForDeviceAsync(
        Guid deviceId,
        HttpRequest request,
        ManagementDbContext db,
        TagRequestValidator validator,
        CancellationToken cancellationToken)
    {
        if (!await db.Devices.AnyAsync(d => d.Id == deviceId, cancellationToken))
        {
            return ConfigurationResults.DeviceNotFound(deviceId);
        }

        return await CreateAsync(deviceId, request, db, validator, cancellationToken);
    }

    // SDS-CFG-60, SDS-CFG-61 — Store a tag with DeviceId null
    private static Task<IResult> CreateWithoutDeviceAsync(
        HttpRequest request, ManagementDbContext db, TagRequestValidator validator, CancellationToken cancellationToken) =>
        CreateAsync(deviceId: null, request, db, validator, cancellationToken);

    // SDS-CFG-35, SDS-CFG-60 — Validate, map, store, and return 201 with TagDto
    private static async Task<IResult> CreateAsync(
        Guid? deviceId,
        HttpRequest request,
        ManagementDbContext db,
        TagRequestValidator validator,
        CancellationToken cancellationToken)
    {
        var body = await ConfigurationRequestReader.ReadAsync(request, cancellationToken);
        if (body is null)
        {
            return ConfigurationRequestReader.InvalidRequest();
        }

        // SDS-CFG-61 — deviceId item of the body is ignored on create
        body.Remove(TagItems.DeviceId);

        var errors = await validator.ValidateAsync(body, tagId: null, cancellationToken);
        // SDS-CFG-25 — 422 before any entity changes
        if (!errors.IsEmpty)
        {
            return ConfigurationResults.Unprocessable(errors);
        }

        var tag = ConfigurationMapper.ToTag(body);
        tag.DeviceId = deviceId;
        db.Tags.Add(tag);
        if (await SaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return TypedResults.Created($"/api/tags/{tag.Id}", ConfigurationMapper.ToDto(tag));
    }

    // SDS-CFG-37 — One tag read without tracking
    private static async Task<IResult> GetAsync(Guid tagId, ManagementDbContext db, CancellationToken cancellationToken)
    {
        var tag = await db.Tags.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tagId, cancellationToken);
        return tag is null ? TagNotFound(tagId) : TypedResults.Ok(ConfigurationMapper.ToDto(tag));
    }

    // SDS-CFG-38 — Tags of one device, 404 for missing or archived
    private static async Task<IResult> ListForDeviceAsync(Guid deviceId, ManagementDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Devices.AnyAsync(d => d.Id == deviceId, cancellationToken))
        {
            return ConfigurationResults.DeviceNotFound(deviceId);
        }

        var tags = await db.Tags.AsNoTracking().Where(t => t.DeviceId == deviceId).ToListAsync(cancellationToken);
        return TypedResults.Ok(ToDtos(tags));
    }

    // SDS-CFG-39, SDS-CFG-63 — Every tag, no filter and no join to Device
    private static async Task<IResult> ListAsync(ManagementDbContext db, CancellationToken cancellationToken)
    {
        var tags = await db.Tags.AsNoTracking().ToListAsync(cancellationToken);
        return TypedResults.Ok(ToDtos(tags));
    }

    // SDS-CFG-40, SDS-CFG-62 — Replace the whole configuration, keep Id, set UpdatedAt
    private static async Task<IResult> UpdateAsync(
        Guid tagId,
        HttpRequest request,
        ManagementDbContext db,
        TagRequestValidator validator,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var stored = await db.Tags.FirstOrDefaultAsync(t => t.Id == tagId, cancellationToken);
        if (stored is null)
        {
            return TagNotFound(tagId);
        }

        var body = await ConfigurationRequestReader.ReadAsync(request, cancellationToken);
        if (body is null)
        {
            return ConfigurationRequestReader.InvalidRequest();
        }

        var errors = await validator.ValidateAsync(body, tagId, cancellationToken);
        // SDS-CFG-25 — 422 before any entity changes
        if (!errors.IsEmpty)
        {
            return ConfigurationResults.Unprocessable(errors);
        }

        ConfigurationMapper.CopyConfiguration(ConfigurationMapper.ToTag(body), stored);
        stored.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        if (await SaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        // SDS-CFG-69 — 200 with the stored TagDto
        return TypedResults.Ok(ConfigurationMapper.ToDto(stored));
    }

    // SDS-CFG-41 — Remove the tag row, 204
    private static async Task<IResult> DeleteAsync(Guid tagId, ManagementDbContext db, CancellationToken cancellationToken)
    {
        var stored = await db.Tags.FirstOrDefaultAsync(t => t.Id == tagId, cancellationToken);
        if (stored is null)
        {
            return TagNotFound(tagId);
        }

        db.Tags.Remove(stored);
        // SDS-CFG-12 — Respond only after the single save
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    // SDS-CFG-43, SDS-CFG-44 — Store only IsEnabled and UpdatedAt
    private static async Task<IResult> SetEnabledAsync(
        Guid tagId,
        TagEnabledRequest body,
        ManagementDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var stored = await db.Tags.FirstOrDefaultAsync(t => t.Id == tagId, cancellationToken);
        if (stored is null)
        {
            return TagNotFound(tagId);
        }

        stored.IsEnabled = body.IsEnabled;
        stored.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        // SDS-CFG-12 — Respond only after the single save
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    // SDS-CFG-12, SDS-CFG-47 — One SaveChangesAsync, name index violation as name error
    private static async Task<IResult?> SaveAsync(ManagementDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception)
        {
            if (ConfigurationResults.NameConflict(exception, TagConfiguration.NameIndex, TagItems.Name, TagRequestValidator.NameTaken) is not { } errors)
            {
                throw;
            }

            return ConfigurationResults.Unprocessable(errors);
        }
    }

    private static List<TagDto> ToDtos(List<Tag> tags)
    {
        var result = new List<TagDto>(tags.Count);
        foreach (var tag in tags)
        {
            result.Add(ConfigurationMapper.ToDto(tag));
        }

        return result;
    }

    // SDS-CFG-42 — 404 ProblemDetails for a missing tag
    private static IResult TagNotFound(Guid tagId) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Tag not found",
            detail: $"No tag with id {tagId} exists.");
}
