namespace Scada.ManagementService.Contracts;

/// <summary>
/// Body of <c>PUT /api/tags/{tagId}/enabled</c>.
/// </summary>
// SDS-CFG-43 — Body { "isEnabled": bool } of the tag enabled request
internal sealed record TagEnabledRequest
{
    /// <summary>New enabled flag of the tag.</summary>
    public required bool IsEnabled { get; init; }
}
