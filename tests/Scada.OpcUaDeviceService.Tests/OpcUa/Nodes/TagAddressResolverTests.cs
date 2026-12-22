using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Nodes;

public sealed class TagAddressResolverTests
{
    [Theory]
    [InlineData("nsu=http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/;s=Level", true)]
    [InlineData("ns=2;s=Level", false)]
    [InlineData("s=Level", false)]
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "SDS-CMP-13")]
    public void Only_an_address_starting_with_nsu_names_its_namespace_by_uri(string address, bool expected)
    {
        Assert.Equal(expected, TagAddressResolver.IsNamespaceUriAddress(address));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "SDS-CMP-13")]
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
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "FDS-CMP-01.2")]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-72")]
    [Trait("Requirement", "SDS-CMP-14")]
    [Trait("Requirement", "SDS-CMP-109")]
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
    [Trait("Requirement", "SDS-CMP-109")]
    public void Namespace_index_address_is_parsed_as_written()
    {
        Assert.Equal(new NodeId("Level", 2), TagAddressResolver.Resolve("ns=2;s=Level", new NamespaceTable()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-01.3")]
    [Trait("Requirement", "SDS-CMP-17")]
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

    private const string DiNamespace = "http://opcfoundation.org/UA/DI/";

    [Theory]
    [InlineData("imm=IMM_1/http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#MachineInformation", true)]
    [InlineData("nsu=http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/;s=Level", false)]
    [InlineData("ns=2;s=Level", false)]
    [Trait("Requirement", "FDS-CMP-02.6")]
    [Trait("Requirement", "SDS-CMP-23")]
    public void Only_an_address_starting_with_imm_is_a_browse_path(string address, bool expected)
    {
        Assert.Equal(expected, TagAddressResolver.IsBrowsePathAddress(address));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.6")]
    [Trait("Requirement", "SDS-CMP-23")]
    public void Uri_element_ends_at_the_first_slash_after_its_hash()
    {
        var (immName, elements) = TagAddressResolver.ParseBrowsePathAddress(
            $"imm=IMM_1/{MachineNamespace}#MachineInformation/{DiNamespace}#Manufacturer");

        Assert.Equal("IMM_1", immName);
        Assert.Equal([(MachineNamespace, "MachineInformation"), (DiNamespace, "Manufacturer")], elements);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.6")]
    [Trait("Requirement", "FDS-CMP-02.7")]
    [Trait("Requirement", "SDS-CMP-23")]
    public void Plain_element_ends_at_the_next_slash_and_has_no_namespace_uri()
    {
        var (immName, elements) = TagAddressResolver.ParseBrowsePathAddress($"imm=IMM 2/Machine/{MachineNamespace}#Status/State");

        Assert.Equal("IMM 2", immName);
        Assert.Equal([(null, "Machine"), (MachineNamespace, "Status"), (null, "State")], elements);
    }

    [Theory]
    [InlineData("imm=")]
    [InlineData("imm=IMM_1")]
    [InlineData("imm=/Machine")]
    [InlineData("imm=IMM_1/")]
    [InlineData("imm=IMM_1/Machine//State")]
    [InlineData("imm=IMM_1/Machine/")]
    [InlineData("imm=IMM_1/http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/MachineInformation")]
    [InlineData("imm=IMM_1/http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#")]
    [InlineData("imm=IMM_1/http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#/State")]
    [Trait("Requirement", "FDS-CMP-02.6")]
    [Trait("Requirement", "SDS-CMP-23")]
    public void Invalid_browse_path_syntax_throws_format_exception(string address)
    {
        Assert.Throws<FormatException>(() => TagAddressResolver.ParseBrowsePathAddress(address));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.1")]
    [Trait("Requirement", "FDS-CMP-02.7")]
    [Trait("Requirement", "SDS-CMP-23")]
    [Trait("Requirement", "SDS-CMP-24")]
    public void Relative_path_gives_plain_names_the_namespace_of_the_previous_element()
    {
        var table = new NamespaceTable();
        var machine = (ushort)table.GetIndexOrAppend(MachineNamespace);
        var di = (ushort)table.GetIndexOrAppend(DiNamespace);
        var (_, elements) = TagAddressResolver.ParseBrowsePathAddress($"imm=IMM_1/Machine/{DiNamespace}#Identification/Manufacturer");

        var path = TagAddressResolver.BuildRelativePath(elements, table, machine);

        Assert.NotNull(path);
        Assert.Equal([new QualifiedName("Machine", machine), new QualifiedName("Identification", di), new QualifiedName("Manufacturer", di)],
            path.Elements.Span.ToArray().Select(e => e.TargetName));
        Assert.All(path.Elements.Span.ToArray(), e =>
            Assert.Equal((ReferenceTypeIds.HierarchicalReferences, false, true), (e.ReferenceTypeId, e.IsInverse, e.IncludeSubtypes)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.3")]
    [Trait("Requirement", "SDS-CMP-24")]
    public void Relative_path_with_a_namespace_uri_missing_from_the_table_is_null()
    {
        var table = new NamespaceTable();
        table.GetIndexOrAppend(MachineNamespace);
        var (_, elements) = TagAddressResolver.ParseBrowsePathAddress("imm=IMM_1/urn:not-on-this-server#Machine");

        Assert.Null(TagAddressResolver.BuildRelativePath(elements, table, 1));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.13")]
    [Trait("Requirement", "FDS-CMP-02.6")]
    [Trait("Requirement", "SDS-CMP-161")]
    [Trait("Requirement", "SDS-CMP-23")]
    public void Built_address_carries_the_namespace_uri_on_every_element_and_parses_back_to_the_same_elements()
    {
        (string NamespaceUri, string Name)[] elements =
        [
            ("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/", "InjectionUnits"),
            ("urn:acme:machine", "InjectionUnit_1"),
            ("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/", "TemperatureZones"),
            ("urn:acme:machine", "TemperatureZone_1"),
            ("http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/", "ActualTemperature")
        ];

        var address = TagAddressResolver.BuildAddress("IMM_Acme_12345", elements);

        Assert.Equal("imm=IMM_Acme_12345/http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#InjectionUnits/urn:acme:machine#InjectionUnit_1"
            + "/http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#TemperatureZones/urn:acme:machine#TemperatureZone_1"
            + "/http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#ActualTemperature", address);
        var (interfaceName, parsed) = TagAddressResolver.ParseBrowsePathAddress(address);
        Assert.Equal("IMM_Acme_12345", interfaceName);
        Assert.Equal(elements.Select(e => ((string?)e.NamespaceUri, e.Name)), parsed);
    }
}
