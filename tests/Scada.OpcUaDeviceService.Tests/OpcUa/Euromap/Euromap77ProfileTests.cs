using Scada.OpcUaDeviceService.OpcUa;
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
    [Trait("Requirement", "SDS-EMAP-139")]
    public void The_profile_is_built_from_the_EuromapIds_constants()
    {
        Assert.Equal(EuromapIds.DeviceSet, Profile.DeviceSet);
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
    [Trait("Requirement", "SDS-EMAP-145")]
    public void The_Basic_facet_is_mandatory()
    {
        Assert.Contains(new ProfileFacet(EuromapIds.BasicFacet, Mandatory: true), Profile.Facets);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-10.8")]
    [Trait("Requirement", "SDS-EMAP-146")]
    public void The_Jobs_and_ProductionDatasetManagement_facets_are_optional()
    {
        Assert.Contains(new ProfileFacet(EuromapIds.JobsFacet, Mandatory: false), Profile.Facets);
        Assert.Contains(new ProfileFacet(EuromapIds.ProductionDatasetManagementFacet, Mandatory: false), Profile.Facets);
        Assert.Equal(3, Profile.Facets.Count);
    }
}
