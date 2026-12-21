using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Configuration;

public sealed class OpcUaDeviceValidatorTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-02.5")]
    [Trait("Requirement", "FDS-OPC-02.7")]
    [Trait("Requirement", "FDS-OPC-02.8")]
    [Trait("Requirement", "SDS-OPC-11")]
    [Trait("Requirement", "SDS-OPC-12")]
    [Trait("Requirement", "SDS-OPC-13")]
    public void Device_and_settings_errors_are_returned_in_one_list()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice(endpointUrl: "not-a-url");
        device.ReconnectPeriod = 0;
        device.Authentication = (DeviceAuthentication)42;

        var errors = OpcUaDeviceValidator.Validate(device, out var settings);

        Assert.Equal(3, errors.Count);
        Assert.NotNull(settings);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.6")]
    [Trait("Requirement", "SDS-OPC-10")]
    public void Unreadable_settings_are_a_validation_error()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Settings = "{ not json";

        var errors = OpcUaDeviceValidator.Validate(device, out var settings);

        Assert.Single(errors);
        Assert.Null(settings);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.5")]
    [Trait("Requirement", "SDS-OPC-13")]
    public void Valid_device_has_no_errors()
    {
        var errors = OpcUaDeviceValidator.Validate(FakeDeviceConfigurationProvider.ValidDevice(), out OpcUaSettings? settings);

        Assert.Empty(errors);
        Assert.Equal("opc.tcp://localhost:4840", settings!.EndpointUrl);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.11")]
    [Trait("Requirement", "SDS-OPC-256")]
    public void Validation_takes_no_tags_so_an_invalid_tag_adds_no_error()
    {
        var parameters = typeof(OpcUaDeviceValidator).GetMethod(nameof(OpcUaDeviceValidator.Validate))!.GetParameters();

        Assert.DoesNotContain(parameters, p => p.ParameterType.ToString().Contains("Tag", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-25.3")]
    [Trait("Requirement", "SDS-OPC-178")]
    public void User_name_with_security_mode_none_is_valid()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Authentication = DeviceAuthentication.UserName;
        device.CredentialId = Guid.NewGuid();
        DeviceSettingsSerializer.Serialize(device, new OpcUaSettings { EndpointUrl = "opc.tcp://localhost:4840", SecurityMode = OpcUaSecurityMode.None });

        var errors = OpcUaDeviceValidator.Validate(device, out _);

        Assert.Empty(errors);
    }
}
