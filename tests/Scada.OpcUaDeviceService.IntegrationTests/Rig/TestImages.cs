namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// Pinned container images of the test rig. Never use <c>latest</c>, so a run is repeatable.
/// </summary>
internal static class TestImages
{
    /// <summary>Microsoft OPC PLC, the OPC UA server of the rig.</summary>
    public const string OpcPlc = "mcr.microsoft.com/iotedge/opc-plc:2.15.16";

    /// <summary>RabbitMQ broker.</summary>
    public const string RabbitMq = "rabbitmq:4.4.2-alpine";

    /// <summary>Toxiproxy fault proxy.</summary>
    public const string Toxiproxy = "ghcr.io/shopify/toxiproxy:2.13.0";

    /// <summary>PostgreSQL, the event and alarm stores of the rig.</summary>
    // SDS-CMP-219 — Pinned PostgreSQL image, as in the EventService rig
    public const string PostgreSql = "postgres:17.7-alpine";
}
