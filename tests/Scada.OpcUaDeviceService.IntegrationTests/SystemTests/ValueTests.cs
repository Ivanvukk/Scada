using System.Globalization;
using System.Text.Json;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Hosting;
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

    /// <summary>How far the publish time may lie from the time the test received the value: server, service, and broker latency.</summary>
    private static readonly TimeSpan PublishTimeTolerance = TimeSpan.FromMilliseconds(500);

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
        // An empty text arrives without text (the binary encoding drops it) and is published as an empty string, not null.
        "LocalizedText" => new(DataType.String, [new(new Variant(new LocalizedText("en", "Hello")), "Hello"),
            new(new Variant(new LocalizedText("en", "a")), "a"), new(new Variant(new LocalizedText("en", LongText)), LongText),
            new(new Variant(new LocalizedText("en", string.Empty)), string.Empty)]),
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
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.16")]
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
        // Other tests (for example the writes of IT-OPC-60) leave values on the shared node, so it starts at a value that differs
        // from the first step, and the first step is always a change.
        await client.WriteAsync(client.TestNode(node), scalar.Steps[1].Written);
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

    [Fact]
    [Trait("TestCase", "IT-OPC-51")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.2")]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "FDS-OPC-14.8")]
    public async Task Value_is_converted_to_another_tag_type_rounding_half_away_from_zero_and_Bad_when_it_cannot_be()
    {
        await using var client = await rig.ConnectTestClientAsync();
        await client.WriteAsync(client.TestNode("Scalar.String"), new Variant("1"));
        var integer = new TestTag("DoubleAsInt16", client.TestAddress("Scalar.Double"), DataType.Int16);
        var number = new TestTag("StringAsDouble", client.TestAddress("Scalar.String"), DataType.Double);
        await using var run = await StartAsync(client, "It51", integer, number);

        await run.WriteAndExpectAsync(integer, "Scalar.Double", new DataValue(new Variant(2.5)), Quality.Good, (short)3);
        await run.WriteAndExpectAsync(integer, "Scalar.Double", new DataValue(new Variant(-2.5)), Quality.Good, (short)-3);
        await run.WriteAndExpectAsync(integer, "Scalar.Double", new DataValue(new Variant(40000.0)), Quality.Bad, null);
        await run.WriteAndExpectAsync(number, "Scalar.String", new DataValue(new Variant("abc")), Quality.Bad, null);
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [Trait("TestCase", "IT-OPC-52")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.9")]
    public async Task Non_finite_values_are_published_Bad_without_a_value(string kind)
    {
        await using var client = await rig.ConnectTestClientAsync();
        await client.WriteAsync(client.TestNode("Scalar.Double"), new Variant(1.0));
        var tag = new TestTag("Scalar.Double", client.TestAddress("Scalar.Double"), DataType.Double);
        await using var run = await StartAsync(client, $"It52{kind}", tag);

        var written = kind == "NaN" ? new Variant(double.NaN) : new Variant(double.PositiveInfinity);
        // FDS-OPC-14.11 (arrays Bad) is struck in FDS 0.19.0, so only the non-finite cases remain.
        var published = await run.WriteAndExpectAsync(tag, "Scalar.Double", new DataValue(written), Quality.Bad, null);
        Assert.Equal(Quality.Bad, published.Quality);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-52")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "FDS-OPC-14.19")]
    [Trait("Requirement", "FDS-OPC-14.20")]
    [Trait("Requirement", "FDS-OPC-14.22")]
    [Trait("Requirement", "FDS-CMP-04.8")]
    [Trait("Requirement", "SDS-CMP-44")]
    public async Task Server_defined_structure_is_published_as_a_JSON_object_named_by_its_fields()
    {
        await using var client = await rig.ConnectTestClientAsync();
        // Boiler #1's BoilerStatus is a structure whose type OPC PLC defines; the service has no type definition for it.
        var node = await client.FindNodeAsync("BoilerStatus");
        Assert.NotNull(node);
        var tag = new TestTag("BoilerStatus", node.ToString()!, DataType.Json);

        await using var run = await StartAsync(client, "It52Structure", tag);

        var published = run.Consumer.Values.First(v => v.TagId == tag.Id);
        Assert.Equal(Quality.Good, published.Quality);
        Assert.Equal(JsonValueKind.Object, published.Value.ValueKind);
        var fields = published.Value.EnumerateObject().Select(p => p.Name).ToList();
        Assert.Contains("Temperature", fields);
        Assert.Contains("Pressure", fields);
        Assert.Contains("HeaterState", fields);
        // A nested structure field is a nested JSON object.
        Assert.Equal(JsonValueKind.Object, published.Value.GetProperty("Temperature").ValueKind);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-52")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.17")]
    [Trait("Requirement", "FDS-OPC-14.22")]
    public async Task Array_is_published_as_a_JSON_array_of_its_elements()
    {
        await using var client = await rig.ConnectTestClientAsync();
        await client.WriteAsync(client.TestNode("Array.Double"), new Variant(new ArrayOf<double>(new[] { 0.0 })));
        var tag = new TestTag("Array.Double", client.TestAddress("Array.Double"), DataType.Json);
        await using var run = await StartAsync(client, "It52Array", tag);

        double[] written = [1.5, 2.0, -3.25];
        await client.WriteAsync(client.TestNode("Array.Double"), new Variant(new ArrayOf<double>(written)));

        await Eventually.HoldsAsync(() => run.Consumer.Values.Any(v => v.TagId == tag.Id && v.Quality == Quality.Good
                && v.Value.ValueKind == JsonValueKind.Array && v.Value.EnumerateArray().Select(e => e.GetDouble()).SequenceEqual(written)),
            Eventually.DefaultDeadline, () => $"the array is published as [1.5, 2, -3.25]; got [{string.Join(", ",
                run.Consumer.Values.Where(v => v.TagId == tag.Id).Select(v => $"{v.Quality} {v.Value.GetRawText()}"))}]");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-53")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "FDS-OPC-14.10")]
    public async Task Scaled_value_is_published_and_a_scaling_overflow_is_Bad_without_a_value()
    {
        await using var client = await rig.ConnectTestClientAsync();
        // Each check on its own node, so the overflow tag sees only Double.MaxValue after its start value 0.
        await client.WriteAsync(client.TestNode("Scalar.Float"), new Variant(0f));
        await client.WriteAsync(client.TestNode("Scalar.Double"), new Variant(0.0));
        var scaled = new TestTag("Scaled", client.TestAddress("Scalar.Float"), DataType.Double)
        {
            RawMin = 0,
            RawMax = 1000,
            ScaledMin = 0,
            ScaledMax = 100
        };
        var overflow = new TestTag("Overflow", client.TestAddress("Scalar.Double"), DataType.Double)
        {
            RawMin = 0,
            RawMax = 1000,
            ScaledMin = 0,
            ScaledMax = 1E308
        };
        await using var run = await StartAsync(client, "It53", scaled, overflow);

        await run.WriteAndExpectAsync(scaled, "Scalar.Float", new DataValue(new Variant(500f)), Quality.Good, 50.0);
        await run.WriteAndExpectAsync(overflow, "Scalar.Double", new DataValue(new Variant(double.MaxValue)), Quality.Bad, null);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-56")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.21")]
    public async Task Array_of_structures_is_published_as_a_JSON_array_of_JSON_objects()
    {
        await using var client = await rig.ConnectTestClientAsync();
        // OPC PLC's Server object: the OutputArguments of GetMonitoredItems hold 2 Argument structures, ServerHandles and ClientHandles.
        var tag = new TestTag("OutputArguments", VariableIds.Server_GetMonitoredItems_OutputArguments.ToString()!, DataType.Json);

        await using var run = await StartAsync(client, "It56", tag);

        var published = run.Consumer.Values.First(v => v.TagId == tag.Id);
        output.WriteLine($"Published {published.Quality} {published.Value.GetRawText()}");
        Assert.Equal(Quality.Good, published.Quality);
        Assert.Equal(JsonValueKind.Array, published.Value.ValueKind);
        var elements = published.Value.EnumerateArray().ToList();
        Assert.Equal(2, elements.Count);
        Assert.All(elements, e => Assert.Equal(JsonValueKind.Object, e.ValueKind));
        Assert.Equal(["ServerHandles", "ClientHandles"], elements.Select(e => e.GetProperty("Name").GetString()));
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-57")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-14.23")]
    public async Task Scaling_configured_on_a_structure_or_an_array_tag_publishes_Bad_quality()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var boilerStatus = await client.FindNodeAsync("BoilerStatus");
        Assert.NotNull(boilerStatus);
        // Array.Double starts as null: a written array makes its value an array.
        await client.WriteAsync(client.TestNode("Array.Double"), new Variant(new ArrayOf<double>(new[] { 100.0, 500.0 })));
        var structure = new TestTag("BoilerStatus", boilerStatus.ToString()!, DataType.Json)
        {
            RawMin = 0,
            RawMax = 1000,
            ScaledMin = 0,
            ScaledMax = 100
        };
        var array = new TestTag("Array.Double", client.TestAddress("Array.Double"), DataType.Json)
        {
            RawMin = 0,
            RawMax = 1000,
            ScaledMin = 0,
            ScaledMax = 100
        };

        await using var run = await StartAsync(client, "It57", structure, array);

        foreach (var tag in new[] { structure, array })
        {
            var values = run.Consumer.Values.Where(v => v.TagId == tag.Id).ToList();
            output.WriteLine($"{tag.Name}: {string.Join(", ", values.Select(v => $"{v.Quality} {v.Value.GetRawText()}"))}");
            Assert.NotEmpty(values);
            Assert.All(values, v => Assert.Equal(Quality.Bad, v.Quality));
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-54")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-12.1")]
    [Trait("Requirement", "FDS-OPC-12.2")]
    [Trait("Requirement", "FDS-OPC-12.3")]
    public async Task Server_status_code_maps_to_Good_Uncertain_and_Bad_quality()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = new TestTag("Int32", client.TestAddress("Scalar.Int32"), DataType.Int32);
        await using var run = await StartAsync(client, "It54", tag);

        // A status is written together with a value: a status-only write gets BadTypeMismatch.
        await run.WriteAndExpectAsync(tag, "Scalar.Int32", new DataValue(new Variant(541), StatusCodes.Good), Quality.Good, 541);
        await run.WriteAndExpectAsync(tag, "Scalar.Int32", new DataValue(new Variant(542), StatusCodes.UncertainLastUsableValue), Quality.Uncertain, Any);
        await run.WriteAndExpectAsync(tag, "Scalar.Int32", new DataValue(new Variant(543), StatusCodes.BadSensorFailure), Quality.Bad, Any);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-55")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-12.4")]
    [Trait("Requirement", "FDS-OPC-12.5")]
    public async Task Source_timestamp_is_the_value_timestamp_and_without_one_the_publish_time_is_used()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = new TestTag("Int32", client.TestAddress("Scalar.Int32"), DataType.Int32);
        await using var run = await StartAsync(client, "It55", tag);
        var source = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var withSource = await run.WriteAndExpectAsync(tag, "Scalar.Int32",
            new DataValue(new Variant(551), StatusCodes.Good, new DateTimeUtc(source)), Quality.Good, 551);
        var withoutSource = await run.WriteAndExpectAsync(tag, "Scalar.Int32", new DataValue(new Variant(552)), Quality.Good, 552);

        Assert.Equal(source, ParseUtc(withSource.Timestamp));
        // Near the time the test received it. Still rules out a missing timestamp and the earlier write's source timestamp.
        var difference = withoutSource.ReceivedAt.UtcDateTime - ParseUtc(withoutSource.Timestamp);
        Assert.InRange(difference, -PublishTimeTolerance, PublishTimeTolerance);
    }

    private static DateTime ParseUtc(string timestamp)
        => DateTime.Parse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    /// <summary>Marks an expected value that is not checked.</summary>
    private static readonly object Any = new();

    private async Task<Run> StartAsync(OpcUaTestClient client, string deviceName, params TestTag[] tags)
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = deviceName, Tags = tags };
        var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        try
        {
            var service = await ServiceUnderTest.StartAsync(rig, device, output);
            var run = new Run(client, consumer, service);
            // The first value of every tag is the node's current value, published once the tag is monitored.
            await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Any(v => v.TagId == t.Id)), Eventually.DefaultDeadline,
                "every tag publishes its current value");
            return run;
        }
        catch
        {
            await consumer.DisposeAsync();
            throw;
        }
    }

    /// <summary>A started service with its broker consumer, for tests that write a value and wait for what is published.</summary>
    private sealed class Run(OpcUaTestClient client, BrokerConsumer consumer, ServiceUnderTest service) : IAsyncDisposable
    {
        /// <summary>The broker consumer of the run.</summary>
        public BrokerConsumer Consumer => consumer;

        /// <summary>
        /// Writes <paramref name="written"/> to <paramref name="node"/> and waits for a message of <paramref name="tag"/> with
        /// <paramref name="quality"/> and <paramref name="expected"/> (null: no value, <see cref="Any"/>: not checked).
        /// </summary>
        public async Task<ReceivedValue> WriteAndExpectAsync(TestTag tag, string node, DataValue written, Quality quality, object? expected)
        {
            var seen = consumer.Values.Count;
            await client.WriteAsync(client.TestNode(node), written);
            ReceivedValue? published = null;
            await Eventually.HoldsAsync(
                () => (published = consumer.Values.Skip(seen).FirstOrDefault(v => v.TagId == tag.Id && v.Quality == quality
                    && (ReferenceEquals(expected, Any) || (expected is null ? v.Value.ValueKind == JsonValueKind.Null : Matches(v.Value, expected))))) is not null,
                Eventually.DefaultDeadline,
                () => $"{tag.Name}: {written.WrappedValue} is published {quality} as {expected ?? "null"}; got [{string.Join(", ",
                    consumer.Values.Where(v => v.TagId == tag.Id).Select(v => $"{v.Quality} {v.Value.GetRawText()}"))}] (all values of the tag)");
            return published!;
        }

        public async ValueTask DisposeAsync()
        {
            await service.DisposeAsync();
            await consumer.DisposeAsync();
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
