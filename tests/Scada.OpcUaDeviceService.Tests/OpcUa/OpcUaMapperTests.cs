using Opc.Ua;
using Scada.Domain.Tags;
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
}
