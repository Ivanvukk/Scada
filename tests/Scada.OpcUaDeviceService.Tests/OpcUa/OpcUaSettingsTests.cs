using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaSettingsTests
{
    private static OpcUaSettings Valid() => new() { EndpointUrl = "opc.tcp://plc01:4840" };

    private static OpcUaSettings FromJson(string json)
        => DeviceSettingsSerializer.Deserialize<OpcUaSettings>(new Device { DeviceType = DeviceType.OpcUa, Settings = json });

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.1")]
    [Trait("Requirement", "FDS-OPC-02.3")]
    [Trait("Requirement", "FDS-OPC-02.4")]
    [Trait("Requirement", "FDS-OPC-02.12")]
    [Trait("Requirement", "FDS-OPC-02.13")]
    [Trait("Requirement", "SDS-OPC-08")]
    public void Settings_with_defaults_and_an_opc_tcp_endpoint_are_valid()
    {
        Assert.Empty(Valid().Validate());
    }

    [Theory]
    [InlineData("http://plc01:4840")]
    [InlineData("plc01:4840")]
    [InlineData("")]
    [Trait("Requirement", "FDS-OPC-02.1")]
    [Trait("Requirement", "SDS-OPC-08")]
    public void Endpoint_without_an_opc_ua_scheme_is_invalid(string endpointUrl)
    {
        var settings = Valid();
        settings.EndpointUrl = endpointUrl;

        Assert.Contains(settings.Validate(), e => e.Contains("EndpointUrl", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [Trait("Requirement", "FDS-OPC-02.3")]
    [Trait("Requirement", "FDS-OPC-02.4")]
    [Trait("Requirement", "SDS-OPC-08")]
    public void Publishing_interval_and_session_timeout_of_zero_or_less_are_invalid(int value)
    {
        var settings = Valid();
        settings.PublishingInterval = value;
        settings.SessionTimeout = value;

        var errors = settings.Validate();

        Assert.Contains(errors, e => e.StartsWith("PublishingInterval", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("SessionTimeout", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.2")]
    [Trait("Requirement", "SDS-OPC-09")]
    public void Undefined_security_mode_is_invalid()
    {
        var settings = Valid();
        settings.SecurityMode = (OpcUaSecurityMode)42;

        Assert.Contains(settings.Validate(), e => e.Contains("SecurityMode", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(500, false)]
    [InlineData(1001, true)]
    [Trait("Requirement", "FDS-OPC-02.12")]
    [Trait("Requirement", "SDS-OPC-267")]
    public void Silence_limit_of_1000_ms_or_less_is_invalid(int silenceLimit, bool valid)
    {
        var settings = Valid();
        settings.PublishingInterval = 100;
        settings.SilenceLimit = silenceLimit;

        Assert.Equal(valid, settings.Validate().Count == 0);
    }

    [Theory]
    [InlineData(1500, 3000, false)]
    [InlineData(1500, 3001, true)]
    [InlineData(1000, 2000, false)]
    [Trait("Requirement", "FDS-OPC-02.13")]
    [Trait("Requirement", "SDS-OPC-270")]
    public void Silence_limit_of_two_publishing_intervals_or_less_is_invalid(int publishingInterval, int silenceLimit, bool valid)
    {
        var settings = Valid();
        settings.PublishingInterval = publishingInterval;
        settings.SilenceLimit = silenceLimit;

        Assert.Equal(valid, settings.Validate().Count == 0);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-03.2")]
    [Trait("Requirement", "FDS-OPC-03.3")]
    [Trait("Requirement", "FDS-OPC-03.4")]
    [Trait("Requirement", "FDS-OPC-03.5")]
    [Trait("Requirement", "FDS-OPC-03.8")]
    [Trait("Requirement", "SDS-OPC-17")]
    [Trait("Requirement", "SDS-OPC-18")]
    [Trait("Requirement", "SDS-OPC-266")]
    public void Omitted_settings_take_the_documented_defaults()
    {
        var settings = FromJson("""{ "EndpointUrl": "opc.tcp://plc01:4840" }""");

        Assert.Equal(OpcUaSecurityMode.SignAndEncrypt, settings.SecurityMode);
        Assert.Equal(500, settings.PublishingInterval);
        Assert.Equal(60000, settings.SessionTimeout);
        Assert.False(settings.AutoAcceptUntrustedCertificates);
        Assert.Equal(2000, settings.SilenceLimit);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-03.1")]
    [Trait("Requirement", "SDS-OPC-16")]
    public void Omitted_reconnect_period_is_5000_ms()
    {
        var device = System.Text.Json.JsonSerializer.Deserialize<Device>("""{ "Name": "PLC_1" }""")!;

        Assert.Equal(5000, device.ReconnectPeriod);
    }
}
