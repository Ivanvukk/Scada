using System.Globalization;
using System.Text.Json;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section F of the OPC UA integration test plan: values, quality, and timestamps.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ValueTests(RigFixture rig, ITestOutputHelper output)
{
    private static readonly DateTime TypicalDateTime = new(2026, 6, 1, 12, 34, 56, 789, DateTimeKind.Utc);
    // The OPC UA DateTime range (Part 6, 5.2.2.5): 1601-01-01 is its minimum and 9999-12-31 23:59:59 its maximum.
    private static readonly DateTime MinDateTime = new(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime MaxDateTime = new(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc);
    private static readonly string LongText = new('x', 1000);

    // Each server type is read as the tag type that holds its full range. UInt64 has none among the integer
    // tag types, so it is read as String. DateTime is published as an ISO 8601 UTC string (FDS-OPC-14.14).
    private static ScalarCase Case(string node) => node switch
    {
        "Boolean" => new(DataType.Boolean, [new(new Variant(true), true), new(new Variant(false), false), new(new Variant(true), true)]),
        "SByte" => new(DataType.Int16, [new(new Variant((sbyte)42), (short)42), new(new Variant(sbyte.MinValue), (short)sbyte.MinValue),
            new(new Variant(sbyte.MaxValue), (short)sbyte.MaxValue)]),
        "Byte" => new(DataType.Byte, [new(new Variant((byte)42), (byte)42), new(new Variant(byte.MinValue), byte.MinValue),
            new(new Variant(byte.MaxValue), byte.MaxValue)]),
        "Int16" => new(DataType.Int16, [new(new Variant((short)1234), (short)1234), new(new Variant(short.MinValue), short.MinValue),
            new(new Variant(short.MaxValue), short.MaxValue)]),
        "UInt16" => new(DataType.Int32, [new(new Variant((ushort)1234), 1234), new(new Variant(ushort.MinValue), (int)ushort.MinValue),
            new(new Variant(ushort.MaxValue), (int)ushort.MaxValue)]),
        "Int32" => new(DataType.Int32, [new(new Variant(123456), 123456), new(new Variant(int.MinValue), int.MinValue),
            new(new Variant(int.MaxValue), int.MaxValue)]),
        "UInt32" => new(DataType.Int64, [new(new Variant(123456u), 123456L), new(new Variant(uint.MinValue), (long)uint.MinValue),
            new(new Variant(uint.MaxValue), (long)uint.MaxValue)]),
        "Int64" => new(DataType.Int64, [new(new Variant(1234567890123L), 1234567890123L), new(new Variant(long.MinValue), long.MinValue),
            new(new Variant(long.MaxValue), long.MaxValue)]),
        "UInt64" => new(DataType.String, [new(new Variant(1234567890123UL), "1234567890123"), new(new Variant(ulong.MinValue), "0"),
            new(new Variant(ulong.MaxValue), "18446744073709551615")]),
        "Float" => new(DataType.Float, [new(new Variant(21.5f), 21.5f), new(new Variant(float.MinValue), float.MinValue),
            new(new Variant(float.MaxValue), float.MaxValue)]),
        "Double" => new(DataType.Double, [new(new Variant(21.5), 21.5), new(new Variant(double.MinValue), double.MinValue),
            new(new Variant(double.MaxValue), double.MaxValue)]),
        "String" => new(DataType.String, [new(new Variant("abc"), "abc"), new(new Variant(string.Empty), string.Empty),
            new(new Variant(LongText), LongText)]),
        "DateTime" => new(DataType.String, [new(new Variant(new DateTimeUtc(TypicalDateTime)), TypicalDateTime),
            new(new Variant(new DateTimeUtc(MinDateTime)), MinDateTime), new(new Variant(new DateTimeUtc(MaxDateTime)), MaxDateTime)]),
        // No empty text: the binary encoding drops an empty text, so it arrives as null, and the FDS does not say what to publish then.
        "LocalizedText" => new(DataType.String, [new(new Variant(new LocalizedText("en", "Hello")), "Hello"),
            new(new Variant(new LocalizedText("en", "a")), "a"), new(new Variant(new LocalizedText("en", LongText)), LongText)]),
        _ => throw new ArgumentOutOfRangeException(nameof(node), node, null)
    };

    [Theory]
    [InlineData("Boolean")]
    [InlineData("SByte")]
    [InlineData("Byte")]
    [InlineData("Int16")]
    [InlineData("UInt16")]
    [InlineData("Int32")]
    [InlineData("UInt32")]
    [InlineData("Int64")]
    [InlineData("UInt64")]
    [InlineData("Float")]
    [InlineData("Double")]
    [InlineData("String")]
    [InlineData("DateTime")]
    [InlineData("LocalizedText")]
    [Trait("TestCase", "IT-OPC-50")]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.13")]
    [Trait("Requirement", "FDS-OPC-14.14")]
    [Trait("Requirement", "FDS-OPC-15.2")]
    [Trait("Requirement", "FDS-OPC-15.3")]
    public async Task Every_scalar_type_is_published_in_the_tag_type_with_a_UTC_timestamp(string serverType)
    {
        await using var client = await rig.ConnectTestClientAsync();
        var scalar = Case(serverType);
        var node = $"Scalar.{serverType}";
        var tag = new TestTag(node, client.TestAddress(node), scalar.TagType);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = $"It50{serverType}", Tags = [tag] };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        // The first value is the node's current value, published once the tag is monitored.
        await Eventually.HoldsAsync(() => consumer.Values.Count > 0, Eventually.DefaultDeadline, "the tag publishes its current value");

        foreach (var step in scalar.Steps)
        {
            var seen = consumer.Values.Count;
            await client.WriteAsync(client.TestNode(node), step.Written);

            ReceivedValue? published = null;
            await Eventually.HoldsAsync(() => (published = consumer.Values.Skip(seen).FirstOrDefault(v => Matches(v.Value, step.Expected))) is not null,
                Eventually.DefaultDeadline, () => $"{serverType} {step.Written} is published as {step.Expected}; got [{Published(consumer, seen)}]");

            Assert.Equal(tag.Id, published!.TagId);
            Assert.Equal(Quality.Good, published.Quality);
            AssertUtc(published.Timestamp);
        }
    }

    private static bool Matches(JsonElement value, object expected) => expected switch
    {
        bool b => value.ValueKind is JsonValueKind.True or JsonValueKind.False && value.GetBoolean() == b,
        byte b => value.ValueKind == JsonValueKind.Number && value.TryGetByte(out var v) && v == b,
        short s => value.ValueKind == JsonValueKind.Number && value.TryGetInt16(out var v) && v == s,
        int i => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var v) && v == i,
        long l => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var v) && v == l,
        float f => value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var v) && v.Equals(f),
        double d => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var v) && v.Equals(d),
        string s => value.ValueKind == JsonValueKind.String && value.GetString() == s,
        // A date-time is published as an ISO 8601 string in UTC.
        DateTime t => value.ValueKind == JsonValueKind.String
            && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var v)
            && v.Kind == DateTimeKind.Utc && v == t,
        _ => false
    };

    private static void AssertUtc(string timestamp)
    {
        Assert.EndsWith("Z", timestamp, StringComparison.Ordinal);
        var parsed = DateTime.Parse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.Equal(DateTimeKind.Utc, parsed.Kind);
    }

    private static string Published(BrokerConsumer consumer, int skip)
        => string.Join(", ", consumer.Values.Skip(skip).Select(v => v.Value.GetRawText()));

    /// <summary>One value the test client writes, and the value the service must publish in the tag's type.</summary>
    private sealed record Step(Variant Written, object Expected);

    /// <summary>One server data type: the tag type it is read as, then a typical value, the minimum, and the maximum.</summary>
    private sealed record ScalarCase(DataType TagType, Step[] Steps);
}
