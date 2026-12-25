namespace Scada.TagService.Tags;

/// <summary>
/// The TagService's copy of the tag fields it reads from the ManagementService.
/// </summary>
/// <param name="Id">Id of the tag.</param>
/// <param name="Name">Name of the tag.</param>
/// <param name="DeviceId">Id of the device of the tag.</param>
/// <param name="Address">Address of the tag on its device.</param>
// SDS-TWT-13, SDS-MLD-07 — Tag copy with Id, Name, DeviceId, and Address
internal sealed record TagDto(Guid Id, string Name, Guid DeviceId, string Address);
