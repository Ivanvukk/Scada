using Scada.JobService.Devices;

namespace Scada.JobService.Endpoints;

/// <summary>
/// The device list of the job views under <c>/api/devices</c>.
/// </summary>
internal static class DeviceEndpoints
{
    /// <summary>Maps the device endpoints.</summary>
    // SDS-JOB-119 — Map GET /api/devices
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/devices", ListAsync);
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

    /// <summary>One entry of the device list: id and name.</summary>
    /// <param name="Id">Id of the device.</param>
    /// <param name="Name">Name of the device.</param>
    private sealed record DeviceNameDto(Guid Id, string Name);
}
