using Scada.JobService.Devices;
using Scada.JobService.Jobs;

namespace Scada.JobService.Endpoints;

/// <summary>
/// The device list and the recipes of a device under <c>/api/devices</c>.
/// </summary>
internal static class DeviceEndpoints
{
    /// <summary>Maps the device endpoints.</summary>
    // SDS-JOB-119 — Map GET /api/devices
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/devices", ListAsync);
        app.MapGet("/api/devices/{deviceId:guid}/recipes", RecipesAsync);
        return app;
    }

    // SDS-JOB-119 — Id and name of each device of the ManagementService
    private static async Task<IResult> ListAsync(ManagementClient managementClient, CancellationToken cancellationToken)
    {
        var devices = await managementClient.GetDevicesAsync(cancellationToken);
        var result = new List<DeviceNameDto>(devices.Count);
        foreach (var device in devices)
        {
            result.Add(new DeviceNameDto(device.Id, device.Name));
        }

        return TypedResults.Ok(result);
    }

    // SDS-JOB-131 — Recipes of a device, 502 when unreadable
    private static async Task<IResult> RecipesAsync(Guid deviceId, RecipeReader recipeReader, CancellationToken cancellationToken)
    {
        var recipes = await recipeReader.ReadAsync(deviceId, cancellationToken);
        return recipes is null ? TypedResults.StatusCode(StatusCodes.Status502BadGateway) : TypedResults.Ok(recipes);
    }

    /// <summary>One entry of the device list: id and name.</summary>
    /// <param name="Id">Id of the device.</param>
    /// <param name="Name">Name of the device.</param>
    private sealed record DeviceNameDto(Guid Id, string Name);
}
