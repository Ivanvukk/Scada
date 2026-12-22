namespace Scada.Messaging;

/// <summary>
/// Broker connection settings, bound from section <c>RabbitMq</c>.
/// Credentials belong in user secrets or environment variables, never in appsettings files.
/// </summary>
// SDS-MD-30 — Broker options shared by both services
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

    /// <summary>
    /// Heartbeat timeout every broker connection requests. A field, not a property, so no configuration key binds it.
    /// </summary>
    // SDS-OPC-336 — Heartbeat of 10 s on every broker connection
    public static readonly TimeSpan RequestedHeartbeat = TimeSpan.FromSeconds(10);
}
