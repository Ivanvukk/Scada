using System.Text;
using RabbitMQ.Client;

namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// Publishes tag value messages as a device service does: to <c>scada.tag-values</c> with routing key <c>tag.{tagId}</c>.
/// </summary>
public static class TagValueBus
{
    /// <summary>Exchange of the tag value messages.</summary>
    public const string Exchange = "scada.tag-values";

    /// <summary>A tag value message body with camel-case names and quality as integer.</summary>
    public static string Body(Guid tagId, string valueJson, int quality, string timestamp) =>
        $$"""{"tagId":"{{tagId}}","value":{{valueJson}},"quality":{{quality}},"timestamp":"{{timestamp}}"}""";

    /// <summary>Declares the exchange as the device service does and publishes one body for <paramref name="tagId"/>.</summary>
    public static async Task PublishAsync(IConnection connection, Guid tagId, string body)
    {
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(Exchange, "topic", durable: true, autoDelete: false);
        await channel.BasicPublishAsync(Exchange, $"tag.{tagId:D}", Encoding.UTF8.GetBytes(body));
    }
}
