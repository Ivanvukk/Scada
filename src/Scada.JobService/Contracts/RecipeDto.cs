namespace Scada.JobService.Contracts;

/// <summary>
/// One recipe of a device: a production dataset stored on the machine.
/// </summary>
/// <param name="Name">Name of the production dataset.</param>
/// <param name="Description">Description of the production dataset.</param>
// SDS-JOB-147 — Recipe name and description
internal sealed record RecipeDto(string Name, string Description);
