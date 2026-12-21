using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Endpoints;

/// <summary>
/// Device operations of the configuration interface under <c>/api/devices</c>.
/// </summary>
internal static class DeviceEndpoints
{
    /// <summary>Maps the device endpoints.</summary>
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        var devices = app.MapGroup("/api/devices");
        devices.MapPost("", CreateAsync);
        devices.MapGet("/{deviceId:guid}", GetAsync);
        devices.MapGet("", ListAsync);
        devices.MapPut("/{deviceId:guid}", UpdateAsync);
        devices.MapDelete("/{deviceId:guid}", DeleteAsync);
        devices.MapPut("/{deviceId:guid}/enabled", SetEnabledAsync);
        return app;
    }

    // SDS-CFG-14 — Store a new device and return 201 with DeviceDto
    private static async Task<IResult> CreateAsync(
        HttpRequest request, ManagementDbContext db, DeviceRequestValidator validator, CancellationToken cancellationToken)
    {
        var body = await ConfigurationRequestReader.ReadAsync(request, cancellationToken);
        if (body is null)
        {
            return ConfigurationRequestReader.InvalidRequest();
        }

        var errors = await validator.ValidateAsync(body, deviceId: null, cancellationToken);
        // SDS-CFG-25 — 422 before any entity changes
        if (!errors.IsEmpty)
        {
            return Unprocessable(errors);
        }

        var device = ConfigurationMapper.ToDevice(body);
        db.Devices.Add(device);
        if (await SaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return TypedResults.Created($"/api/devices/{device.Id}", ConfigurationMapper.ToDto(device));
    }

    // SDS-CFG-15 — One device read without tracking
    private static async Task<IResult> GetAsync(Guid deviceId, ManagementDbContext db, CancellationToken cancellationToken)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId, cancellationToken);
        return device is null ? DeviceNotFound(deviceId) : TypedResults.Ok(ConfigurationMapper.ToDto(device));
    }

    // SDS-CFG-16 — Every device the query filter lets through
    private static async Task<IResult> ListAsync(ManagementDbContext db, CancellationToken cancellationToken)
    {
        var devices = await db.Devices.AsNoTracking().ToListAsync(cancellationToken);
        var result = new List<DeviceDto>(devices.Count);
        foreach (var device in devices)
        {
            result.Add(ConfigurationMapper.ToDto(device));
        }

        return TypedResults.Ok(result);
    }

    // SDS-CFG-17 — Replace the whole configuration, keep Id, set UpdatedAt
    private static async Task<IResult> UpdateAsync(
        Guid deviceId,
        HttpRequest request,
        ManagementDbContext db,
        DeviceRequestValidator validator,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var stored = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, cancellationToken);
        if (stored is null)
        {
            return DeviceNotFound(deviceId);
        }

        var body = await ConfigurationRequestReader.ReadAsync(request, cancellationToken);
        if (body is null)
        {
            return ConfigurationRequestReader.InvalidRequest();
        }

        var errors = await validator.ValidateAsync(body, deviceId, cancellationToken);
        // SDS-CFG-25 — 422 before any entity changes
        if (!errors.IsEmpty)
        {
            return Unprocessable(errors);
        }

        ConfigurationMapper.CopyConfiguration(ConfigurationMapper.ToDevice(body), stored);
        stored.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        if (await SaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        // SDS-CFG-68 — 200 with the stored DeviceDto
        return TypedResults.Ok(ConfigurationMapper.ToDto(stored));
    }

    // SDS-CFG-18 — Archive the device, tags untouched, 204
    private static async Task<IResult> DeleteAsync(
        Guid deviceId, ManagementDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var stored = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, cancellationToken);
        if (stored is null)
        {
            return DeviceNotFound(deviceId);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        stored.ArchivedAt = now;
        stored.UpdatedAt = now;
        // SDS-CFG-12 — Respond only after the single save
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    // SDS-CFG-20, SDS-CFG-21 — Store only IsEnabled and UpdatedAt, no tags loaded
    private static async Task<IResult> SetEnabledAsync(
        Guid deviceId,
        DeviceEnabledRequest body,
        ManagementDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var stored = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, cancellationToken);
        if (stored is null)
        {
            return DeviceNotFound(deviceId);
        }

        stored.IsEnabled = body.IsEnabled;
        stored.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        // SDS-CFG-12 — Respond only after the single save
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    // SDS-CFG-12, SDS-CFG-27 — One SaveChangesAsync, name index violation as name error
    private static async Task<IResult?> SaveAsync(ManagementDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: DeviceConfiguration.NameIndex,
        })
        {
            var errors = new ConfigurationErrors();
            errors.Add(DeviceItems.Name, DeviceRequestValidator.NameTaken);
            return Unprocessable(errors);
        }
    }

    // SDS-CFG-23 — Errors listed in ValidationProblemDetails with status 422
    internal static IResult Unprocessable(ConfigurationErrors errors) =>
        Results.ValidationProblem(errors.ToDictionary(), statusCode: StatusCodes.Status422UnprocessableEntity);

    // SDS-CFG-19 — 404 ProblemDetails for a missing or archived device
    internal static IResult DeviceNotFound(Guid deviceId) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Device not found",
            detail: $"No device with id {deviceId} exists.");
}
