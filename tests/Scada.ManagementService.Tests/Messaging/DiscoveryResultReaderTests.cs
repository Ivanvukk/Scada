using System.Text;
using System.Text.Json;
using Scada.ManagementService.Messaging;

namespace Scada.ManagementService.Tests.Messaging;

public sealed class DiscoveryResultReaderTests
{
    private static ReadOnlyMemory<byte> Body(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    [Trait("Requirement", "FDS-MD-01.1")]
    [Trait("Requirement", "FDS-MD-01.3")]
    [Trait("Requirement", "SDS-MD-07")]
    public void Reads_deviceId_as_key_timestamp_as_utc_report_time_and_the_body_as_content()
    {
        var deviceId = Guid.NewGuid();
        var json = $$"""{"deviceId":"{{deviceId}}","timestamp":"2026-12-22T09:30:00.125Z","profile":1,"facets":[],"interfaces":[],"analogItems":[]}""";

        var result = DiscoveryResultReader.Read(Body(json));

        Assert.Equal(deviceId, result.DeviceId);
        Assert.Equal(new DateTime(2026, 12, 22, 9, 30, 0, 125, DateTimeKind.Utc), result.ReportTime);
        Assert.Equal(DateTimeKind.Utc, result.ReportTime.Kind);
        Assert.Equal(json, result.Content);
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-01.3")]
    [Trait("Requirement", "SDS-MD-07")]
    public void A_timestamp_with_an_offset_is_converted_to_utc()
    {
        var json = $$"""{"deviceId":"{{Guid.NewGuid()}}","timestamp":"2026-12-22T10:30:00+01:00"}""";

        var result = DiscoveryResultReader.Read(Body(json));

        Assert.Equal(new DateTime(2026, 12, 22, 9, 30, 0, DateTimeKind.Utc), result.ReportTime);
    }

    [Theory]
    [Trait("Requirement", "FDS-MD-01.6")]
    [Trait("Requirement", "SDS-MD-07")]
    [Trait("Requirement", "SDS-MD-08")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"timestamp":"2026-12-22T09:30:00Z"}""")]
    [InlineData("""{"deviceId":"6f1c2f5e-3c9a-4d8b-9a51-0d2f6c1b7e10"}""")]
    [InlineData("""{"deviceId":"no-guid","timestamp":"2026-12-22T09:30:00Z"}""")]
    [InlineData("""{"deviceId":42,"timestamp":"2026-12-22T09:30:00Z"}""")]
    [InlineData("""{"deviceId":"6f1c2f5e-3c9a-4d8b-9a51-0d2f6c1b7e10","timestamp":"yesterday"}""")]
    public void An_unreadable_body_throws(string json)
    {
        var exception = Record.Exception(() => DiscoveryResultReader.Read(Body(json)));

        Assert.True(exception is JsonException or InvalidOperationException or FormatException, $"Unexpected {exception?.GetType()}");
    }
}
