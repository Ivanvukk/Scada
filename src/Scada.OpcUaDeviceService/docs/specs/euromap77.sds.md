---
title: EUROMAP 77 machine connection
level: SDS
area: EMAP
project: Scada.OpcUaDeviceService
parents: [euromap77.fds.md]
status: Draft
owner: "@ivu"
version: 0.10.0
last_updated: 2026-12-21
---

# EUROMAP 77 machine connection — Software Design

FDS 0.13.0 ([euromap77.fds.md](euromap77.fds.md)) is implemented by a [PROPOSED] sub-namespace `Scada.OpcUaDeviceService.OpcUa.Euromap` and additions to `Messaging`, on the OPC Foundation client SDK 2.0.3 and the wire contract of [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md). It extends [opc-ua-device.sds.md](opc-ua-device.sds.md).

## Terms

Terms of [euromap77.fds.md](euromap77.fds.md) and [opc-ua-device.sds.md](opc-ua-device.sds.md) apply.

- **EuromapSession** [PROPOSED]**:** the object that `OpcUaConnection.ConnectAsync` creates per session when the interface profile is EUROMAP 77. It owns `ImmDiscovery`, the event items, and the `MesWatchdog` instances. It ends with the session.
- **ImmInfo** [PROPOSED]**:** the record of one IMM interface found by discovery, with its `NodeId`, name, MachineInformation, and placeholder instances.
- **FacetSet** [PROPOSED]**:** the flags Basic, Jobs, and ProductionDatasetManagement that `ImmDiscovery` reads from ServerProfileArray.
- **EuromapIds** [PROPOSED]**:** the constants class holding the NodeIds, BrowseNames, and facet strings of the three companion namespaces, taken from the official NodeSet files (see Q-01).
- **ValueKind** [PROPOSED]**:** the per-tag record of which converter (`ValueKindType`) and which names a tag uses, read once per tag by `AddTagAsync`.
- **ValueKindType** [PROPOSED]**:** the enum of the converter kinds in `Processing/ValueKind.cs`.
- **Call cutoff** [PROPOSED]**:** 4500 ms after the receipt of a method call request, as the write cutoff of SDS-OPC-117.

## Design

### Settings and profile gate [phase 1]

- **SDS-EMAP-01** (FDS-EMAP-11.1, 11.2) `OpcUaSettings.InterfaceProfile` [PROPOSED] shall be an `InterfaceProfile` enum with `None` and `Euromap77`, initialised to `None`, read from the device settings JSON.
- **SDS-EMAP-106** (FDS-OPC-02.2, FDS-EMAP-11.1) `OpcUaSettings.Validate` shall add an error when `InterfaceProfile` is not a defined `InterfaceProfile` value.
- **SDS-EMAP-02** (FDS-EMAP-11.3) `OpcUaConnection.ConnectAsync` shall create the `EuromapSession` of its session only when `InterfaceProfile` is `Euromap77`.
- **SDS-EMAP-03** (FDS-EMAP-11.4, 11.5) `EuromapSession` shall be the only starter of `ImmDiscovery` and of the event monitored items, so a device with profile `None` runs neither.
- **SDS-EMAP-04** (FDS-EMAP-11.6) [phase 3] `OpcUaDeviceWorker` shall declare and start `MethodCallConsumer` [PROPOSED] only while `InterfaceProfile` is `Euromap77`.
- **SDS-EMAP-05** (FDS-EMAP-11.7) [on hold] `OpcUaDeviceWorker` shall declare and start `FileTransferConsumer` [PROPOSED] only while `InterfaceProfile` is `Euromap77`.
- **SDS-EMAP-06** (FDS-EMAP-08.14) [on hold] `OpcUaSettings.FileTransferEnabled` [PROPOSED] shall be a `bool` initialised to false.
- **SDS-EMAP-07** (FDS-EMAP-08.12) [on hold] While `FileTransferEnabled` is true, `FileTransferHandler` [PROPOSED] shall start the transfer of each valid file transfer request.
- **SDS-EMAP-08** (FDS-EMAP-08.13) [on hold] While `FileTransferEnabled` is false, `FileTransferHandler` shall reply `Rejected` with reason `FileTransferOff` and make no call on the server.

### Security policy [phase 1]

- **SDS-EMAP-09** (FDS-EMAP-09.1, 09.4) `OpcUaSettings.SecurityPolicy` [PROPOSED] shall be a nullable `OpcUaSecurityPolicy` [PROPOSED] enum with the value `Basic256`, where null keeps the null policy of SDS-OPC-37.
- **SDS-EMAP-107** (FDS-OPC-02.2, FDS-EMAP-09.1) `OpcUaSettings.Validate` shall add an error when a non-null `SecurityPolicy` is not a defined `OpcUaSecurityPolicy` value.
- **SDS-EMAP-10** (FDS-EMAP-09.1) `ConnectAsync` shall pass `SecurityPolicies.Basic256` to `ManagedSessionBuilder.UseEndpoint` when `SecurityPolicy` is `Basic256` (see Q-11).
- **SDS-EMAP-11** (FDS-EMAP-09.2) `OpcUaMapper.ToMessageSecurityMode` shall keep mapping `Sign` to `MessageSecurityMode.Sign`, so the SDK signs each message of a Basic256 channel.
- **SDS-EMAP-12** (FDS-EMAP-09.5) `OpcUaLog.Basic256Set` [PROPOSED] shall log a Warning with `{DeviceName}` at each attempt start while `SecurityPolicy` is `Basic256`, called from `LogInsecureSettings`.

### Tag addressing [phase 1]

- **SDS-EMAP-13** (FDS-EMAP-01.1) `TagAddressResolver` [PROPOSED] shall parse a `Tag.Address` that starts with `nsu=` using `ExpandedNodeId.Parse`.
- **SDS-EMAP-14** (FDS-EMAP-01.2) `AddTagAsync` shall convert each parsed address to a `NodeId` with `ExpandedNodeId.ToNodeId` over the namespace table of the current session, in every `ConnectAsync`.
- **SDS-EMAP-105** (FDS-EMAP-01.1, 01.2) `OpcUaConnection.WriteAsync` shall resolve the tag address with `TagAddressResolver.Resolve` over the namespace table of the current session, as `AddTagAsync` does (see SDS-OPC-352).
- **SDS-EMAP-137** (FDS-EMAP-02.1, 02.3) `OpcUaConnection.WriteAsync` shall resolve a browse path address with `ResolveBrowsePathAsync` of SDS-EMAP-18, as `AddTagAsync` does.
- **SDS-EMAP-15** (FDS-EMAP-01.3) If `ExpandedNodeId.ToNodeId` returns `NodeId.Null`, then `AddTagAsync` shall send the tag to the tag-error path of SDS-OPC-74.
- **SDS-EMAP-16** (FDS-EMAP-01.4) If the namespace URI is missing, then `OpcUaLog.NamespaceUriMissing` [PROPOSED] shall log an Error with `{TagName}`, `{TagId}`, and `{Address}`.
- **SDS-EMAP-17** (FDS-EMAP-01.5, 02.5) After the tag-error path, `AddTagAsync` shall return without throwing, as SDS-OPC-73, so the other active tags are added.
- **SDS-EMAP-18** (FDS-EMAP-02.1) `OpcUaConnection.ResolveBrowsePathAsync` shall resolve a browse path address with `ISession.TranslateBrowsePathsToNodeIdsAsync`, starting at the IMM interface found by SDS-EMAP-112.
- **SDS-EMAP-112** (FDS-EMAP-02.1, 02.3) `AddTagAsync` shall take as IMM interface the one child of the DeviceSet object whose `BrowseName.Name` equals the IMM name, ignoring its namespace.
- **SDS-EMAP-108** (FDS-EMAP-02.6) `TagAddressResolver` shall parse a browse path address of the syntax `imm=<IMM name>/<namespace URI>#<BrowseName>/…` into elements, where an element starting with a URI scheme ends at the first `/` after its `#`.
- **SDS-EMAP-109** (FDS-EMAP-02.7) `TagAddressResolver` shall give a plain-name element of a browse path the namespace of the previous element.
- **SDS-EMAP-19** (FDS-EMAP-02.2) `AddTagAsync` shall resolve the browse path in every `ConnectAsync` and keep no `NodeId` of a browse path address across sessions.
- **SDS-EMAP-20** (FDS-EMAP-02.3) If a `BrowsePathResult` is Bad or has a `Targets` count other than 1, then `AddTagAsync` shall send the tag to the tag-error path of SDS-OPC-74.
- **SDS-EMAP-21** (FDS-EMAP-02.4) If a browse path does not resolve, then `OpcUaLog.BrowsePathNotResolved` [PROPOSED] shall log an Error with `{TagName}`, `{TagId}`, and `{Address}`.

### Discovery [phase 1]

- **SDS-EMAP-22** (FDS-EMAP-03.1) `ImmDiscovery.DiscoverAsync` [PROPOSED] shall browse the hierarchical children of the DeviceSet object with `ISession.BrowseAsync` on each established session.
- ~~**SDS-EMAP-23**~~ Struck: synchronous `ITypeTable.IsTypeOf` replaced by SDS-EMAP-119, owner decision 2026-12-20.
- **SDS-EMAP-119** (FDS-EMAP-03.2) `ImmDiscovery` shall test the type definition of each child with `IAsyncTypeTable.IsTypeOfAsync` of `session.NodeCache.TypeTree` against `EuromapIds.ImmMesInterfaceType`, so a subtype qualifies.
- **SDS-EMAP-24** (FDS-EMAP-03.3) `ImmDiscovery` shall translate the 16 properties that IMM_MES_InterfaceType declares under MachineInformation with `TranslateBrowsePathsToNodeIdsAsync` and read them with `ReadAsync` into `ImmInfo`.
- **SDS-EMAP-120** (FDS-EMAP-03.3) `ImmDiscovery` shall include a MachineInformation property in `ImmInfo` only when its browse path resolves and its read is Good, and otherwise leave it out.
- **SDS-EMAP-121** (FDS-EMAP-03.3) `ImmDiscovery` shall map a property value by built-in type: Boolean to boolean, integer types to Int64, Float and Double to number, array or structure to JSON, every other type to string.
- ~~**SDS-EMAP-25**~~ Struck: FDS-EMAP-03.4 removed in FDS 0.12.0, replaced by SDS-EMAP-122 and 123.
- **SDS-EMAP-122** (FDS-EMAP-03.12) `ImmDiscovery` shall list the moulds, injection units, and power units as the children of the Moulds, InjectionUnits, and PowerUnits containers whose type definition is a subtype of the placeholder types of `EuromapIds`.
- **SDS-EMAP-123** (FDS-EMAP-03.13) `ImmDiscovery` shall list the children of the TemperatureZones object of each present injection unit and mould whose type definition is a subtype of the temperature zone type, named `<unit BrowseName>/<zone BrowseName>`.
- **SDS-EMAP-26** (FDS-EMAP-03.5) `ImmDiscovery` shall read the IsPresent value of each mould and injection unit and drop the instance when it is false.
- **SDS-EMAP-27** (FDS-EMAP-03.6) `ImmDiscovery` shall read `VariableIds.Server_ServerCapabilities_ServerProfileArray` and set the `FacetSet` flags from the facet strings in `EuromapIds`.
- **SDS-EMAP-28** (FDS-EMAP-03.7) `EuromapSession` shall call `ImmDiscovery.DiscoverAsync` again for an IMM interface when its GeneralModelChangeEventType event item names a container of the latest discovery or one of its children.
- **SDS-EMAP-29** (FDS-EMAP-03.8) `EuromapSession` shall add one data change monitored item per container (Moulds, InjectionUnits, PowerUnits) on the `Value` attribute of its NodeVersion property and repeat discovery on each change after the first notification.
- **SDS-EMAP-30** (FDS-EMAP-03.7, 03.8) `EuromapSession` shall run the discoveries of one IMM interface one after the other with one `SemaphoreSlim` per IMM interface.
- **SDS-EMAP-126** (FDS-EMAP-03.7) When `EuromapSession` builds the phase 2 event item of SDS-EMAP-42 and 46 for an IMM interface, it shall replace the model change event item of SDS-EMAP-28 for that interface.
- **SDS-EMAP-127** (FDS-EMAP-03.14) If `TryAddMonitoredItem` returns false or the server rejects the model change item or a NodeVersion item, then `OpcUaLog.ModelWatchRejected` [PROPOSED] shall log an Error with `{DeviceName}` once per rejected item per session.
- **SDS-EMAP-31** (FDS-EMAP-03.10) After each completed `DiscoverAsync`, `DiscoveryResultPublisher` [PROPOSED] shall publish a `DiscoveryResultMessage` to topic exchange `scada.device-discovery` (ADR-0002 amendment 10) with routing key `device.{deviceId}`.
- **SDS-EMAP-32** (FDS-EMAP-03.10) `DiscoveryResultMessage` shall carry `deviceId`, `timestamp`, `facets` as three booleans, `immInterfaces` with name, `machineInformation`, and the four placeholder lists, and `analogItems`.
- **SDS-EMAP-124** (FDS-EMAP-03.10) If `DiscoverAsync` fails, then `EuromapSession` shall log the failure at severity Error as SDS-OPC-141 does and publish no `DiscoveryResultMessage`.
- **SDS-EMAP-110** (FDS-EMAP-03.11) [phase 1] `DiscoveryResultPublisher` shall publish with delivery mode 1 and drop the message while the broker connection is down, as the tag value publisher does.

### Value kinds [phase 1]

- ~~**SDS-EMAP-33** (FDS-EMAP-04.13) `EuromapSession` shall load the custom types of each session with `ComplexTypeSystem.LoadAsync` [PROPOSED], which takes the DataTypeDefinition attribute where present and the data type dictionary otherwise (see Q-01).~~ Struck in 0.9.0: the connection already loads the types for every profile, replaced by SDS-EMAP-135.
- **SDS-EMAP-135** (FDS-EMAP-04.13) The custom types of each session shall be loaded once by `OpcUaConnection.ConnectAsync` as SDS-OPC-321 states, with no second load by `EuromapSession`.
- **SDS-EMAP-34** (FDS-EMAP-04.4) `EnumerationConverter` [PROPOSED] shall take the name of an Enumeration value from the `EnumDefinition` of its data type.
- **SDS-EMAP-35** (FDS-EMAP-04.12) `EnumerationConverter` shall publish the value as the JSON object `{ "value": <int>, "name": "<text>" }` in `TagValueChanged.value`, with `"name": null` where no name is defined.
- ~~**SDS-EMAP-36**~~ Struck: the converter no longer reads the property, replaced by SDS-EMAP-128 to 130, owner decision 2026-12-20.
- ~~**SDS-EMAP-37**~~ Struck: the converter no longer reads the property, replaced by SDS-EMAP-131 and 132, owner decision 2026-12-20.
- **SDS-EMAP-128** (FDS-EMAP-04.5) `AddTagAsync` shall read the OptionSetValues property of the variable once per tag with `ReadValueKindAsync` and keep the names in the tag's `ValueKind`.
- **SDS-EMAP-129** (FDS-EMAP-04.5) `OptionSetConverter.TryConvert` [PROPOSED] shall return `{ "value", "names" }` with the names of the set bits from `ValueKind.Names`, leaving out set bits without a name.
- **SDS-EMAP-130** (FDS-EMAP-04.5) `OptionSetConverter.TryConvert` shall fail the conversion, giving quality Bad, for a signed, non-integer, or OptionSet-structure value.
- **SDS-EMAP-131** (FDS-EMAP-04.6) `AddTagAsync` shall read the EnumValues property of the variable once per tag with `ReadValueKindAsync` and keep the names in the tag's `ValueKind`.
- **SDS-EMAP-132** (FDS-EMAP-04.6, 04.12) `MultiStateConverter.TryConvert` [PROPOSED] shall return `{ "value", "name" }` from `ValueKind.Names`, with `"name": null` where no name is defined.
- **SDS-EMAP-38** (FDS-EMAP-04.7) The converter of a Duration data type shall publish the `double` as a JSON number in milliseconds without unit conversion, and the configured range scaling applies as for any number.
- **SDS-EMAP-39** (FDS-EMAP-04.8) For the data types Image, ImageBMP, ImageGIF, ImageJPG, and ImagePNG, matched by exact NodeId, the converter shall publish the `ByteString` as a Base64 JSON string.
- **SDS-EMAP-133** (FDS-EMAP-04.5) A variable whose data type has an `EnumDefinition` with `IsOptionSet` true shall also go through `OptionSetConverter` [PROPOSED], with the names of that definition.
- ~~**SDS-EMAP-40** (FDS-EMAP-04.9) `AddTagAsync` shall read the EngineeringUnits and EURange properties of an AnalogItemType variable with `TranslateBrowsePathsToNodeIdsAsync` and `ReadAsync` and hand them to `DiscoveryResultPublisher` for the `analogItems` field of `DiscoveryResultMessage`.~~ Struck in 0.9.0: owner decision, every analog type counts, replaced by SDS-EMAP-136.
- **SDS-EMAP-136** (FDS-EMAP-04.9) `AddTagAsync` shall read EngineeringUnits and EURange of a variable whose type is `BaseAnalogType` or a subtype in `session.NodeCache.TypeTree`, and hand the present ones to `DiscoveryResultPublisher` for `analogItems`.
- **SDS-EMAP-41** (FDS-EMAP-04.4, 04.5, 04.6, 04.7, 04.8) `TagValueConverter` shall choose the converter from the DataType and VariableType that `AddTagAsync` reads, as SDS-OPC-114.
- **SDS-EMAP-134** (FDS-EMAP-04.4, 04.5, 04.6) If `ReadValueKindAsync` fails for a tag, then `AddTagAsync` shall log at Error as SDS-OPC-141 states, keep the data type conversion, and not fail the connection attempt.

### Events [phase 2]

- **SDS-EMAP-42** (FDS-EMAP-05.1) `EuromapSession` shall add one monitored item per IMM interface on the EventNotifier attribute, with an `EventFilter`, to the `ISubscription` of SDS-OPC-66.
- **SDS-EMAP-43** (FDS-EMAP-05.10) `EventFilterFactory` [PROPOSED] shall add `FilterOperator.OfType` elements for LogbookEventType and CycleParametersEventType, combined with `FilterOperator.Or`.
- **SDS-EMAP-44** (FDS-EMAP-05.11) [phase 4, optional] `EventFilterFactory` shall add `OfType` elements for RequestProductionDatasetListEventType, RequestProductionDatasetReadEventType, and RequestProductionDatasetWriteEventType.
- **SDS-EMAP-45** (FDS-EMAP-05.12) [phase 4, optional] `EventFilterFactory` shall add `OfType` elements for RequestJobListEventType, RequestCyclicJobListEventType, and RequestCyclicJobWriteEventType.
- **SDS-EMAP-46** (FDS-EMAP-05.13) `EventFilterFactory` shall add an `OfType` element for GeneralModelChangeEventType.
- **SDS-EMAP-47** (FDS-EMAP-06.1, 06.2, 06.3) `EventFilterFactory` shall add `OfType` elements for MessageConditionType, HelpOffNormalAlarmType, and MonitoredParameterAlarmType.
- **SDS-EMAP-48** (FDS-EMAP-05.7) `EventFilterFactory` shall add a `SimpleAttributeOperand` select clause for each of EventId, EventType, Time, Severity, Message, and SourceName of BaseEventType.
- **SDS-EMAP-49** (FDS-EMAP-05.3) `EventFilterFactory` shall add select clauses for the fields of LogbookEventType and of each logbook subtype found by discovery (see Q-01).
- **SDS-EMAP-50** (FDS-EMAP-05.5, 05.6) `EventFilterFactory` shall add one select clause per field of each machine-specific CycleParametersEventType subtype, with the subtype as `TypeDefinitionId` and the field as `BrowsePath`.
- **SDS-EMAP-51** (FDS-EMAP-05.6) When repeated discovery finds a new cycle parameters subtype, `EuromapSession` shall modify the filter of the IMM interface item with `EventFilterFactory`.
- **SDS-EMAP-52** (FDS-EMAP-06.4) `EventFilterFactory` shall select the classification of MessageConditionType, converted by `EnumerationConverter` as SDS-EMAP-35 states.
- **SDS-EMAP-53** (FDS-EMAP-06.5) `EventFilterFactory` shall select the help text field of HelpOffNormalAlarmType.
- **SDS-EMAP-54** (FDS-EMAP-06.6) `EventFilterFactory` shall select the status and the input node fields of MonitoredParameterAlarmType.
- **SDS-EMAP-55** (FDS-EMAP-06.7) `EventFilterFactory` shall select the `NodeId` attribute of the condition instance, so a condition refresh and later updates name the same Condition.
- **SDS-EMAP-56** (FDS-EMAP-05.3, 05.4, 05.14, 06.8) `OnEventDataNotificationAsync` shall map each event of a requested type to one `EventMessage` [PROPOSED] and ignore every other event type, such as RefreshStartEventType.
- **SDS-EMAP-57** (FDS-EMAP-05.7) `EventMessage` shall carry `eventType`, `time`, and `severity`, plus `deviceId`, `immName`, `eventId`, `message`, and `fields` as in the Notes.
- **SDS-EMAP-58** (FDS-EMAP-05.3, 05.4, 05.14, 06.8) `EventMessagePublisher` [PROPOSED] shall publish each `EventMessage` to topic exchange `scada.device-events` [PROPOSED] with routing key `event.{deviceId}`.
- **SDS-EMAP-111** (FDS-EMAP-05.15) [phase 2] `EventMessagePublisher` shall publish with delivery mode 1 and drop the message while the broker connection is down, as the tag value publisher does.
- **SDS-EMAP-59** (FDS-EMAP-05.8) `EuromapSession` shall add the event items again in each `ConnectAsync` on the new session and keep none across sessions.
- **SDS-EMAP-60** (FDS-EMAP-05.9) When `OnSubscriptionStateChangedAsync` finds an event item that is not `Created`, `OpcUaLog.EventItemRejected` [PROPOSED] shall log an Error with `{DeviceName}`, the IMM name, and `{StatusCode}`.
- **SDS-EMAP-61** (FDS-EMAP-06.7) After the event items of a session are `Created`, `EuromapSession` shall call method ConditionRefresh of ConditionType with the `SubscriptionId` through `ISession.CallAsync`.

### Method calls [phase 3]

- **SDS-EMAP-62** (FDS-EMAP-07.10) `MethodCallConsumer` shall consume `MethodCallRequest` [PROPOSED] from queue `scada.device.{Device:Id}.call` [PROPOSED], declared non-durable, and reply to `ReplyTo` with the request's `CorrelationId`.
- **SDS-EMAP-63** (FDS-EMAP-07.11) `MethodCallConsumer` shall acknowledge each request on receipt and never requeue it, as SDS-OPC-121.
- **SDS-EMAP-64** (FDS-EMAP-07.1) `MethodCallHandler` [PROPOSED] shall make the Method call with `ISession.CallAsync` and one `CallMethodRequest`, whose method and object come from the browse path resolution of SDS-EMAP-18.
- **SDS-EMAP-65** (FDS-EMAP-07.12) [phase 4, optional] `MethodCallRequest` shall name the target object by browse path under the IMM interface and the method by BrowseName, with no list of allowed methods in `MethodCallHandler`.
- **SDS-EMAP-66** (FDS-EMAP-07.2) `ArgumentConverter` [PROPOSED] shall read the InputArguments property of the method and convert each JSON argument to a `Variant` by `Argument.DataType` and `ValueRank`.
- **SDS-EMAP-67** (FDS-EMAP-07.2) `ArgumentConverter` shall accept as input the JSON shapes that SDS-EMAP-35 to 39 publish.
- **SDS-EMAP-68** (FDS-EMAP-07.8) `ArgumentConverter` shall build a Structure value as an `ExtensionObject` of the `IEncodeable` type that `ComplexTypeSystem` registered for the argument data type.
- **SDS-EMAP-69** (FDS-EMAP-07.3) `MethodCallHandler` shall convert `CallMethodResult.OutputArguments` to JSON with the converters of the read path and return them in `outputs`.
- **SDS-EMAP-70** (FDS-EMAP-07.4) `MethodCallHandler` shall return `CallMethodResult.StatusCode` in `statusCode` with result `ServerStatus`.
- **SDS-EMAP-71** (FDS-EMAP-07.5) `MethodCallHandler` shall start the call cutoff of each request at its receipt, timed with the injected `TimeProvider`.
- **SDS-EMAP-72** (FDS-EMAP-07.9) At the call cutoff, `MethodCallHandler` shall call `TryReply` with `OutcomeUnknown`, which does nothing when the server result replied first, as SDS-OPC-190.
- **SDS-EMAP-73** (FDS-EMAP-07.6) `MethodCallHandler` shall reply `Rejected` with reason `NotConnected` while `OpcUaDeviceWorker.State` is not `Connected`.
- **SDS-EMAP-74** (FDS-EMAP-07.11) `MethodCallHandler` shall make exactly one `CallAsync` per request with no retry policy, as SDS-OPC-122.
- ~~**SDS-EMAP-75**~~ Struck: split by phase, owner decision 2026-12-16, now SDS-EMAP-99 and 100.
- **SDS-EMAP-99** (FDS-EMAP-07.5, 07.6, 07.9) The enums shall be `MethodCallResult` [PROPOSED] `ServerStatus` 0, `Rejected` 1, `OutcomeUnknown` 2, and `MethodCallRejectReason` [PROPOSED] `NotConnected` 0.
- **SDS-EMAP-113** (FDS-EMAP-07.13) If the browse path resolution of SDS-EMAP-18 does not resolve the method path, then `MethodCallHandler` shall reply `Rejected` with reason `UnknownMethod` and make no `CallAsync`.
- **SDS-EMAP-114** (FDS-EMAP-07.14) If `ArgumentConverter` cannot convert an input argument, then `MethodCallHandler` shall reply `Rejected` with reason `ConversionFailed` and make no `CallAsync`.
- **SDS-EMAP-115** (FDS-EMAP-07.13, 07.14) `MethodCallRejectReason` shall also hold `UnknownMethod` 2 and `ConversionFailed` 3, leaving 1 to `FacetMissing` of SDS-EMAP-100.

### File transfer [on hold]

- **SDS-EMAP-76** (FDS-EMAP-08.1, 08.2) `FileTransferConsumer` shall consume `FileTransferRequest` [PROPOSED] from queue `scada.device.{Device:Id}.file` [PROPOSED], declared non-durable, and reply to `ReplyTo` with the request's `CorrelationId`.
- **SDS-EMAP-77** (FDS-EMAP-08.1) For a read request, `FileTransferHandler` shall call method GenerateFileForRead of the TemporaryFileTransfer object of ProductionDatasetManagement through `ISession.CallAsync` (see Q-01).
- **SDS-EMAP-78** (FDS-EMAP-08.2) For a write request, `FileTransferHandler` shall call method GenerateFileForWrite of the same object through `ISession.CallAsync`.
- **SDS-EMAP-79** (FDS-EMAP-08.3) A read shall call method Read of the file node with the returned file handle until it returns an empty `ByteString`.
- **SDS-EMAP-80** (FDS-EMAP-08.4) A write shall call method Write of the file node with the returned file handle for each chunk until the content ends.
- **SDS-EMAP-81** (FDS-EMAP-08.3, 08.4) `FileTransferHandler.ChunkSize` [PROPOSED] shall be 65536 bytes, which is far below the 1 MiB `MaxByteStringLength` default of the SDK, so one chunk fits one message (see Q-12).
- **SDS-EMAP-82** (FDS-EMAP-08.5) After the last chunk of a read, `FileTransferHandler` shall call method Close of the file node in a `finally` block.
- **SDS-EMAP-83** (FDS-EMAP-08.5, 08.6) After the last chunk of a write without error, `FileTransferHandler` shall call method CloseAndCommit, which closes the file and commits it.
- **SDS-EMAP-84** (FDS-EMAP-08.8) If a transfer fails, then `FileTransferHandler` shall call method Close with a token cancelled after 1000 ms, as SDS-OPC-179.
- **SDS-EMAP-85** (FDS-EMAP-08.7) `FileTransferResponse` [PROPOSED] shall carry `result`, `statusCode` of the last server call, `reason`, and for a read the content.
- **SDS-EMAP-86** (FDS-EMAP-08.10) `FileTransferHandler` shall make no Read or Write call when the content length of a write or the Size property of a read file is above 104857600 bytes (see Q-09).
- **SDS-EMAP-87** (FDS-EMAP-08.11) For an oversized file, `FileTransferHandler` shall reply `Rejected` with reason `FileTooLarge`.

### Facet-dependent behaviour [phase 4, optional]

- **SDS-EMAP-88** (FDS-EMAP-10.1, 10.6) `MethodCallHandler` shall reply `Rejected` with reason `FacetMissing` before `CallAsync` when the parent object of the method is the Jobs object and `FacetSet` lacks Jobs.
- **SDS-EMAP-89** (FDS-EMAP-10.2, 10.6) `MethodCallHandler` and `FileTransferHandler` shall reply `Rejected` with reason `FacetMissing` before any call when the target is under ProductionDatasetManagement and `FacetSet` lacks it.
- **SDS-EMAP-90** (FDS-EMAP-10.3) Without the Jobs facet, `EventFilterFactory` shall omit the `OfType` elements of SDS-EMAP-45.
- **SDS-EMAP-91** (FDS-EMAP-10.4) Without the ProductionDatasetManagement facet, `EventFilterFactory` shall omit the `OfType` elements of SDS-EMAP-44.
- **SDS-EMAP-92** (FDS-EMAP-10.5) `OpcUaLog.FacetMissing` [PROPOSED] shall log an entry with `{DeviceName}` and `{Facet}` for each call, file transfer, or event type left out because of a missing facet.

### MES watchdog [phase 4, optional]

- ~~**SDS-EMAP-93**~~ Struck: cited removed FDS-EMAP-12.2, replaced by SDS-EMAP-116.
- ~~**SDS-EMAP-94**~~ Struck: cited removed FDS-EMAP-12.3 and read the time from the IMM interface, replaced by SDS-EMAP-117.
- **SDS-EMAP-116** (FDS-EMAP-12.5) `MethodCallHandler` shall activate the `MesWatchdog` [PROPOSED] of an IMM interface when it makes a Good SetWatchDogTime call on it with a watchdog time argument above 0.
- **SDS-EMAP-117** (FDS-EMAP-12.6) While active, `MesWatchdog` shall keep the watchdog time of the last Good SetWatchDogTime call that `MethodCallHandler` made and wait half of it, timed with `TimeProvider`.
- **SDS-EMAP-95** (FDS-EMAP-12.1) After each wait, `MesWatchdog` shall call method ResetWatchDog of the IMM interface through `ISession.CallAsync`.
- **SDS-EMAP-96** (FDS-EMAP-12.4) If the ResetWatchDog call throws or returns a Bad status, then `OpcUaLog.WatchdogResetFailed` [PROPOSED] shall log an Error with `{DeviceName}` and the `StatusCode`.
- **SDS-EMAP-97** (FDS-EMAP-12.1, 12.7) `EuromapSession` shall stop each `MesWatchdog` through a linked `CancellationToken` when its session ends, so it is not active.
- **SDS-EMAP-118** (FDS-EMAP-12.8) After a ResetWatchDog call throws or returns a Bad status, `MesWatchdog` shall stay active and make its next call after the next wait.

### Wire contract

- ~~**SDS-EMAP-98**~~ Struck: split by phase, owner decision 2026-12-16, now SDS-EMAP-101 to 104.
- **SDS-EMAP-100** (FDS-EMAP-10.6) [phase 4, optional] `MethodCallRejectReason` shall also hold `FacetMissing` 1.
- **SDS-EMAP-101** (FDS-EMAP-03.10) [phase 1] `Messaging/MessageContracts.cs` shall hold the exchange `scada.device-discovery` and the record `DiscoveryResultMessage`, serialised with `MessageSerializer.Options` (ADR-0002 amendment 10).
- **SDS-EMAP-125** (FDS-EMAP-03.10) [phase 1] `Messaging/MessageContracts.cs` shall hold the records `DiscoveredAnalogItem`, `DiscoveredEngineeringUnits`, and `DiscoveredRange` in the ADR-0002 shape, with `analogItems` an empty list until SDS-EMAP-136 fills it.
- **SDS-EMAP-102** (FDS-EMAP-05.14) [phase 2] `Messaging/MessageContracts.cs` shall hold the exchange `scada.device-events` and the record `EventMessage`, serialised with `MessageSerializer.Options` (see Q-10).
- **SDS-EMAP-103** (FDS-EMAP-07.10) [phase 3] `Messaging/MessageContracts.cs` shall hold the queue `scada.device.{Device:Id}.call` and the records `MethodCallRequest` and `MethodCallResponse`, serialised with `MessageSerializer.Options` (see Q-10).
- **SDS-EMAP-104** (FDS-EMAP-08.1) [on hold] `Messaging/MessageContracts.cs` shall hold the queue `scada.device.{Device:Id}.file` and the records `FileTransferRequest` and `FileTransferResponse`, serialised with `MessageSerializer.Options` (see Q-10).

## Notes

Bodies [PROPOSED], camelCase, enums as integers (ADR-0002):

```json
// EventMessage:         { "deviceId", "immName", "eventType", "eventId", "time", "severity", "message", "fields": { "<browse path>": <json> } }
// MethodCallRequest:    { "objectPath", "method", "arguments": [ <json> ] }
// MethodCallResponse:   { "result", "statusCode", "reason", "outputs": [ <json> ] }
// FileTransferRequest:  { "direction", "immName", "dataset", "content" }
// FileTransferResponse: { "result", "statusCode", "reason", "content" }
```

Repeated discoveries are serialised per IMM interface only, and interfaces or containers that first appear in a repeated discovery are watched from the next session.

An image byte array is compared by reference, so every image notification is published (accepted risk).

Arrays and structures are designed in [opc-ua-device.sds.md](opc-ua-device.sds.md) for FDS-OPC-14.17 … 14.23. The converters above call that design for them.

## Out of scope

- Everything listed under Out of scope in the FDS.
- Alarm acknowledgement and storage of events — only forwarding as `EventMessage` is designed.

## Open questions

- ~~**Q-01**~~ Resolved in 0.1.1: checked 2026-12-16 by the main session against OPC 40077 v1.01 and OPC 40083 v1.03 NodeSet files and the SDK 2.0.3 XML docs. All method names, event types (Logbook subtypes, CycleParameters, six request event types), condition types, StandstillReasonType, JobListElementType, CyclicJobListElementType, SupportedLogbookEvents, and GenerateFileForRead/Write with CloseAndCommit exist as named. `RequestJobList` and `RequestCyclicJobList` are event types only, not methods. `ConditionRefresh`, `FileTransferClientFactory.CreateTemporaryFileTransfer`, and `SecurityPolicies.Basic256` exist in the SDK. Package `OPCFoundation.NetStandard.Opc.Ua.Client.ComplexTypes` is not in the local NuGet cache yet. Mismatch: no variable holds the watchdog time, see Q-13.
- ~~**Q-02**~~ Resolved in 0.4.0: browse path syntax is FDS-EMAP-02.6 and 02.7, designed in SDS-EMAP-108 and 109.
- ~~**Q-03**~~ Resolved in 0.4.0: containers are the objects Moulds, InjectionUnits, PowerUnits, and TemperatureZones (FDS Term). TemperatureZones removed in 0.6.0 per FDS 0.12.0.
- ~~**Q-04**~~ Resolved in 0.4.0: OptionSet `{ "value", "names" }`, MultiState `{ "value", "name" }`, units and range in the discovery result only (FDS-EMAP-04.5, 04.6, 04.9).
- ~~**Q-05**~~ Resolved in 0.5.0: FDS-EMAP-07.13, 07.14, designed in SDS-EMAP-113 to 115.
- ~~**Q-06**~~ Resolved in 0.5.0: FDS-EMAP-12.5, 12.7, 12.8, designed in SDS-EMAP-116, 97, 118.
- **Q-07** [on hold] [RAISE TO FDS] @ivu — On hold since 2026-12-20 with file transfer. Who sends a file transfer request, what names the dataset, and how does the content travel? Default: TagService, `immName` and `dataset` in the body, content as Base64 in the body.
- ~~**Q-08**~~ Resolved in 0.4.0: transient and dropped while the broker is unavailable (FDS-EMAP-03.11, 05.15), designed in SDS-EMAP-110 and 111.
- ~~**Q-09**~~ Resolved 2026-12-20: 100 MB is 104857600 bytes, applies when file transfer resumes (on hold).
- **Q-10** @ivu — ADR-0002 needs an amendment for: exchange `scada.device-discovery` with `DiscoveryResultMessage` (accepted as amendment 10 on 2026-12-20), exchange `scada.device-events` with `EventMessage`, queues `scada.device.{deviceId}.call` and `.file`, and the four request and reply bodies. Default: one amendment each before implementation. Owner decision 2026-12-20: one amendment each, before its implementation. The `.file` queue part is on hold with file transfer.
- ~~**Q-11**~~ Resolved in 0.1.1: `SecurityPolicies.Basic256` exists in SDK 2.0.3 (see Q-01).
- ~~**Q-12**~~ Resolved 2026-12-20: keep 65536 bytes, applies when file transfer resumes (on hold).
- ~~**Q-13**~~ Resolved in 0.5.0: FDS-EMAP-12.6 uses the time of the last Good SetWatchDogTime call, designed in SDS-EMAP-117.

## Changelog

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
