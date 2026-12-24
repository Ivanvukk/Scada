namespace Scada.JobService.Devices;

/// <summary>
/// The JobService's copy of the device fields it reads from the ManagementService.
/// </summary>
/// <param name="Id">Id of the device.</param>
/// <param name="Name">Name of the device.</param>
/// <param name="Settings">Device settings as a JSON string.</param>
// SDS-JOB-115 — Device copy with Id, Name, and Settings
internal sealed record DeviceDto(Guid Id, string Name, string Settings);
