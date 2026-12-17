using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class TagAddressResolverTests
{
    [Theory]
    [InlineData("nsu=http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/;s=Level", true)]
    [InlineData("ns=2;s=Level", false)]
    [InlineData("s=Level", false)]
    [Trait("Requirement", "FDS-EMAP-01.1")]
    [Trait("Requirement", "SDS-EMAP-13")]
    public void Only_an_address_starting_with_nsu_names_its_namespace_by_uri(string address, bool expected)
    {
        Assert.Equal(expected, TagAddressResolver.IsNamespaceUriAddress(address));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-01.1")]
    [Trait("Requirement", "SDS-EMAP-13")]
    public void Namespace_uri_address_is_parsed_with_its_uri_and_identifier()
    {
        var parsed = TagAddressResolver.ParseNamespaceUriAddress("nsu=http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/;i=5002");

        Assert.Equal("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/", parsed.NamespaceUri);
        Assert.Equal(5002u, parsed.Identifier);
    }
}
