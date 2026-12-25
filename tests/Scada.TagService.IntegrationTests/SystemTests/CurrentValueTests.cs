using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Scada.TagService.IntegrationTests.Rig;

namespace Scada.TagService.IntegrationTests.SystemTests;

/// <summary>
/// Current values taken from tag value messages on the broker and served by <c>GET /api/tag-values</c>.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CurrentValueTests(MessagingFixture broker)
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    [Fact]
    [Trait("Requirement", "FDS-TWT-01.1")]
    [Trait("Requirement", "FDS-TWT-02.2")]
    [Trait("Requirement", "SDS-TWT-04")]
    [Trait("Requirement", "SDS-TWT-05")]
    [Trait("Requirement", "SDS-TWT-06")]
    [Trait("Requirement", "SDS-TWT-07")]
    [Trait("Requirement", "SDS-TWT-08")]
    [Trait("Requirement", "SDS-TWT-10")]
    [Trait("Requirement", "SDS-TWT-16")]
    [Trait("Requirement", "SDS-TWT-40")]
    [Trait("Requirement", "SDS-TWT-42")]
    public async Task Published_value_is_served_with_its_value_quality_and_timestamp()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var tagId = Guid.NewGuid();
        var body = TagValueBus.Body(tagId, """[1.5,{"a":true}]""", 1, "2026-12-25T10:00:00.123Z");

        await PublishUntilServedAsync(client, connection, tagId, body);

        var entry = Assert.Single(await TagApi.GetValuesAsync(client, tagId))!.AsObject();
        Assert.Equal(["tagId", "value", "quality", "timestamp"], entry.Select(p => p.Key).ToList());
        Assert.Equal(tagId, Guid.Parse(entry["tagId"]!.GetValue<string>()));
        Assert.Equal("""[1.5,{"a":true}]""", entry["value"]!.ToJsonString());
        Assert.Equal(1, entry["quality"]!.GetValue<int>());
        Assert.Equal("2026-12-25T10:00:00.123Z", entry["timestamp"]!.GetValue<string>());
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-01.1")]
    [Trait("Requirement", "SDS-TWT-11")]
    [Trait("Requirement", "SDS-TWT-42")]
    public async Task Newer_message_overwrites_the_current_value_of_its_tag()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var tagId = Guid.NewGuid();
        await PublishUntilServedAsync(client, connection, tagId, TagValueBus.Body(tagId, "1", 0, "2026-12-25T10:00:00Z"));

        await TagValueBus.PublishAsync(connection, tagId, TagValueBus.Body(tagId, "\"two\"", 0, "2026-12-25T10:00:01Z"));

        await Eventually.HoldsAsync(
            async _ => (await TagApi.GetValuesAsync(client, tagId)).Single()!["value"]!.ToJsonString() == "\"two\"",
            Deadline,
            "the second message replaces the first");
        Assert.Single(await TagApi.GetValuesAsync(client, tagId));
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-02.2")]
    [Trait("Requirement", "SDS-TWT-16")]
    [Trait("Requirement", "SDS-TWT-42")]
    public async Task Only_requested_tags_with_a_current_value_are_returned()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var requested = Guid.NewGuid();
        var other = Guid.NewGuid();
        await PublishUntilServedAsync(client, connection, other, TagValueBus.Body(other, "2", 0, "2026-12-25T10:00:00Z"));
        await PublishUntilServedAsync(client, connection, requested, TagValueBus.Body(requested, "1", 0, "2026-12-25T10:00:00Z"));

        var values = await TagApi.GetValuesAsync(client, requested, Guid.NewGuid());

        Assert.Equal(requested, Guid.Parse(Assert.Single(values)!["tagId"]!.GetValue<string>()));
        Assert.Empty(await TagApi.GetValuesAsync(client));
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-01.2")]
    [Trait("Requirement", "SDS-TWT-10")]
    [Trait("Requirement", "SDS-TWT-42")]
    public async Task Restart_discards_the_current_values()
    {
        await using var connection = await broker.ConnectAsync();
        var tagId = Guid.NewGuid();
        await using (var first = broker.StartService())
        {
            await PublishUntilServedAsync(first.CreateClient(), connection, tagId, TagValueBus.Body(tagId, "1", 0, "2026-12-25T10:00:00Z"));
        }

        await using var second = broker.StartService();

        Assert.Empty(await TagApi.GetValuesAsync(second.CreateClient(), tagId));
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-02.2")]
    [Trait("Requirement", "SDS-TWT-17")]
    public async Task TagId_that_is_not_a_GUID_answers_400_problem_details()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();

        using var response = await client.GetAsync($"{TagApi.TagValues}?tagId={Guid.NewGuid():D}&tagId=not-a-guid");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(400, problem["status"]!.GetValue<int>());
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-01.1")]
    [Trait("Requirement", "SDS-TWT-09")]
    public async Task Unreadable_message_is_logged_as_Warning_and_dropped()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var first = Guid.NewGuid();
        var unreadable = Guid.NewGuid();
        var last = Guid.NewGuid();
        await PublishUntilServedAsync(client, connection, first, TagValueBus.Body(first, "1", 0, "2026-12-25T10:00:00Z"));

        await TagValueBus.PublishAsync(connection, unreadable, "{not json");
        await TagValueBus.PublishAsync(connection, last, TagValueBus.Body(last, "3", 0, "2026-12-25T10:00:00Z"));

        await Eventually.HoldsAsync(async _ => (await TagApi.GetValuesAsync(client, last)).Count == 1, Deadline, "the message after the unreadable one is kept");
        Assert.Empty(await TagApi.GetValuesAsync(client, unreadable));
        Assert.Single(service.Logs.Entries, e => e.Level == LogLevel.Warning && e.Category.EndsWith("TagValueConsumer", StringComparison.Ordinal));
    }

    /// <summary>Publishes <paramref name="body"/> until the service serves a value for <paramref name="tagId"/>, as its queue may not be bound yet.</summary>
    internal static Task PublishUntilServedAsync(HttpClient client, RabbitMQ.Client.IConnection connection, Guid tagId, string body) =>
        Eventually.HoldsAsync(
            async _ =>
            {
                await TagValueBus.PublishAsync(connection, tagId, body);
                await Task.Delay(100);
                return (await TagApi.GetValuesAsync(client, tagId)).Count == 1;
            },
            Deadline,
            $"a value of tag {tagId} is served");
}
