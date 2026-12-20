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
        Assert.True(parsed.TryGetValue(out uint identifier) && identifier == 5002u);
    }

    private const string MachineNamespace = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/";

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 4)]
    [Trait("Requirement", "FDS-EMAP-01.1")]
    [Trait("Requirement", "FDS-EMAP-01.2")]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-72")]
    [Trait("Requirement", "SDS-OPC-352")]
    [Trait("Requirement", "SDS-EMAP-14")]
    [Trait("Requirement", "SDS-EMAP-105")]
    public void Namespace_uri_address_resolves_to_the_namespace_index_of_the_given_table(int extraBefore, ushort expectedIndex)
    {
        var table = new NamespaceTable();
        for (var i = 0; i < extraBefore; i++)
        {
            table.GetIndexOrAppend($"urn:other:{i}");
        }

        table.GetIndexOrAppend(MachineNamespace);

        Assert.Equal(new NodeId("Level", expectedIndex), TagAddressResolver.Resolve($"nsu={MachineNamespace};s=Level", table));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-72")]
    [Trait("Requirement", "SDS-OPC-352")]
    public void Namespace_index_address_is_parsed_as_written()
    {
        Assert.Equal(new NodeId("Level", 2), TagAddressResolver.Resolve("ns=2;s=Level", new NamespaceTable()));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-01.3")]
    [Trait("Requirement", "SDS-EMAP-15")]
    public void Namespace_uri_missing_from_the_table_resolves_to_null()
    {
        Assert.True(TagAddressResolver.Resolve("nsu=urn:not-on-this-server;s=Level", new NamespaceTable()).IsNull);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "SDS-OPC-73")]
    public void Malformed_address_throws()
    {
        Assert.ThrowsAny<Exception>(() => TagAddressResolver.Resolve("ns=x;q=Level", new NamespaceTable()));
    }
}
