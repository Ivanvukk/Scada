namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Broker connection settings, bound from section <c>RabbitMq</c>.
/// Credentials belong in user secrets or environment variables, never in appsettings files.
/// </summary>
public sealed class RabbitMqOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "RabbitMq";

    /// <summary>
    /// AMQP URI of the broker, for example set by environment variable <c>RabbitMq__Uri</c>.
    /// </summary>
    // SDS-OPC-247 — Broker URI, default amqp://localhost:5672/
    public Uri Uri { get; set; } = new("amqp://localhost:5672/");
}
