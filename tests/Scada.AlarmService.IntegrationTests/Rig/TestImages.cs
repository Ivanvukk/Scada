namespace Scada.AlarmService.IntegrationTests.Rig;

/// <summary>
/// Pinned container images of the test rig. Never use <c>latest</c>, so a run is repeatable.
/// </summary>
internal static class TestImages
{
    /// <summary>PostgreSQL server, the version of the ManagementService rig.</summary>
    public const string Postgres = "postgres:17.7-alpine";
}
