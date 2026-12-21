using Opc.Ua;
using Opc.Ua.Client;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaMapperTests
{
    public static TheoryData<uint, Quality> StatusCodesAndQualities() => new()
    {
        { StatusCodes.Good.Code, Quality.Good },
        { StatusCodes.GoodClamped.Code, Quality.Good },
        { StatusCodes.Uncertain.Code, Quality.Uncertain },
        { StatusCodes.UncertainLastUsableValue.Code, Quality.Uncertain },
        { StatusCodes.Bad.Code, Quality.Bad },
        { StatusCodes.BadNodeIdUnknown.Code, Quality.Bad }
    };

    [Theory]
    [MemberData(nameof(StatusCodesAndQualities))]
    [Trait("Requirement", "FDS-OPC-12.1")]
    [Trait("Requirement", "FDS-OPC-12.2")]
    [Trait("Requirement", "FDS-OPC-12.3")]
    [Trait("Requirement", "SDS-OPC-78")]
    public void Status_code_maps_good_to_good_uncertain_to_uncertain_and_every_other_code_to_bad(uint code, Quality expected)
    {
        Assert.Equal(expected, OpcUaMapper.ToQuality(new StatusCode(code)));
    }

    [Theory]
    [InlineData(ConnectionState.Connecting, DeviceState.Connecting)]
    [InlineData(ConnectionState.Connected, DeviceState.Connected)]
    [InlineData(ConnectionState.Reconnecting, DeviceState.Connecting)]
    [InlineData(ConnectionState.Failover, DeviceState.Connecting)]
    [InlineData(ConnectionState.Disconnected, DeviceState.Connecting)]
    [Trait("Requirement", "FDS-OPC-17.24")]
    [Trait("Requirement", "SDS-OPC-126")]
    public void Lost_connection_states_map_to_connecting(ConnectionState state, DeviceState expected)
    {
        Assert.Equal(expected, OpcUaMapper.ToDeviceState(state));
    }

    public static TheoryData<uint, bool> IdentityStatusCodes() => new()
    {
        { StatusCodes.BadUserAccessDenied.Code, true },
        { StatusCodes.BadIdentityTokenInvalid.Code, true },
        { StatusCodes.BadIdentityTokenRejected.Code, true },
        { StatusCodes.BadUserSignatureInvalid.Code, true },
        { StatusCodes.BadNotConnected.Code, false },
        { StatusCodes.Bad.Code, false }
    };

    [Theory]
    [MemberData(nameof(IdentityStatusCodes))]
    [Trait("Requirement", "FDS-OPC-09.4")]
    [Trait("Requirement", "SDS-OPC-63")]
    public void Only_identity_status_codes_count_as_a_rejected_user_identity(uint code, bool expected)
    {
        Assert.Equal(expected, OpcUaMapper.IsUserIdentityRejected(new StatusCode(code)));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-09.2")]
    [Trait("Requirement", "SDS-EMAP-11")]
    public void Sign_maps_to_message_security_mode_sign()
    {
        Assert.Equal(MessageSecurityMode.Sign, OpcUaMapper.ToMessageSecurityMode(OpcUaSecurityMode.Sign));
    }
}
