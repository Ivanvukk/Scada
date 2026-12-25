namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// Pinned container images of the test rig. Never use <c>latest</c>, so a run is repeatable.
/// </summary>
internal static class TestImages
{
    /// <summary>RabbitMQ broker, the version of the device service rig.</summary>
    public const string RabbitMq = "rabbitmq:4.4.2-alpine";
}
