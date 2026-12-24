using Opc.Ua;
using Scada.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Euromap;

/// <summary>
/// The companion profile of EUROMAP 77 and its selection by interface profile.
/// </summary>
public sealed class Euromap77ProfileTests
{
    private static CompanionProfile Profile => Euromap77Profile.Instance;

    private static PlaceholderContainer Container((string? NamespaceUri, string Name) name) => Assert.Single(Profile.Containers, c => c.Name == name);

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.1")]
    [Trait("Requirement", "FDS-CMP-11.3")]
    [Trait("Requirement", "FDS-EMAP-11.8")]
    [Trait("Requirement", "SDS-CMP-04")]
    [Trait("Requirement", "SDS-EMAP-140")]
    public void The_Euromap77_interface_profile_has_the_EUROMAP_77_companion_profile()
    {
        Assert.Same(Euromap77Profile.Instance, CompanionProfiles.For(InterfaceProfile.Euromap77));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-11.3")]
    [Trait("Requirement", "FDS-EMAP-11.8")]
    [Trait("Requirement", "FDS-CMP-02.1")]
    [Trait("Requirement", "FDS-CMP-03.1")]
    [Trait("Requirement", "SDS-EMAP-139")]
    [Trait("Requirement", "SDS-CMP-111")]
    public void The_profile_DeviceSet_is_the_DI_DeviceSet_of_DiIds()
    {
        Assert.Equal(DiIds.DeviceSet, Profile.DeviceSet);
        Assert.Equal(ExpandedNodeId.Parse("nsu=http://opcfoundation.org/UA/DI/;i=5001"), DiIds.DeviceSet);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.15")]
    [Trait("Requirement", "SDS-EMAP-141")]
    public void The_interface_type_is_IMM_MES_InterfaceType()
    {
        Assert.Equal(EuromapIds.ImmMesInterfaceType, Profile.InterfaceType);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.16")]
    [Trait("Requirement", "SDS-EMAP-142")]
    public void The_identification_is_MachineInformation_with_its_properties()
    {
        Assert.Equal(EuromapIds.MachineInformation, Profile.Identification);
        Assert.Equal(EuromapIds.MachineInformationProperties, Profile.IdentificationProperties);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.17")]
    [Trait("Requirement", "SDS-EMAP-143")]
    public void The_containers_are_Moulds_InjectionUnits_and_PowerUnits_with_their_placeholder_types()
    {
        Assert.Equal([EuromapIds.Moulds, EuromapIds.InjectionUnits, EuromapIds.PowerUnits], Profile.Containers.Select(c => c.Name));
        Assert.Equal([EuromapIds.MouldType, EuromapIds.InjectionUnitType, EuromapIds.PowerUnitType], Profile.Containers.Select(c => c.PlaceholderType));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.18")]
    [Trait("Requirement", "SDS-EMAP-144")]
    public void Moulds_and_InjectionUnits_name_an_IsPresent_property_and_PowerUnits_none()
    {
        Assert.Equal(EuromapIds.MouldIsPresent, Container(EuromapIds.Moulds).IsPresent);
        Assert.Equal(EuromapIds.InjectionUnitIsPresent, Container(EuromapIds.InjectionUnits).IsPresent);
        Assert.Null(Container(EuromapIds.PowerUnits).IsPresent);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.13")]
    [Trait("Requirement", "SDS-EMAP-152")]
    public void Moulds_and_InjectionUnits_nest_their_TemperatureZones_object_with_the_temperature_zone_type()
    {
        Assert.Equal(new NestedContainer(EuromapIds.MouldTemperatureZones, EuromapIds.TemperatureZoneType), Container(EuromapIds.Moulds).Nested);
        Assert.Equal(new NestedContainer(EuromapIds.InjectionUnitTemperatureZones, EuromapIds.TemperatureZoneType),
            Container(EuromapIds.InjectionUnits).Nested);
        Assert.Null(Container(EuromapIds.PowerUnits).Nested);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-10.7")]
    [Trait("Requirement", "FDS-EMAP-10.8")]
    [Trait("Requirement", "SDS-EMAP-145")]
    [Trait("Requirement", "SDS-CMP-03")]
    public void The_profile_facets_are_the_Basic_Jobs_and_ProductionDatasetManagement_URIs()
    {
        Assert.Equal(
            [
                "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Basic",
                "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Jobs",
                "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/ProductionDatasetManagement"
            ],
            Profile.Facets.Select(f => f.Uri));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-07.15")]
    [Trait("Requirement", "SDS-EMAP-148")]
    public void Jobs_and_ProductionDatasetManagement_facets_own_their_objects_and_Basic_none()
    {
        Assert.Null(Facet(EuromapIds.BasicFacet).ObjectName);
        Assert.Equal(("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/", "Jobs"), Facet(EuromapIds.JobsFacet).ObjectName);
        Assert.Equal(("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/", "ProductionDatasetManagement"),
            Facet(EuromapIds.ProductionDatasetManagementFacet).ObjectName);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-05.11")]
    [Trait("Requirement", "FDS-EMAP-05.12")]
    [Trait("Requirement", "SDS-EMAP-44")]
    [Trait("Requirement", "SDS-EMAP-45")]
    public void Request_event_types_of_OPC_40083_belong_to_the_Jobs_and_ProductionDatasetManagement_facets()
    {
        const string generalTypes = "nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=";
        Assert.Equal(new[] { 1027, 1028, 1025 }.Select(i => ExpandedNodeId.Parse(generalTypes + i)), Facet(EuromapIds.JobsFacet).EventTypes);
        Assert.Equal(new[] { 1040, 1006, 1007 }.Select(i => ExpandedNodeId.Parse(generalTypes + i)),
            Facet(EuromapIds.ProductionDatasetManagementFacet).EventTypes);
        Assert.Empty(Facet(EuromapIds.BasicFacet).EventTypes);
    }

    private static ProfileFacet Facet(string uri) => Profile.Facets.Single(f => f.Uri == uri);

    [Fact]
    [Trait("Requirement", "FDS-EMAP-05.16")]
    [Trait("Requirement", "SDS-EMAP-147")]
    public void The_profile_event_types_include_LogbookEventType_and_CycleParametersEventType_of_OPC_40083()
    {
        Assert.Contains(ExpandedNodeId.Parse("nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=1011"), Profile.EventTypes);
        Assert.Contains(ExpandedNodeId.Parse("nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=1038"), Profile.EventTypes);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-06.1")]
    [Trait("Requirement", "FDS-EMAP-06.2")]
    [Trait("Requirement", "FDS-EMAP-06.3")]
    [Trait("Requirement", "SDS-EMAP-47")]
    public void The_profile_event_types_include_the_three_condition_types_of_OPC_40083()
    {
        Assert.Contains(ExpandedNodeId.Parse("nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=1004"), Profile.EventTypes);
        Assert.Contains(ExpandedNodeId.Parse("nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=1052"), Profile.EventTypes);
        Assert.Contains(ExpandedNodeId.Parse("nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=1070"), Profile.EventTypes);
        Assert.Equal(5, Profile.EventTypes.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.19")]
    [Trait("Requirement", "FDS-CMP-03.13")]
    [Trait("Requirement", "SDS-EMAP-154")]
    [Trait("Requirement", "SDS-CMP-155")]
    public void The_Variable_list_is_every_variable_of_the_IMM2MES_and_GeneralTypes_namespaces()
    {
        Assert.Equal([EuromapIds.Imm2MesNamespace, EuromapIds.GeneralTypesNamespace], Profile.VariableNamespaces);
    }
}
