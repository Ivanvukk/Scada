---
title: EUROMAP 77 machine connection
level: SDS
area: EMAP
project: Scada.OpcUaDeviceService
parents: [euromap77.fds.md, companion-interfaces.fds.md]
status: Draft
owner: "@ivu"
version: 0.16.0
last_updated: 2026-12-23
---

# EUROMAP 77 machine connection — Software Design

FDS 0.14.0 ([euromap77.fds.md](euromap77.fds.md)) is implemented by the EUROMAP 77 profile in the sub-namespace `Scada.OpcUaDeviceService.OpcUa.Euromap` and by the wire contract in `Messaging`, on the wire contract of [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md). The generic behaviour is designed in [companion-interfaces.sds.md](companion-interfaces.sds.md), which this file extends together with [opc-ua-device.sds.md](opc-ua-device.sds.md).

## Terms

Terms of [euromap77.fds.md](euromap77.fds.md), [companion-interfaces.sds.md](companion-interfaces.sds.md), and [opc-ua-device.sds.md](opc-ua-device.sds.md) apply.

- **Euromap77Profile:** the static class in `OpcUa/Euromap/Euromap77Profile.cs` that holds the one `CompanionProfile` of EUROMAP 77.
- **EuromapIds** [PROPOSED]**:** the constants class holding the NodeIds, BrowseNames, and facet strings of the EUROMAP namespaces (the DI constants moved to `DiIds`, SDS-CMP-111), taken from the official NodeSet files (see Q-01). It stays in `OpcUa/Euromap/`.

## Design

### Profile definition [phase 1]

- **SDS-EMAP-139** (FDS-EMAP-11.3, 11.8) `Euromap77Profile.Instance` shall be the one `CompanionProfile` of EUROMAP 77, built from the constants of `EuromapIds`.
- **SDS-EMAP-140** (FDS-EMAP-11.8) `CompanionProfiles.For` shall return `Euromap77Profile.Instance` for the `InterfaceProfile` value `Euromap77`.
- **SDS-EMAP-141** (FDS-EMAP-03.15) `Euromap77Profile` shall set `CompanionProfile.InterfaceType` to `EuromapIds.ImmMesInterfaceType`, the IMM_MES_InterfaceType.
- **SDS-EMAP-142** (FDS-EMAP-03.16) `Euromap77Profile` shall set `CompanionProfile.Identification` to `EuromapIds.MachineInformation` and its properties to `EuromapIds.MachineInformationProperties`.
- **SDS-EMAP-143** (FDS-EMAP-03.17) `Euromap77Profile` shall list the containers Moulds, InjectionUnits, and PowerUnits with the placeholder types MouldType, InjectionUnitType, and PowerUnitType of `EuromapIds`.
- **SDS-EMAP-144** (FDS-EMAP-03.18) `Euromap77Profile` shall name the IsPresent property of the Moulds container and of the InjectionUnits container, and none for the PowerUnits container.
- **SDS-EMAP-145** (FDS-EMAP-10.7, 10.8) `Euromap77Profile` shall list the `ProfileFacet` records with the URIs `EuromapIds.BasicFacet`, `JobsFacet`, and `ProductionDatasetManagementFacet` in `CompanionProfile.Facets`, with Basic mandatory by documentation only.
- ~~**SDS-EMAP-146**~~ Replaced by SDS-EMAP-145 (owner decision 2026-12-21, architecture review A10).
- **SDS-EMAP-147** (FDS-EMAP-05.16) `Euromap77Profile` shall list LogbookEventType and CycleParametersEventType in `CompanionProfile.EventTypes`.
- **SDS-EMAP-148** (FDS-EMAP-07.15) `Euromap77Profile` shall name the Jobs object and the ProductionDatasetManagement object as the `ObjectName` of the facets Jobs and ProductionDatasetManagement, and none for Basic.
- **SDS-EMAP-149** (FDS-EMAP-08.15) [on hold] `Euromap77Profile` shall set `CompanionProfile.ProfileFileObject` [PROPOSED] to the TemporaryFileTransfer object of ProductionDatasetManagement.
- **SDS-EMAP-150** (FDS-EMAP-12.9) [on hold] `Euromap77Profile` shall set `CompanionProfile.WatchdogSetMethod` [PROPOSED] to SetWatchDogTime.
- **SDS-EMAP-151** (FDS-EMAP-12.10) [on hold] `Euromap77Profile` shall set `CompanionProfile.WatchdogResetMethod` [PROPOSED] to ResetWatchDog.
- **SDS-EMAP-154** (FDS-EMAP-03.19) `Euromap77Profile` shall set `CompanionProfile.VariableNamespaces` to `EuromapIds.Imm2MesNamespace` and `EuromapIds.GeneralTypesNamespace`, so the Variable list is every variable of these namespaces (see Q-14).

### Settings and profile gate [phase 1]

- ~~**SDS-EMAP-01**~~ Moved to SDS-CMP-01 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-106**~~ Moved to SDS-CMP-02 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-02**~~ Moved to SDS-CMP-05 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-03**~~ Moved to SDS-CMP-06 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-04**~~ Moved to SDS-CMP-07 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-05**~~ Moved to SDS-CMP-08 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-06**~~ Moved to SDS-CMP-09 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-07**~~ Moved to SDS-CMP-10 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-08**~~ Moved to SDS-CMP-11 (owner decision 2026-12-21, generic companion interfaces).

### Security policy [phase 1]

- **SDS-EMAP-09** (FDS-EMAP-09.1) `OpcUaSettings.SecurityPolicy` [PROPOSED] shall be a nullable `OpcUaSecurityPolicy` [PROPOSED] enum with the value `Basic256`.
- **SDS-EMAP-107** (FDS-OPC-02.2, FDS-EMAP-09.1) `OpcUaSettings.Validate` shall add an error when a non-null `SecurityPolicy` is not a defined `OpcUaSecurityPolicy` value.
- **SDS-EMAP-10** (FDS-EMAP-09.1) `ConnectAsync` shall pass `SecurityPolicies.Basic256` to `ManagedSessionBuilder.UseEndpoint` when `SecurityPolicy` is `Basic256` (see Q-11).
- **SDS-EMAP-11** (FDS-EMAP-09.2) `OpcUaMapper.ToMessageSecurityMode` shall keep mapping `Sign` to `MessageSecurityMode.Sign`, so the SDK signs each message of a Basic256 channel.
- **SDS-EMAP-12** (FDS-EMAP-09.5) `OpcUaLog.Basic256Set` [PROPOSED] shall log a Warning with `{DeviceName}` at each attempt start while `SecurityPolicy` is `Basic256`, called from `LogInsecureSettings`.

### Tag addressing [phase 1]

- ~~**SDS-EMAP-13**~~ Moved to SDS-CMP-13 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-14**~~ Moved to SDS-CMP-14 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-105**~~ Moved to SDS-CMP-15 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-137**~~ Moved to SDS-CMP-16 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-15**~~ Moved to SDS-CMP-17 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-16**~~ Moved to SDS-CMP-18 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-17**~~ Moved to SDS-CMP-19 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-18**~~ Moved to SDS-CMP-20 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-138**~~ Moved to SDS-CMP-21 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-112**~~ Moved to SDS-CMP-22 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-108**~~ Moved to SDS-CMP-23 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-109**~~ Moved to SDS-CMP-24 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-19**~~ Moved to SDS-CMP-25 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-20**~~ Moved to SDS-CMP-26 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-21**~~ Moved to SDS-CMP-27 (owner decision 2026-12-21, generic companion interfaces).

### Discovery [phase 1]

- ~~**SDS-EMAP-22**~~ Moved to SDS-CMP-28 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-23**~~ Struck: synchronous `ITypeTable.IsTypeOf` replaced by SDS-EMAP-119, owner decision 2026-12-20.
- ~~**SDS-EMAP-119**~~ Moved to SDS-CMP-29 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-24**~~ Moved to SDS-CMP-30 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-120**~~ Moved to SDS-CMP-31 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-121**~~ Moved to SDS-CMP-32 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-25**~~ Struck: FDS-EMAP-03.4 removed in FDS 0.12.0, replaced by SDS-EMAP-122 and 123.
- ~~**SDS-EMAP-122**~~ Moved to SDS-CMP-33 (owner decision 2026-12-21, generic companion interfaces).
- **SDS-EMAP-123** (FDS-EMAP-03.13) `InterfaceDiscovery` shall list the children of the TemperatureZones object of each present injection unit and mould whose type is a subtype of the temperature zone type of `EuromapIds`, named `<unit BrowseName>/<zone BrowseName>`.
- **SDS-EMAP-152** (FDS-EMAP-03.13) `Euromap77Profile` shall set the `NestedContainer` of the Moulds and InjectionUnits containers to their TemperatureZones object with the temperature zone type.
- ~~**SDS-EMAP-26**~~ Moved to SDS-CMP-34 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-27**~~ Moved to SDS-CMP-35 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-28**~~ Moved to SDS-CMP-36 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-29**~~ Moved to SDS-CMP-37 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-30**~~ Moved to SDS-CMP-38 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-126**~~ Moved to SDS-CMP-39 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-127**~~ Moved to SDS-CMP-40 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-31**~~ Moved to SDS-CMP-41 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-124**~~ Moved to SDS-CMP-42 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-110**~~ Moved to SDS-CMP-43 (owner decision 2026-12-21, generic companion interfaces).

### Value kinds [phase 1]

- ~~**SDS-EMAP-33** (FDS-EMAP-04.13) `EuromapSession` shall load the custom types of each session with `ComplexTypeSystem.LoadAsync` [PROPOSED], which takes the DataTypeDefinition attribute where present and the data type dictionary otherwise (see Q-01).~~ Struck in 0.9.0: the connection already loads the types for every profile, replaced by SDS-EMAP-135.
- ~~**SDS-EMAP-135**~~ Moved to SDS-CMP-44 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-34**~~ Moved to SDS-CMP-45 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-35**~~ Moved to SDS-CMP-46 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-36**~~ Struck: the converter no longer reads the property, replaced by SDS-EMAP-128 to 130, owner decision 2026-12-20.
- ~~**SDS-EMAP-37**~~ Struck: the converter no longer reads the property, replaced by SDS-EMAP-131 and 132, owner decision 2026-12-20.
- ~~**SDS-EMAP-128**~~ Moved to SDS-CMP-47 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-129**~~ Moved to SDS-CMP-48 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-130**~~ Moved to SDS-CMP-49 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-131**~~ Moved to SDS-CMP-50 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-132**~~ Moved to SDS-CMP-51 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-38**~~ Moved to SDS-CMP-52 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-39**~~ Moved to SDS-CMP-53 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-133**~~ Moved to SDS-CMP-54 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-40** (FDS-EMAP-04.9) `AddTagAsync` shall read the EngineeringUnits and EURange properties of an AnalogItemType variable with `TranslateBrowsePathsToNodeIdsAsync` and `ReadAsync` and hand them to `DiscoveryResultPublisher` for the `analogItems` field of `DiscoveryResultMessage`.~~ Struck in 0.9.0: owner decision, every analog type counts, replaced by SDS-EMAP-136.
- ~~**SDS-EMAP-136**~~ Moved to SDS-CMP-55 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-41**~~ Moved to SDS-CMP-56 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-134**~~ Moved to SDS-CMP-57 (owner decision 2026-12-21, generic companion interfaces).

### Events [phase 2]

- ~~**SDS-EMAP-42**~~ Moved to SDS-CMP-58 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-43**~~ Moved to SDS-CMP-59 (owner decision 2026-12-21, generic companion interfaces).
- **SDS-EMAP-44** (FDS-EMAP-05.11) `Euromap77Profile` shall assign RequestProductionDatasetListEventType, RequestProductionDatasetReadEventType, and RequestProductionDatasetWriteEventType to the `EventTypes` of the facet ProductionDatasetManagement.
- **SDS-EMAP-45** (FDS-EMAP-05.12) `Euromap77Profile` shall assign RequestJobListEventType, RequestCyclicJobListEventType, and RequestCyclicJobWriteEventType to the `EventTypes` of the facet Jobs.
- **SDS-EMAP-46** (FDS-EMAP-05.13) `Euromap77Profile` shall list GeneralModelChangeEventType in `CompanionProfile.EventTypes`.
- **SDS-EMAP-47** (FDS-EMAP-06.1, 06.2, 06.3) `Euromap77Profile` shall list MessageConditionType, HelpOffNormalAlarmType, and MonitoredParameterAlarmType in `CompanionProfile.EventTypes`.
- ~~**SDS-EMAP-48**~~ Moved to SDS-CMP-60 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-49**~~ Moved to SDS-CMP-61 (owner decision 2026-12-21, generic companion interfaces).
- **SDS-EMAP-50** (FDS-EMAP-05.5, 05.6, FDS-CMP-05.21) `Euromap77Profile` shall list CycleParametersEventType in `CompanionProfile.FieldBaseTypes`, so each field of a machine-specific subtype goes into the record's fields (SDS-CMP-233) as a member named by its BrowseName (see CMP Q-09).
- **SDS-EMAP-51** (FDS-EMAP-05.6) When repeated discovery returns new `EventFieldInfo` entries, `CompanionSession` shall append them (SDS-CMP-235) and update the filter of each Interface event item with `EventFilterFactory.Create`.
- **SDS-EMAP-52** (FDS-EMAP-06.4, FDS-CMP-05.21) `Euromap77Profile` shall list the classification field of MessageConditionType in `CompanionProfile.EventFields`, which goes into the record's fields as `{ "value", "name" }` by SDS-CMP-237.
- **SDS-EMAP-53** (FDS-EMAP-06.5, FDS-CMP-05.21) `Euromap77Profile` shall list the help text field of HelpOffNormalAlarmType in `CompanionProfile.EventFields`, which goes into the record's fields as a JSON string by SDS-CMP-237.
- **SDS-EMAP-54** (FDS-EMAP-06.6, FDS-CMP-05.21) `Euromap77Profile` shall list the status and input node fields of MonitoredParameterAlarmType in `CompanionProfile.EventFields`, each going into the record's fields by SDS-CMP-237.
- **SDS-EMAP-155** (FDS-EMAP-06.4, 06.5, 06.6) The JSON member of each field of SDS-EMAP-52 to 54 shall be the BrowseName of the field.
- **SDS-EMAP-156** (FDS-EMAP-06.4, 06.5, 06.6) `EuromapIds` [PROPOSED] shall hold the BrowseNames and types of the fields of SDS-EMAP-52 to 54 as the OPC 40083 NodeSet defines them.
- ~~**SDS-EMAP-55**~~ Moved to SDS-CMP-62 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-56**~~ Moved to SDS-CMP-63 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-57**~~ Moved to SDS-CMP-64 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-58**~~ Moved to SDS-CMP-65 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-111**~~ Moved to SDS-CMP-66 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-59**~~ Moved to SDS-CMP-67 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-60**~~ Moved to SDS-CMP-68 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-61**~~ Moved to SDS-CMP-69 (owner decision 2026-12-21, generic companion interfaces).

### Method calls [phase 3]

- ~~**SDS-EMAP-62**~~ Moved to SDS-CMP-70 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-63**~~ Moved to SDS-CMP-71 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-64**~~ Moved to SDS-CMP-72 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-65**~~ Moved to SDS-CMP-73 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-66**~~ Moved to SDS-CMP-74 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-67**~~ Moved to SDS-CMP-75 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-68**~~ Moved to SDS-CMP-76 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-69**~~ Moved to SDS-CMP-77 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-70**~~ Moved to SDS-CMP-78 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-71**~~ Moved to SDS-CMP-79 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-72**~~ Moved to SDS-CMP-80 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-73**~~ Moved to SDS-CMP-81 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-74**~~ Moved to SDS-CMP-82 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-75**~~ Struck: split by phase, owner decision 2026-12-16, now SDS-EMAP-99 and 100.
- ~~**SDS-EMAP-99**~~ Moved to SDS-CMP-83 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-113**~~ Moved to SDS-CMP-84 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-114**~~ Moved to SDS-CMP-85 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-115**~~ Moved to SDS-CMP-86 (owner decision 2026-12-21, generic companion interfaces).

### File transfer [on hold]

- ~~**SDS-EMAP-76**~~ Moved to SDS-CMP-87 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-77**~~ Moved to SDS-CMP-88 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-78**~~ Moved to SDS-CMP-89 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-79**~~ Moved to SDS-CMP-90 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-80**~~ Moved to SDS-CMP-91 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-81**~~ Moved to SDS-CMP-92 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-82**~~ Moved to SDS-CMP-93 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-83**~~ Moved to SDS-CMP-94 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-84**~~ Moved to SDS-CMP-95 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-85**~~ Moved to SDS-CMP-96 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-86**~~ Moved to SDS-CMP-97 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-87**~~ Moved to SDS-CMP-98 (owner decision 2026-12-21, generic companion interfaces).

### Facet-dependent behaviour

- ~~**SDS-EMAP-88**~~ Moved to SDS-CMP-99 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-89**~~ Moved to SDS-CMP-99 and SDS-CMP-100 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-90**~~ Moved to SDS-CMP-101 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-91**~~ Moved to SDS-CMP-101 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-92**~~ Moved to SDS-CMP-102 (owner decision 2026-12-21, generic companion interfaces).

### MES watchdog [on hold]

- ~~**SDS-EMAP-93**~~ Struck: cited removed FDS-EMAP-12.2, replaced by SDS-EMAP-116.
- ~~**SDS-EMAP-94**~~ Struck: cited removed FDS-EMAP-12.3 and read the time from the IMM interface, replaced by SDS-EMAP-117.
- ~~**SDS-EMAP-116**~~ Moved to SDS-CMP-103 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-117**~~ Moved to SDS-CMP-104 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-95**~~ Moved to SDS-CMP-105 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-96**~~ Moved to SDS-CMP-106 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-97**~~ Moved to SDS-CMP-107 (owner decision 2026-12-21, generic companion interfaces).
- ~~**SDS-EMAP-118**~~ Moved to SDS-CMP-108 (owner decision 2026-12-21, generic companion interfaces).

### Wire contract

- ~~**SDS-EMAP-98**~~ Struck: split by phase, owner decision 2026-12-16, now SDS-EMAP-101 to 104.
- **SDS-EMAP-100** (FDS-CMP-10.5) `MethodCallRejectReason` shall also hold `FacetMissing` 1.
- ~~**SDS-EMAP-101**~~ Moved to SDS-CMP-120 (owner decision 2026-12-21, architecture review A1).
- ~~**SDS-EMAP-32**~~ Moved to SDS-CMP-121, 122 and 124 (owner decision 2026-12-21, architecture review A1).
- ~~**SDS-EMAP-153**~~ Struck: facets are URIs on the wire, no facet booleans (owner decision 2026-12-21, architecture review A1).
- ~~**SDS-EMAP-125**~~ Moved to SDS-CMP-123 (owner decision 2026-12-21, architecture review A1).
- ~~**SDS-EMAP-102**~~ Replaced by SDS-CMP-190 (owner decision 2026-12-22, ADR-0004).
- **SDS-EMAP-103** (FDS-CMP-07.9) [phase 3] `Messaging/MessageContracts.cs` shall hold the queue `scada.device.{Device:Id}.call` and the records `MethodCallRequest` and `MethodCallResponse`, serialised with `MessageSerializer.Options` (see Q-10).
- **SDS-EMAP-104** (FDS-CMP-08.1) [on hold] `Messaging/MessageContracts.cs` shall hold the queue `scada.device.{Device:Id}.file` and the records `FileTransferRequest` and `FileTransferResponse`, serialised with `MessageSerializer.Options` (see Q-10).

## Notes

Bodies [PROPOSED], camelCase, enums as integers (ADR-0002):

```json
// EventMessage:         { "deviceId", "immName", "eventType", "eventId", "time", "severity", "message", "fields": { "<browse path>": <json> } }
// MethodCallRequest:    { "objectPath", "method", "arguments": [ <json> ] }
// MethodCallResponse:   { "result", "statusCode", "reason", "outputs": [ <json> ] }
// FileTransferRequest:  { "direction", "immName", "dataset", "content" }
// FileTransferResponse: { "result", "statusCode", "reason", "content" }
```

The `DiscoveryResultMessage` body is generic and designed in SDS-CMP-120 to 124. Only the browse path prefix `imm=` keeps its EUROMAP 77 name.

## Out of scope

- Everything listed under Out of scope in the FDS.
- The generic items of Out of scope in [companion-interfaces.sds.md](companion-interfaces.sds.md).

## Open questions

- ~~**Q-01**~~ Resolved in 0.1.1: checked 2026-12-16 by the main session against OPC 40077 v1.01 and OPC 40083 v1.03 NodeSet files and the SDK 2.0.3 XML docs. All method names, event types (Logbook subtypes, CycleParameters, six request event types), condition types, StandstillReasonType, JobListElementType, CyclicJobListElementType, SupportedLogbookEvents, and GenerateFileForRead/Write with CloseAndCommit exist as named. `RequestJobList` and `RequestCyclicJobList` are event types only, not methods. `ConditionRefresh`, `FileTransferClientFactory.CreateTemporaryFileTransfer`, and `SecurityPolicies.Basic256` exist in the SDK. Package `OPCFoundation.NetStandard.Opc.Ua.Client.ComplexTypes` is not in the local NuGet cache yet. Mismatch: no variable holds the watchdog time, see Q-13.
- ~~**Q-02**~~ Resolved in 0.4.0: browse path syntax is FDS-EMAP-02.6 and 02.7, designed in SDS-EMAP-108 and 109.
- ~~**Q-03**~~ Resolved in 0.4.0: containers are the objects Moulds, InjectionUnits, PowerUnits, and TemperatureZones (FDS Term). TemperatureZones removed in 0.6.0 per FDS 0.12.0.
- ~~**Q-04**~~ Resolved in 0.4.0: OptionSet `{ "value", "names" }`, MultiState `{ "value", "name" }`, units and range in the discovery result only (FDS-EMAP-04.5, 04.6, 04.9).
- ~~**Q-05**~~ Resolved in 0.5.0: FDS-EMAP-07.13, 07.14, designed in SDS-EMAP-113 to 115.
- ~~**Q-06**~~ Resolved in 0.5.0: FDS-EMAP-12.5, 12.7, 12.8, designed in SDS-EMAP-116, 97, 118.
- ~~**Q-07**~~ Moved to Q-01 of companion-interfaces.sds.md (owner decision 2026-12-21, generic companion interfaces).
- ~~**Q-08**~~ Resolved in 0.4.0: transient and dropped while the broker is unavailable (FDS-EMAP-03.11, 05.15), designed in SDS-EMAP-110 and 111.
- ~~**Q-09**~~ Resolved 2026-12-20: 100 MB is 104857600 bytes, applies when file transfer resumes (on hold).
- **Q-10** @ivu — ADR-0002 needs an amendment for: exchange `scada.device-discovery` with `DiscoveryResultMessage` (accepted as amendment 10 on 2026-12-20), exchange `scada.device-events` with `EventMessage`, queues `scada.device.{deviceId}.call` and `.file`, and the four request and reply bodies. Default: one amendment each before implementation. Owner decision 2026-12-20: one amendment each, before its implementation. The `.file` queue part is on hold with file transfer.
- ~~**Q-11**~~ Resolved in 0.1.1: `SecurityPolicies.Basic256` exists in SDK 2.0.3 (see Q-01).
- ~~**Q-12**~~ Resolved 2026-12-20: keep 65536 bytes, applies when file transfer resumes (on hold).
- ~~**Q-13**~~ Resolved in 0.5.0: FDS-EMAP-12.6 uses the time of the last Good SetWatchDogTime call, designed in SDS-EMAP-117.
- ~~**Q-14**~~ Resolved 2026-12-22 (owner): both namespaces, FDS-EMAP-03.19 reworded.

## Changelog

- 0.16.0 2026-12-23 @ivu — Owner decisions 2026-12-23: facets built (44, 45, 100, 145, 148, tags dropped), watchdog on hold (150, 151), events built (46, 51), event fields reworded (50, 52 to 54), new 155. Line rules: 155 split into 155 and 156.
- 0.15.2 2026-12-22 @ivu — Aligned with the build: `[PROPOSED]` dropped on 154.
- 0.15.0 2026-12-22 @ivu — Owner decision 2026-12-22: new 154 (Variable list of the profile, FDS-EMAP-03.19), Q-14.
- 0.14.0 2026-12-21 @ivu — Owner decision, phase 2 minimum: 46, 50 … 54 deferred, 147 and 47 lose the phase 2 tag, 126 stays struck (its successor SDS-CMP-39 is deferred).
- 0.13.0 2026-12-21 @ivu — Owner decisions, architecture review: discovery wire lines 101, 32, 125 moved to SDS-CMP-120 … 124, 153 struck, 145 lists facet URIs (146 replaced), Terms drop [PROPOSED] on built items.
- 0.12.0 2026-12-21 @ivu — Owner decision: generic companion interfaces. Generic lines moved to SDS-CMP in companion-interfaces.sds.md and struck, new 139 … 153 for `Euromap77Profile` and the facet wire mapping, 09, 123, 44 … 47, 50 … 54 reworded, wire group re-cited to FDS-CMP, Q-07 moved.
- 0.11.0 2026-12-21 @ivu — Owner decision: OpcUaConnection split, node reading moves to `NodeReader` (new 138, 18 reworded).
- 0.10.0 2026-12-21 @ivu — Tester findings, owner decisions: writes resolve browse paths (new 137), 18 names `OpcUaConnection.ResolveBrowsePathAsync`.
- 0.9.0 2026-12-21 @ivu — Owner decisions: 33 struck (new 135, types loaded by the connection), 40 struck (new 136, every analog type).
- 0.8.0 2026-12-20 @ivu — Value kinds per owner decisions: 35, 38, 39 reworded, 36 and 37 struck (new 128 to 132), new 133 OptionSet data types, new 134 read failure, 127 once per item, Terms ValueKind.
- 0.7.0 2026-12-20 @ivu — For FDS 0.13.0: 28 reworded (phase 1 filter, container or child), new 126 phase 2 item replaces 28's, new 127 for FDS-EMAP-03.14.
- 0.6.0 2026-12-20 @ivu — For FDS 0.12.0: 23 struck (new 119), 24 reworded (new 120, 121), 25 struck (new 122, 123), new 124 failed discovery, new 125 analog item records. 29 names the three containers of FDS 0.12.0.
- 0.5.0 2026-12-20 @ivu — For FDS 0.11.0: Q-05, Q-06, Q-13 resolved (new 113 to 118, 97 re-cited, 93 and 94 struck), file transfer on hold, Q-09 and Q-12 resolved, Q-07 and Q-10 notes, 05 to 08 and 104 tagged [on hold], 116 on a Good call only.
- 0.4.1 2026-12-20 @ivu — Owner decisions: ADR-0002 amendment 10 accepted (31, 32, 101, Q-10 discovery part), IMM interface matched by name (18, new 112), ImmInfo without subtype names, 108 states where an element with a namespace URI ends.
- 0.4.0 2026-12-20 @ivu — For FDS 0.10.0: Q-02, Q-03, Q-04, Q-08 resolved (18, 28, 29, 36, 37, 40, 58, new 108 to 111), 32 per ADR-0002 amendment 10, validation 106, 107.
- 0.3.1 2026-12-17 @ivu — Refactoring R2: write path resolves addresses like monitoring (105), SDS-EMAP-15 names `NodeId.Null`, no behaviour change.
- 0.3.0 2026-12-16 @ivu — Phases per owner decision: 04, 05 tagged, 75 and 98 split into 99 to 104, no other design change.
- 0.2.0 2026-12-16 @ivu — Phase tags (four phases, phase 4 optional) added to group headings and to lines of later phases, no design change.
- 0.1.1 2026-12-16 @ivu — NodeSet and SDK check by the main session: Q-01 and Q-11 resolved, Q-13 added (no watchdog time variable).
- 0.1.0 2026-12-16 @ivu — Initial draft: SDS-EMAP-01 … 98 for FDS 0.6.0, Q-01 … Q-12.
- 0.15.1 2026-12-22 @ivu — Q-14 resolved by the owner.
- 0.15.3 2026-12-22 @ivu — Owner decision (ADR-0004): 102 struck, replaced by SDS-CMP-190.
