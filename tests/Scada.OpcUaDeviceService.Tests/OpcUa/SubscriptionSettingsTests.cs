using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class SubscriptionSettingsTests
{
    public static TheoryData<OpcUaSecurityMode, MessageSecurityMode> SecurityModes() => new()
    {
        { OpcUaSecurityMode.None, MessageSecurityMode.None },
        { OpcUaSecurityMode.Sign, MessageSecurityMode.Sign },
        { OpcUaSecurityMode.SignAndEncrypt, MessageSecurityMode.SignAndEncrypt }
    };

    [Theory]
    [MemberData(nameof(SecurityModes))]
    [Trait("Requirement", "FDS-OPC-06.1")]
    [Trait("Requirement", "SDS-OPC-37")]
    public void Session_connects_to_the_configured_endpoint_with_the_configured_security_mode(OpcUaSecurityMode mode, MessageSecurityMode expected)
    {
        var settings = new OpcUaSettings { EndpointUrl = "opc.tcp://plc01:4840", SecurityMode = mode };

        var arguments = SubscriptionSettings.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), settings);

        Assert.Equal(("opc.tcp://plc01:4840", expected), (arguments.EndpointUrl, arguments.SecurityMode));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-08.4")]
    [Trait("Requirement", "FDS-OPC-08.5")]
    [Trait("Requirement", "SDS-OPC-306")]
    public void Session_checks_the_endpoint_host_name_against_the_server_certificate()
    {
        var arguments = SubscriptionSettings.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), new OpcUaSettings());

        Assert.True(arguments.CheckDomain);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.2")]
    [Trait("Requirement", "SDS-OPC-38")]
    public void Session_requests_the_configured_session_timeout()
    {
        var arguments = SubscriptionSettings.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), new OpcUaSettings { SessionTimeout = 45000 });

        Assert.Equal(TimeSpan.FromMilliseconds(45000), arguments.SessionTimeout);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.3")]
    [Trait("Requirement", "SDS-OPC-39")]
    public void Session_is_named_scada_followed_by_the_device_name()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Name = "Boiler_7";

        var arguments = SubscriptionSettings.SessionArguments(device, new OpcUaSettings());

        Assert.Equal("Scada.Boiler_7", arguments.SessionName);
    }

    [Theory]
    [InlineData(100, 10u)]
    [InlineData(300, 3u)]
    [InlineData(500, 2u)]
    [InlineData(1000, 1u)]
    [InlineData(3000, 1u)]
    [Trait("Requirement", "FDS-OPC-23.9")]
    [Trait("Requirement", "SDS-OPC-165")]
    public void Keep_alive_count_requests_at_most_1000_ms_or_one_publishing_interval(int publishingInterval, uint expected)
    {
        Assert.Equal(expected, SubscriptionSettings.KeepAliveCount(publishingInterval));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.2")]
    [Trait("Requirement", "FDS-OPC-22.5")]
    [Trait("Requirement", "FDS-OPC-23.9")]
    [Trait("Requirement", "SDS-OPC-67")]
    [Trait("Requirement", "SDS-OPC-158")]
    [Trait("Requirement", "SDS-OPC-165")]
    public void Subscription_uses_the_configured_publishing_interval_unchanged_and_is_enabled()
    {
        var options = SubscriptionSettings.CreateSubscriptionOptions(new SubscriptionOptions { PublishingEnabled = false },
            new OpcUaSettings { PublishingInterval = 250 });

        Assert.Equal(TimeSpan.FromMilliseconds(250), options.PublishingInterval);
        Assert.True(options.PublishingEnabled);
        Assert.Equal(4u, options.KeepAliveCount);
    }

    [Theory]
    // 3 × 10 = 30 < 10000 / 100 = 100
    [InlineData(100, 10000, 100u)]
    // Rounded up: 10001 / 100 = 100.01
    [InlineData(100, 10001, 101u)]
    // 3 × 10 = 30 > 2000 / 100 = 20
    [InlineData(100, 2000, 30u)]
    // 3 × 1 = 3 > 1000 / 2000 rounded up = 1
    [InlineData(2000, 1000, 3u)]
    [InlineData(1000, 60000, 60u)]
    [Trait("Requirement", "FDS-OPC-10.2")]
    [Trait("Requirement", "SDS-OPC-165")]
    [Trait("Requirement", "SDS-OPC-307")]
    public void Subscription_lifetime_count_covers_the_session_timeout_and_three_keep_alives(int publishingInterval, int sessionTimeout, uint expected)
    {
        var options = SubscriptionSettings.CreateSubscriptionOptions(new SubscriptionOptions(),
            new OpcUaSettings { PublishingInterval = publishingInterval, SessionTimeout = sessionTimeout });

        Assert.Equal(expected, options.LifetimeCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-09.1")]
    [Trait("Requirement", "SDS-EMAP-10")]
    public void Basic256_security_policy_is_passed_to_the_endpoint_selection()
    {
        var settings = new OpcUaSettings { SecurityMode = OpcUaSecurityMode.Sign, SecurityPolicy = OpcUaSecurityPolicy.Basic256 };

        var arguments = SubscriptionSettings.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), settings);

        Assert.Equal((SecurityPolicies.Basic256, MessageSecurityMode.Sign), (arguments.SecurityPolicyUri, arguments.SecurityMode));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-09.1")]
    [Trait("Requirement", "SDS-EMAP-09")]
    [Trait("Requirement", "SDS-EMAP-10")]
    [Trait("Requirement", "SDS-CMP-12")]
    [Trait("Requirement", "SDS-OPC-37")]
    public void Without_a_security_policy_the_endpoint_selection_keeps_the_null_policy()
    {
        var arguments = SubscriptionSettings.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), new OpcUaSettings());

        Assert.Null(arguments.SecurityPolicyUri);
    }
}
