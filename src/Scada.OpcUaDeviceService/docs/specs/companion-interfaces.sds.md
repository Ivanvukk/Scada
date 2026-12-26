---
title: Companion interfaces
level: SDS
area: CMP
project: Scada.OpcUaDeviceService
parents: [companion-interfaces.fds.md]
status: Draft
owner: "@ivu"
version: 0.20.0
last_updated: 2026-12-26
---

# Companion interfaces — Software Design

FDS 0.1.0 ([companion-interfaces.fds.md](companion-interfaces.fds.md)) is implemented by a [PROPOSED] sub-namespace `Scada.OpcUaDeviceService.OpcUa.Companion`, on the OPC Foundation client SDK 2.0.3 and the wire contract of [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md). It extends [opc-ua-device.sds.md](opc-ua-device.sds.md). The names of one companion specification are in its profile SDS, today [euromap77.sds.md](euromap77.sds.md).

## Terms

Terms of [companion-interfaces.fds.md](companion-interfaces.fds.md) and [opc-ua-device.sds.md](opc-ua-device.sds.md) apply.

- **CompanionProfile:** the sealed record in `OpcUa/Companion/CompanionProfile.cs` that holds the names a companion specification defines, as in the Notes.
- **CompanionSession:** the object that `OpcUaConnection.ConnectAsync` creates per session when the interface profile is not `None`, renamed from `EuromapSession`. It owns `InterfaceDiscovery`, the event items, and the `InterfaceWatchdog` instances. It ends with the session.
- **InterfaceDiscovery:** the discovery class, renamed from `ImmDiscovery`, built with one `CompanionProfile`.
- **InterfaceInfo:** the record of one Interface found by discovery, renamed from `ImmInfo`, with its `NodeId`, name, identification properties, and the placeholders and nested placeholders keyed by container name.
- **DiscoveryResult:** the record of one discovery, renamed from `ImmDiscoveryResult`, with the facet set and the `InterfaceInfo` list.
- **Facet set:** the `IReadOnlySet<string>` of the facet URIs of the profile that `InterfaceDiscovery` finds in ServerProfileArray, replacing `FacetSet` and the three booleans of the first build.
- **Connection-loss failure:** a failure that `OpcUaMapper.IsConnectionLost` accepts, being `OperationCanceledException`, `ObjectDisposedException`, or `ServiceResultException` with `BadCommunicationError`, `BadConnectionClosed`, `BadDisconnect`, `BadNotConnected`, `BadServerNotConnected`, `BadSecureChannelClosed`, `BadSecureChannelIdInvalid`, `BadSessionClosed`, `BadSessionIdInvalid`, `BadSessionNotActivated`, `BadTimeout`, or `BadRequestTimeout`.
- **MonitoredTags:** the per-session class of SDS-OPC-369 that holds the monitored tags and the `NodeId` of each, as in SDS-OPC-370.
- **InterfaceWatchdog** [PROPOSED]**:** the timer of one Interface that resets the watchdog of the server.
- **ValueKind** [PROPOSED]**:** the per-tag record of which converter (`ValueKindType`) and which names a tag uses, read once per tag by `AddTagAsync`.
- **ValueKindType** [PROPOSED]**:** the enum of the converter kinds in `Processing/ValueKind.cs`.
- **EventQueue** [PROPOSED]**:** the per-device class in `OpcUa/Companion/EventQueue.cs` that holds the bounded channel of `EventRecord` and the loop that writes it to the Event store.
- **RecordQueue** [PROPOSED]**:** the abstract generic class in `OpcUa/Companion/RecordQueue.cs` that holds the bounded channel and write loop of `EventQueue`, now shared with `AlarmQueue`.
- **AlarmQueue** [PROPOSED]**:** the per-device class in `OpcUa/Companion/AlarmQueue.cs` that holds the bounded channel of `AlarmRecord` and the loop that writes it to the Alarm store.
- **Call cutoff:** 4500 ms after the receipt of a method call request, as the write cutoff of SDS-OPC-117.

## Design

### Profile and gate [phase 1]

- **SDS-CMP-01** (FDS-CMP-11.1, 11.2) `OpcUaSettings.InterfaceProfile` [PROPOSED] shall be the `InterfaceProfile` enum of `Scada.Messaging` with `None` and one value per `CompanionProfile`, initialised to `None`, read from the device settings JSON.
- **SDS-CMP-02** (FDS-OPC-02.2, FDS-CMP-11.1) `OpcUaSettings.Validate` shall add an error when `InterfaceProfile` is not a defined `InterfaceProfile` value, with a text that lists the values of the enum.
- **SDS-CMP-03** (FDS-CMP-11.1) `CompanionProfile` shall hold every name that the companion classes need from a companion specification, so no class outside a profile names a specification identifier.
- **SDS-CMP-04** (FDS-CMP-11.1, 11.3) `CompanionProfiles.For(InterfaceProfile)` shall return the `CompanionProfile` of each `InterfaceProfile` value other than `None`, which `CompanionSession` holds.
- **SDS-CMP-05** (FDS-CMP-11.3) `OpcUaConnection.CreateCompanionSession` shall take a `Func<CompanionProfile, InterfaceDiscovery>` discovery factory and create the `CompanionSession` with the `CompanionProfile` from `CompanionProfiles.For`, only when `InterfaceProfile` is not `None`.
- **SDS-CMP-06** (FDS-CMP-11.4, 11.5) `CompanionSession` shall be the only starter of `InterfaceDiscovery` and of the event monitored items, so a device with profile `None` runs neither.
- **SDS-CMP-07** (FDS-CMP-11.6) [phase 3] `OpcUaDeviceWorker` shall activate `MethodCallConsumer` only while `InterfaceProfile` is not `None`.
- **SDS-CMP-08** (FDS-CMP-11.7) [on hold] `OpcUaDeviceWorker` shall declare and start `FileTransferConsumer` [PROPOSED] only while `InterfaceProfile` is not `None`.
- **SDS-CMP-09** (FDS-CMP-08.13) [on hold] `OpcUaSettings.FileTransferEnabled` [PROPOSED] shall be a `bool` initialised to false.
- **SDS-CMP-10** (FDS-CMP-08.11) [on hold] While `FileTransferEnabled` is true, `FileTransferHandler` [PROPOSED] shall start the transfer of each valid file transfer request.
- **SDS-CMP-11** (FDS-CMP-08.12) [on hold] While `FileTransferEnabled` is false, `FileTransferHandler` shall reply `Rejected` with reason `FileTransferOff` and make no call on the server.

### Security policy [phase 1]

- **SDS-CMP-12** (FDS-CMP-09.1) Where `OpcUaSettings.SecurityPolicy` is null, `ConnectAsync` shall keep the null policy of SDS-OPC-37.

### Tag addressing [phase 1]

- **SDS-CMP-13** (FDS-CMP-01.1) `TagAddressResolver` [PROPOSED] shall parse a `Tag.Address` that starts with `nsu=` using `ExpandedNodeId.Parse`.
- **SDS-CMP-14** (FDS-CMP-01.2) `AddTagAsync` shall convert each parsed address to a `NodeId` with `ExpandedNodeId.ToNodeId` over the namespace table of the current session, in every `ConnectAsync`.
- ~~**SDS-CMP-15**~~ Replaced by SDS-CMP-109 (owner decision 2026-12-21, architecture review A3).
- ~~**SDS-CMP-16**~~ Replaced by SDS-CMP-110 (owner decision 2026-12-21, architecture review A3).
- **SDS-CMP-109** (FDS-CMP-01.1, 01.2, 02.1, 02.3) `MonitoredTags` shall store the `NodeId` that `AddTagAsync` resolved for each tag, whether from a `nsu=` address or a browse path.
- **SDS-CMP-110** (FDS-CMP-01.1, 01.2, 02.1, 02.3) `OpcUaConnection.WriteAsync` shall use the `NodeId` that `MonitoredTags` stored for the tag, without resolving the address again (see SDS-OPC-377).
- **SDS-CMP-17** (FDS-CMP-01.3) If `ExpandedNodeId.ToNodeId` returns `NodeId.Null`, then `AddTagAsync` shall send the tag to the tag-error path of SDS-OPC-74.
- **SDS-CMP-18** (FDS-CMP-01.4) If the namespace URI is missing, then `OpcUaLog.NamespaceUriMissing` [PROPOSED] shall log an Error with `{TagName}`, `{TagId}`, and `{Address}`.
- **SDS-CMP-19** (FDS-CMP-01.5, 02.5) After the tag-error path, `AddTagAsync` shall return without throwing, as SDS-OPC-73, so the other active tags are added.
- **SDS-CMP-20** (FDS-CMP-02.1) `NodeReader.ResolveBrowsePathAsync` shall resolve a browse path address with `ISession.TranslateBrowsePathsToNodeIdsAsync`, starting at the Interface found by SDS-CMP-22 (see SDS-CMP-112).
- **SDS-CMP-21** (FDS-CMP-02.1, 03.8, 04.1, 04.2, 04.3, 04.7) `NodeReader` (`OpcUa/Nodes/NodeReader.cs`, internal static class) shall hold the browse path resolution of SDS-CMP-20 and the value kind and analog item reading of SDS-CMP-47, 50, 55, and 57, called by `MonitoredTags`.
- **SDS-CMP-22** (FDS-CMP-02.1, 02.3) `AddTagAsync` shall take as Interface the one child of the DeviceSet object whose `BrowseName.Name` equals the Interface name, ignoring its namespace.
- **SDS-CMP-23** (FDS-CMP-02.6) `TagAddressResolver` shall parse a browse path address of the syntax `imm=<interface name>/<namespace URI>#<BrowseName>/…` into elements, where an element starting with a URI scheme ends at the first `/` after its `#`.
- **SDS-CMP-24** (FDS-CMP-02.7) `TagAddressResolver` shall give a plain-name element of a browse path the namespace of the previous element.
- **SDS-CMP-25** (FDS-CMP-02.2) `AddTagAsync` shall resolve the browse path in every `ConnectAsync` and keep no `NodeId` of a browse path address across sessions.
- **SDS-CMP-26** (FDS-CMP-02.3) If a `BrowsePathResult` is Bad or has a `Targets` count other than 1, then `AddTagAsync` shall send the tag to the tag-error path of SDS-OPC-74.
- **SDS-CMP-27** (FDS-CMP-02.4) If a browse path does not resolve, then `OpcUaLog.BrowsePathNotResolved` [PROPOSED] shall log an Error with `{TagName}`, `{TagId}`, and `{Address}`.
- **SDS-CMP-117** (FDS-CMP-02.8) If `NodeReader.ResolveBrowsePathAsync` throws anything but a Connection-loss failure for a tag, then `AddTagAsync` shall send only that tag to the tag-error path of SDS-OPC-74 and SDS-OPC-141.
- **SDS-CMP-111** (FDS-CMP-02.1, 03.1) `DiIds` (`OpcUa/Companion/DiIds.cs`) shall hold the `DiNamespace` and `DeviceSet` constants, moved from `EuromapIds`, while `CompanionProfile.DeviceSet` stays.
- **SDS-CMP-112** (FDS-CMP-02.1, 02.3) `NodeReader.ResolveBrowsePathAsync` shall find the DeviceSet object with `DiIds.DeviceSet`, so it needs no `CompanionProfile` and is valid for `InterfaceProfile` `None`.

### Discovery [phase 1]

- **SDS-CMP-28** (FDS-CMP-03.1) `InterfaceDiscovery.DiscoverAsync` shall browse the hierarchical children of the DeviceSet object of the profile with `ISession.BrowseAsync` on each established session.
- **SDS-CMP-29** (FDS-CMP-03.2) `InterfaceDiscovery` shall test the type definition of each child with `IAsyncTypeTable.IsTypeOfAsync` of `session.NodeCache.TypeTree` against `CompanionProfile.InterfaceType`, so a subtype qualifies.
- **SDS-CMP-30** (FDS-CMP-03.3) `InterfaceDiscovery` shall translate the properties of `CompanionProfile.Identification` with `TranslateBrowsePathsToNodeIdsAsync` and read them with `ReadAsync` into `InterfaceInfo`.
- **SDS-CMP-31** (FDS-CMP-03.3) `InterfaceDiscovery` shall include an identification property in `InterfaceInfo` only when its browse path resolves and its read is Good, and otherwise leave it out.
- **SDS-CMP-32** (FDS-CMP-03.3) `InterfaceDiscovery` shall map a property value by built-in type: Boolean to boolean, other integer types to Int64, Float and Double to number, array or structure to JSON, every other type to string.
- **SDS-CMP-139** (FDS-CMP-03.3) `InterfaceDiscovery` shall map a property value of built-in type UInt64 to `DataType.UInt64`.
- **SDS-CMP-33** (FDS-CMP-03.10) `InterfaceDiscovery` shall list the children of each `CompanionProfile.Containers` object whose type definition is a subtype of the placeholder type of that container.
- **SDS-CMP-34** (FDS-CMP-03.4) `InterfaceDiscovery` shall read the IsPresent value of each placeholder instance whose container names an IsPresent property and drop the instance when it is false.
- **SDS-CMP-35** (FDS-CMP-03.5) `InterfaceDiscovery` shall read `VariableIds.Server_ServerCapabilities_ServerProfileArray` and put the `Uri` of each `ProfileFacet` of `CompanionProfile.Facets` that the server lists into the facet set of `DiscoveryResult`.
- **SDS-CMP-253** (FDS-CMP-03.22) If the read of `ServerProfileArray` is Bad or its value is not a list of strings, then `InterfaceDiscovery.ReadFacetsAsync` shall throw an `InvalidOperationException` naming the device, failing discovery through SDS-CMP-42.
- **SDS-CMP-36** (FDS-CMP-03.6) `CompanionSession` shall call `InterfaceDiscovery.DiscoverAsync` again for an Interface when its GeneralModelChangeEventType event item names a container of the latest discovery or one of its children.
- **SDS-CMP-37** (FDS-CMP-03.7) `CompanionSession` shall add one data change monitored item per container of the profile on the `Value` attribute of its NodeVersion property and repeat discovery on each change after the first notification.
- ~~**SDS-CMP-38**~~ Replaced by SDS-CMP-114 (owner decision 2026-12-21, architecture review A5).
- **SDS-CMP-114** (FDS-CMP-03.6, 03.7) `CompanionSession` shall run the first discovery and every repeated discovery of its session under one `SemaphoreSlim`.
- **SDS-CMP-115** (FDS-CMP-03.6, 03.7) When a model change arrives during a discovery, `CompanionSession` shall set a pending flag and run one more discovery after that discovery ends.
- **SDS-CMP-113** (FDS-CMP-03.6, 03.7) `CompanionSession` shall name each monitored item it adds with the prefix `companion/`, replacing `euromap77/`.
- **SDS-CMP-118** (FDS-CMP-03.6, 03.8) `CompanionSession` shall receive the `InterfaceDiscovery` instance and its publish callback as constructor arguments and hold no mutable field that `StartDiscovery` sets.
- **SDS-CMP-119** (FDS-CMP-03.6, 03.7) `CompanionSession.End` shall dispose its `CancellationTokenSource` and its gate `SemaphoreSlim` once no discovery holds it.
- **SDS-CMP-39** (FDS-CMP-03.6) When `CompanionSession` builds the event item of SDS-CMP-58 for an Interface and `CompanionProfile.EventTypes` lists GeneralModelChangeEventType (SDS-EMAP-46), it shall replace the model change event item of SDS-CMP-36 for that Interface.
- **SDS-CMP-40** (FDS-CMP-03.11) If `TryAddMonitoredItem` returns false or the server rejects the model change item or a NodeVersion item, then `OpcUaLog.ModelWatchRejected` [PROPOSED] shall log an Error with `{DeviceName}` once per rejected item per session.
- **SDS-CMP-41** (FDS-CMP-03.8) After each completed `DiscoverAsync`, `DiscoveryResultPublisher` [PROPOSED] shall publish a `DiscoveryResultMessage` to topic exchange `scada.device-discovery` (ADR-0002 amendment 11) with routing key `device.{deviceId}`.
- **SDS-CMP-42** (FDS-CMP-03.8) If `DiscoverAsync` fails while its session is open, then `CompanionSession` shall log the failure with `OpcUaLog.DiscoveryFailed` (Error, `{DeviceName}`, text "Discovery of the companion interfaces failed") and publish no `DiscoveryResultMessage`.
- **SDS-CMP-116** (FDS-CMP-03.12) If the session ends while `DiscoverAsync` runs, then `CompanionSession` shall log the ended discovery with `OpcUaLog.DiscoveryEnded` (EventId 23, Information, `{DeviceName}`), not as the failed discovery of SDS-CMP-42.
- **SDS-CMP-43** (FDS-CMP-03.9) `DiscoveryResultPublisher` shall publish with delivery mode 1 and drop the message while the broker connection is down, as the tag value publisher does.
- **SDS-CMP-169** (FDS-CMP-03.15) `InterfaceDiscovery.CollectVariablesAsync` shall take the nesting depth below the Interface and throw an `InvalidOperationException` naming the Interface when the depth passes 10, which fails the discovery as SDS-CMP-42 logs it.
- **SDS-CMP-170** (FDS-CMP-03.16) If the DataType or ValueRank read of a listed variable is Bad, then `OpcUaLog.VariableDataTypeUnreadable` shall log a Warning with EventId 31, `{DeviceName}`, and the variable browse path.
- ~~**SDS-CMP-171** (FDS-CMP-03.17) If `DiscoverAsync` of the first discovery fails while its session is open, then `CompanionSession` shall log the failure as SDS-CMP-42 states and call the `onFailed` callback once, as SDS-CMP-131 does.~~ Replaced by SDS-CMP-174, 175 (owner decision 2026-12-22, configurable reconnect).
- **SDS-CMP-173** (FDS-CMP-03.18, 03.19) `OpcUaSettings.ReconnectOnFailedDiscovery` shall be a `bool` initialised to true and read from the settings JSON key `reconnectOnFailedDiscovery`, with true as on and false as off.
- **SDS-CMP-174** (FDS-CMP-03.20) If `DiscoverAsync` of the first discovery fails while its session is open and `ReconnectOnFailedDiscovery` is true, then `CompanionSession` shall log it as SDS-CMP-42 states and call `onFailed` once.
- **SDS-CMP-175** (FDS-CMP-03.21) If `DiscoverAsync` of the first discovery fails while `ReconnectOnFailedDiscovery` is false, then `CompanionSession` shall log it as SDS-CMP-42 states and not call `onFailed`.
- **SDS-CMP-176** (FDS-CMP-03.20, 03.21) `CompanionSession` shall take the `bool reconnectOnFailedDiscovery` constructor argument, passed by `OpcUaConnection` from `OpcUaSettings.ReconnectOnFailedDiscovery`.
- **SDS-CMP-172** (FDS-CMP-03.6, 03.7) `CompanionSession.StartDiscovery` shall mark the first discovery with an `Interlocked` flag, so the items of SDS-CMP-36, 37, and 58 are added once and a later call does nothing.

### Discovery wire contract [phase 1]

- **SDS-CMP-120** (FDS-CMP-03.8) `src/Scada.Messaging/DiscoveryResultMessage.cs` shall hold the record `DiscoveryResultMessage(DeviceId, Timestamp, Profile, Facets, Interfaces, AnalogItems)`, sent to `BrokerContracts.DeviceDiscoveryExchange` and serialised with `MessageSerializer.Options` (ADR-0002 amendment 11).
- **SDS-CMP-121** (FDS-CMP-03.8, 11.1) `DiscoveryResultMessage` shall carry `Profile` as the `InterfaceProfile` enum, serialised as an integer, and `Facets` as a list of facet URIs.
- **SDS-CMP-122** (FDS-CMP-03.8, 03.10) `DiscoveredInterface(Name, Identification, Placeholders, NestedPlaceholders)` shall hold `Identification` keyed by the BrowseNames in camelCase (ADR-0002 section 3) and both placeholder dictionaries keyed by container BrowseName, which `MessageSerializer.Options` leaves unchanged.
- **SDS-CMP-123** (FDS-CMP-03.8) `src/Scada.Messaging/DiscoveryResultMessage.cs` shall hold the records `DiscoveredAnalogItem`, `DiscoveredEngineeringUnits`, and `DiscoveredRange` in the ADR-0002 shape, filled by SDS-CMP-55.
- **SDS-CMP-124** (FDS-CMP-03.8) `DiscoveryResultPublisher` shall map `DiscoveryResult` and `InterfaceInfo` one to one onto these records, with no profile-specific name.
- **SDS-CMP-162** (FDS-CMP-03.8, 03.13, 03.14) `src/Scada.Messaging/DiscoveryResultMessage.cs` shall hold the record `DiscoveredVariable(Component, Name, Address, DataType)` and give `DiscoveredInterface` an init member `Variables`, empty by default.
- **SDS-CMP-163** (FDS-CMP-03.14) `VariableInfo.DataType` shall be `Enumeration` or `Structure` when `IsTypeOfAsync` finds the data type below `DataTypeIds.Enumeration` or `DataTypeIds.Structure`, otherwise the `BuiltInType` name from `TypeInfo.GetBuiltInTypeAsync` with the `ITypeTable` `session.TypeTree`.
- **SDS-CMP-164** (FDS-CMP-03.8, 03.13) `DiscoveryResultPublisher.CreateMessage` shall map `InterfaceInfo.Variables` one to one onto `DiscoveredVariable`, with `DataType` as a string.
- **SDS-CMP-165** (FDS-CMP-03.13) `InterfaceDiscovery` shall browse below each Interface and present instance through `HasComponent` references, descending into child objects whose BrowseName namespace is listed, skipping children named as a profile Container or nested Container.
- **SDS-CMP-166** (FDS-CMP-03.13) `VariableInfo.Name` shall be the browse path of the variable below its component, with `/` between BrowseNames.
- ~~**SDS-CMP-167** (FDS-CMP-03.13) `InterfaceDiscovery` shall not list properties, because SDS-CMP-165 follows only `HasComponent` and its subtypes.~~ Replaced by SDS-CMP-257, 258 (owner decision 2026-12-25, FDS-CMP-03.23).
- **SDS-CMP-168** (FDS-CMP-03.14) `VariableInfo.DataType` shall be `Array` for a variable whose ValueRank is not `ValueRanks.Scalar`.
- **SDS-CMP-257** (FDS-CMP-03.23) `InterfaceDiscovery` shall also browse `HasProperty` references below each Interface, present instance, and descended child object of SDS-CMP-165, without descending into properties.
- **SDS-CMP-258** (FDS-CMP-03.13, 03.23) `InterfaceDiscovery` shall list each property of SDS-CMP-257 that passes the SDS-CMP-157 namespace check as a variable, named by SDS-CMP-166 with its data type from SDS-CMP-163.
- **SDS-CMP-261** (FDS-CMP-03.24) `InterfaceDiscovery` shall pass a child in namespace 0 with the name `Message` or `Severity` through the check of SDS-CMP-157.

### Variable list [phase 1]

- **SDS-CMP-155** (FDS-CMP-03.13) `CompanionProfile.VariableNamespaces` shall be an `IReadOnlyList<string>` of namespace URIs, which a profile SDS fills, so no list of variable names is kept.
- ~~**SDS-CMP-156** (FDS-CMP-03.13) `InterfaceDiscovery` shall browse the hierarchical children of each Interface and of each present placeholder and nested instance with `ISession.BrowseAsync` and `NodeClassMask.Variable`.~~ Replaced by SDS-CMP-165 (owner decision 2026-12-22: variables below sub-objects).
- **SDS-CMP-157** (FDS-CMP-03.13) `InterfaceDiscovery` shall list a child as a variable only when the namespace URI of its BrowseName, from `NamespaceTable.GetString`, is in `CompanionProfile.VariableNamespaces`.
- **SDS-CMP-158** (FDS-CMP-03.14) `InterfaceDiscovery` shall read `Attributes.DataType` and `Attributes.ValueRank` of each listed variable in one `ReadAsync` per component, leaving out a variable with either read Bad.
- **SDS-CMP-159** (FDS-CMP-03.13) `InterfaceInfo` shall get the member `Variables`, a list of `VariableInfo(Component, Name, Address, DataType)`, filled by `ReadInterfaceAsync`.
- **SDS-CMP-160** (FDS-CMP-03.13) `VariableInfo.Component` shall be the Interface name for a variable of the Interface, the instance BrowseName for a placeholder, and `<instance>/<nested>` for a nested instance.
- **SDS-CMP-161** (FDS-CMP-03.13) `TagAddressResolver.BuildAddress` shall write `VariableInfo.Address` in the syntax of SDS-CMP-23, with the namespace URI on every element below the Interface name.

### Discover command [withdrawn]

- ~~**SDS-CMP-144** (FDS-CMP-13.1) `ManagementMessageConsumer.TryMapCommand` shall map the AMQP type `Discover`, held by `BrokerContracts.DiscoverMessageType`, to the new `DeviceCommand.Discover`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-145** (FDS-CMP-13.1, 13.2, 13.3) `OpcUaDeviceWorker.NextCommandAsync` shall pass `DeviceCommand.Discover` to `OnDiscoverCommand` and keep waiting, so every command loop and `ReloadAsync` handle it.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-146** (FDS-CMP-13.1) While `OpcUaDeviceWorker.State` is Connected, `OnDiscoverCommand` shall call `IOpcUaConnection.RequestDiscovery` of the current connection.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-147** (FDS-CMP-13.2) While `OpcUaDeviceWorker.State` is not Connected, `OnDiscoverCommand` shall log `OpcUaLog.DiscoverNotConnected` at Warning with `{DeviceName}` and call nothing.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-148** (FDS-CMP-13.3) If `RequestDiscovery` returns false, then `OnDiscoverCommand` shall log `OpcUaLog.DiscoverProfileNone` at Warning with `{DeviceName}`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-149** (FDS-CMP-13.1, 13.3) `OpcUaConnection.RequestDiscovery` shall call `CompanionSession.DiscoverOnRequest` with the session subscription and return false when `_companionSession` is null.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-150** (FDS-CMP-13.1) `CompanionSession.DiscoverOnRequest` shall run the first discovery of the session with the subscription when none has started, and otherwise set the pending flag of SDS-CMP-115 and run `RunUnderGateAsync`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-151** (FDS-CMP-13.1, 13.6) `CompanionSession` shall mark the first discovery with an `Interlocked` flag, so the items of SDS-CMP-36, 37, and 58 are added once and a later `StartDiscovery` does nothing.~~ Replaced by SDS-CMP-172 (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-152** (FDS-CMP-13.4, 13.5) `OpcUaSettings.AutomaticDiscovery` shall be a `bool` initialised to true and read from the settings JSON key `automaticDiscovery`, with true as on and false as off.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-153** (FDS-CMP-13.6) `OpcUaConnection.StartDiscovery` shall call `CompanionSession.StartDiscovery` only while `OpcUaSettings.AutomaticDiscovery` is true.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-CMP-154** (FDS-CMP-13.6) `CompanionSession` shall take the `bool automaticDiscovery` constructor argument and, while it is false, not call `RepeatAsync` from `OnEvent` or `OnDataChange` for model change and NodeVersion items.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).

### Value kinds [phase 1]

- **SDS-CMP-44** (FDS-CMP-04.8) The custom types of each session shall be loaded once by `OpcUaConnection.ConnectAsync` as SDS-OPC-321 states, with no second load by `CompanionSession`.
- **SDS-CMP-45** (FDS-CMP-04.1) `EnumerationConverter` [PROPOSED] shall take the name of an Enumeration value from the `EnumDefinition` of its data type.
- **SDS-CMP-46** (FDS-CMP-04.7) `EnumerationConverter` shall publish the value as the JSON object `{ "value": <int>, "name": "<text>" }` in `TagValueChanged.value`, with `"name": null` where no name is defined.
- **SDS-CMP-47** (FDS-CMP-04.2) `AddTagAsync` shall read the OptionSetValues property of the variable once per tag with `ReadValueKindAsync` and keep the names in the tag's `ValueKind`.
- **SDS-CMP-48** (FDS-CMP-04.2) `OptionSetConverter.TryConvert` [PROPOSED] shall return `{ "value", "names" }` with the names of the set bits from `ValueKind.Names`, leaving out set bits without a name.
- **SDS-CMP-49** (FDS-CMP-04.2) `OptionSetConverter.TryConvert` shall fail the conversion, giving quality Bad, for a signed, non-integer, or OptionSet-structure value.
- **SDS-CMP-50** (FDS-CMP-04.3) `AddTagAsync` shall read the EnumValues property of the variable once per tag with `ReadValueKindAsync` and keep the names in the tag's `ValueKind`.
- **SDS-CMP-51** (FDS-CMP-04.3, 04.7) `MultiStateConverter.TryConvert` [PROPOSED] shall return `{ "value", "name" }` from `ValueKind.Names`, with `"name": null` where no name is defined.
- **SDS-CMP-52** (FDS-CMP-04.4) The converter of a Duration data type shall publish the `double` as a JSON number in milliseconds without unit conversion, and the configured range scaling applies as for any number.
- **SDS-CMP-53** (FDS-CMP-04.5) For the data types Image, ImageBMP, ImageGIF, ImageJPG, and ImagePNG, matched by exact NodeId, the converter shall publish the `ByteString` as a Base64 JSON string.
- **SDS-CMP-54** (FDS-CMP-04.2) A variable whose data type has an `EnumDefinition` with `IsOptionSet` true shall also go through `OptionSetConverter`, with the names of that definition.
- **SDS-CMP-55** (FDS-CMP-04.6) `NodeReader` shall read EngineeringUnits and EURange of a variable whose type is `BaseAnalogType` or a subtype in `session.NodeCache.TypeTree`, and return the present ones as `AnalogItem` records of SDS-OPC-375 for `analogItems`.
- **SDS-CMP-56** (FDS-CMP-04.1, 04.2, 04.3, 04.4, 04.5) `TagValueConverter` shall choose the converter from the DataType and VariableType that `AddTagAsync` reads, as SDS-OPC-114.
- **SDS-CMP-57** (FDS-CMP-04.1, 04.2, 04.3) If `ReadValueKindAsync` fails for a tag, then `AddTagAsync` shall log at Error as SDS-OPC-141 states, keep the data type conversion, and not fail the connection attempt.

### Events [phase 2]

- **SDS-CMP-58** (FDS-CMP-05.1) `CompanionSession` shall add one monitored item per Interface on the EventNotifier attribute, with an `EventFilter`, to the `ISubscription` of SDS-OPC-66.
- **SDS-CMP-59** (FDS-CMP-05.2) `EventFilterFactory` [PROPOSED] shall add one `FilterOperator.OfType` element per event type of `CompanionProfile.EventTypes`, chained pairwise with `FilterOperator.Or`.
- **SDS-CMP-60** (FDS-CMP-05.13) `EventFilterFactory` shall add a `SimpleAttributeOperand` select clause for each of EventId, EventType, Time, Severity, Message, and SourceName of BaseEventType.
- ~~**SDS-CMP-61**~~ Replaced by SDS-CMP-178 (owner decision 2026-12-22, ADR-0004), deferred select clauses of subtype fields dropped.
- **SDS-CMP-62** (FDS-CMP-06.1) `EventFilterFactory` shall select the `NodeId` attribute of the condition instance, so a condition refresh and later updates name the same Condition.
- ~~**SDS-CMP-63**~~ Replaced by SDS-CMP-177 (owner decision 2026-12-22, ADR-0004).
- ~~**SDS-CMP-64**~~ Replaced by SDS-CMP-125 (owner decision 2026-12-21, phase 2 minimum).
- ~~**SDS-CMP-65**~~ Replaced by SDS-CMP-126 (owner decision 2026-12-21, phase 2 minimum).
- ~~**SDS-CMP-66**~~ Replaced by SDS-CMP-184 (owner decision 2026-12-22, ADR-0004).
- **SDS-CMP-67** (FDS-CMP-05.5) `CompanionSession` shall add the event items again in each `ConnectAsync` on the new session and keep none across sessions.
- ~~**SDS-CMP-68**~~ Replaced by SDS-CMP-127 (owner decision 2026-12-21, phase 2 minimum).
- **SDS-CMP-69** (FDS-CMP-06.1) After the event items of a session are `Created`, `CompanionSession` shall call `ISubscription.ConditionRefreshAsync`, which calls ConditionType.ConditionRefresh for each server subscription.
- **SDS-CMP-136** (FDS-CMP-06.1) `CompanionSession` shall check that the event items are `Created` in `OnSubscriptionStateChangedAsync` (Created or Modified) and once right after it adds them.
- ~~**SDS-CMP-125**~~ Replaced by SDS-CMP-178 (owner decision 2026-12-22, ADR-0004).
- ~~**SDS-CMP-126**~~ Replaced by SDS-CMP-183 (owner decision 2026-12-22, ADR-0004).
- **SDS-CMP-127** (FDS-CMP-05.24) If an event item is not `Created` after `CompanionSession` adds it, then `OpcUaLog.EventItemRejected` shall log an Error with `{DeviceName}`, Interface name, and `{StatusCode}`.
- **SDS-CMP-259** (FDS-CMP-05.24) If SDS-CMP-127 rejects an event item, then `CompanionSession` shall leave `OpcUaConnection.Completion` open and run SDS-CMP-69 for the other event items only, if any.
- ~~**SDS-CMP-128**~~ Replaced by SDS-CMP-132 and 133 (owner decision 2026-12-21, servers without condition refresh).
- **SDS-CMP-132** (FDS-CMP-06.4) If ConditionRefresh of SDS-CMP-69 fails with BadNotSupported, BadNotImplemented, BadMethodInvalid, or BadNodeIdUnknown, then `OpcUaLog.ConditionRefreshNotSupported` shall log a Warning with `{DeviceName}` and `{StatusCode}`, and the session continues.
- **SDS-CMP-133** (FDS-CMP-06.5) If ConditionRefresh of SDS-CMP-69 fails with any other status or exception, then `CompanionSession` shall log an Error with `{DeviceName}` and `{StatusCode}` before the connection ends as SDS-CMP-131 states.
- **SDS-CMP-131** (FDS-CMP-06.5) Because event items are added after the first discovery, outside `ConnectAsync`, a failure of SDS-CMP-133 shall complete `OpcUaConnection.Completion` as a lost connection does (SDS-OPC-42).
- **SDS-CMP-129** (FDS-CMP-05.9) `OnEventDataNotificationAsync` shall wrap the mapping and queueing of each event in try/catch, log an Error with `OpcUaLog.EventDropped` [PROPOSED], and drop that event without throwing.
- **SDS-CMP-130** (FDS-CMP-05.1) `CompanionSession` shall add the event items where it adds the model change items, on the existing `ISubscription`.
- **SDS-CMP-137** (FDS-CMP-06.5, 05.12) `CompanionSession` shall receive a `PublishEvent` delegate and an `onFailed` callback, like the discovery publish callback of SDS-OPC-376.
- **SDS-CMP-138** (FDS-CMP-05.24) A client-side refusal of an event item shall be logged by SDS-CMP-127 with `StatusCodes.Bad` as its status.
- ~~**SDS-CMP-134**~~ Replaced by SDS-CMP-180 (owner decision 2026-12-22, ADR-0004).
- **SDS-CMP-135** (FDS-CMP-05.13) `EventTypeName` shall be the BrowseName from `INodeCache.GetNodeAsync`, with the subtype check by `INodeCache.IsTypeOfAsync`, both off the SDK callback thread.

Event store write (ADR-0004, shared library `Scada.EventStore` of [event-history.sds.md](../../../Scada.EventService/docs/specs/event-history.sds.md) SDS-EVT-23)

- **SDS-CMP-177** (FDS-CMP-05.12, 06.6) `OnEventDataNotificationAsync` shall map each event of a requested type, including the event types of each listed facet (SDS-CMP-101), to one `EventRecord` and ignore every other type.
- **SDS-CMP-178** (FDS-CMP-05.13) The mapping shall set `DeviceId` to `Device.Id`, `Kind` to `EventKind.Device`, `EventId` to the Base64 of the EventId field, and `DeviceTime` to the Time field in UTC.
- **SDS-CMP-179** (FDS-CMP-05.13) The mapping shall set `EventType` to the `nsu=` string, `EventTypeName` as SDS-CMP-135 states, `Severity`, `Message`, and `SourceName` from the fields, and `ConditionId` to the `nsu=` string of the condition `NodeId` of SDS-CMP-62.
- **SDS-CMP-180** (FDS-CMP-05.14) `CompanionSession` shall pass received events in arrival order through one unbounded `Channel<T>` to one task that maps them into the `EventQueue`, completing it at session end.
- ~~**SDS-CMP-181** (FDS-CMP-05.15) `OpcUaDeviceWorker` shall own one `EventQueue` [PROPOSED] per device for its lifetime, so queued records survive the end of a session.~~ Replaced by SDS-CMP-194 (2026-12-22, built as a host singleton).
- **SDS-CMP-194** (FDS-CMP-05.15) The host shall register one `EventQueue` singleton as a hosted service and pass it to `OpcUaDeviceWorker`, so queued records survive the end of a session.
- **SDS-CMP-182** (FDS-CMP-05.16, 05.18) `EventQueue` shall hold a `Channel.CreateBounded<EventRecord>` of constant `EventQueue.Capacity` of 10,000 with `BoundedChannelFullMode.DropOldest`, as `TagValuePipeline` builds the value channel.
- **SDS-CMP-183** (FDS-CMP-05.12) One loop task of `EventQueue` shall read up to `PublishingOptions.MaxBatchSize` records with `TryRead` and pass them to `IEventStoreWriter.WriteAsync` with the stopping token.
- **SDS-CMP-184** (FDS-CMP-05.14, 05.15) If `IEventStoreWriter.WriteAsync` throws, then the loop shall keep that batch, wait `BrokerConnection.RetryDelay` of 5000 ms, and write the same batch again before it reads more.
- **SDS-CMP-185** (FDS-CMP-05.17) `EventQueue` shall pass an `itemDropped` callback to `Channel.CreateBounded` that increments an episode drop counter with `Interlocked.Increment`, as SDS-OPC-227 does.
- **SDS-CMP-186** (FDS-CMP-05.17) When its increment takes the episode drop counter from 0 to 1, the callback shall log `OpcUaLog.EventQueueOverflowStarted` [PROPOSED] (EventId 32) at Warning with `{DeviceName}`, and log nothing above 1.
- **SDS-CMP-187** (FDS-CMP-05.17) When at most half full after a write or read, `EventQueue` shall reset a non-zero counter and log `OpcUaLog.EventQueueOverflowEnded` [PROPOSED] (EventId 33, Warning) with device name and count.
- **SDS-CMP-188** (FDS-CMP-05.17) `OpcUaDeviceWorker` shall set `EventQueue.DeviceName` to `Device.Name` after each configuration load, as SDS-OPC-233 does for `TagValuePipeline`.
- **SDS-CMP-189** (FDS-CMP-05.12) `NpgsqlEventStoreWriter` shall be registered as singleton `IEventStoreWriter` in the service `Program`, with the connection string of `ConnectionStrings:EventStore` [PROPOSED] from environment or user secrets, never `appsettings`.
- **SDS-CMP-190** (FDS-CMP-05.12) The service shall no longer contain `EventMessagePublisher`, `EventMessage`, or any use of exchange `scada.device-events`.
- **SDS-CMP-191** (FDS-CMP-05.12) The service project shall reference project `Scada.EventStore` [PROPOSED].
- **SDS-CMP-192** (FDS-CMP-05.19) On each `IEventStoreWriter.WriteAsync` exception, the loop of SDS-CMP-184 shall log `OpcUaLog.EventStoreWriteFailed` [PROPOSED] (EventId 34, Warning) with `{DeviceName}` and the exception, before the retry delay.
- **SDS-CMP-193** (FDS-CMP-05.12) If `ConnectionStrings:EventStore` is missing or empty at start-up, then the host shall throw `InvalidOperationException` naming that key, as SDS-EVT-40 does.

Alarm store write (ADR-0004 sections 3 and 4, shared library `Scada.EventStore` of [alarm-state.sds.md](../../../Scada.AlarmService/docs/specs/alarm-state.sds.md) SDS-ALM-40 to 47)

- **SDS-CMP-195** (FDS-CMP-06.7) `CompanionSession.HandleEventAsync` shall map each received event that has a condition `NodeId` to one `AlarmRecord` [PROPOSED] and pass it to the `PublishAlarm` delegate.
- **SDS-CMP-196** (FDS-CMP-06.8) `CompanionSession.CreateAlarmRecord` shall copy every property of the `EventRecord` of SDS-CMP-178 and 179 except `IsAlarm` and `Fields`, with `ConditionId` as the alarm identity, and add `Active`.
- **SDS-CMP-197** (FDS-CMP-06.8) `Active` shall be the ActiveState/Id field when it is a `bool`, otherwise the Retain field (default of FDS Q-05, open).
- **SDS-CMP-198** (FDS-CMP-06.8) If neither of those fields is a `bool`, then `CreateAlarmRecord` shall throw `InvalidOperationException`, which SDS-CMP-129 logs with `OpcUaLog.EventDropped` (default of FDS Q-05, open).
- **SDS-CMP-199** (FDS-CMP-06.8) `EventFilterFactory` shall add the select clauses ActiveState/Id of AlarmConditionType as `ActiveStateIdField` 7 and Retain of ConditionType as `RetainField` 8, after that of SDS-CMP-62 (default of FDS Q-05, open).
- **SDS-CMP-200** (FDS-CMP-06.14) `HandleEventAsync` shall pass the event record to `PublishEvent` before it maps the alarm record, so a failed alarm mapping leaves the event record queued.
- **SDS-CMP-201** (FDS-CMP-06.7) `PublishAlarm` [PROPOSED] (`Messaging/PublishAlarm.cs`) shall be the delegate `ValueTask (AlarmRecord, CancellationToken)`, passed to `OpcUaConnection` and `CompanionSession` as `PublishEvent` is (SDS-CMP-137).
- **SDS-CMP-202** (FDS-CMP-06.9, 06.10, 06.12) `RecordQueue<TRecord>` shall be a public abstract `BackgroundService` with the logic of SDS-CMP-182 to 187, taking capacity, batch size, and `TimeProvider` in a `private protected` constructor.
- **SDS-CMP-222** (FDS-CMP-06.9, 06.10, 06.12) `RecordQueue<TRecord>` shall declare `WriteAsync` and the log calls for overflow start, overflow end, and write failure as `private protected abstract` members.
- **SDS-CMP-203** (FDS-CMP-06.9, 06.14) `RecordQueue<TRecord>` shall offer `internal void Enqueue(TRecord)` that never waits, which `EnqueueAsync` calls and the System alarm writer of SDS-OPC-383 calls.
- **SDS-CMP-204** (FDS-CMP-05.15, 05.16, 05.17, 05.18, 05.19) `EventQueue` shall derive from `RecordQueue<EventRecord>` with its capacity of 10,000, keeping constructor, log entries 32 to 34, and behaviour of SDS-CMP-182 to 188 and 192 unchanged.
- **SDS-CMP-205** (FDS-CMP-06.9, 06.10, 06.12) `AlarmQueue` [PROPOSED] shall derive from `RecordQueue<AlarmRecord>` with its own constant `Capacity` of 10,000 and write with `IAlarmStoreWriter.WriteAsync` (FDS Q-06 resolved).
- **SDS-CMP-206** (FDS-CMP-06.11) `AlarmQueue` shall log overflow episodes with `OpcUaLog.AlarmQueueOverflowStarted` (EventId 35) and `AlarmQueueOverflowEnded` (EventId 36), both [PROPOSED] at Warning, on the episode rules of SDS-CMP-185 to 187.
- **SDS-CMP-207** (FDS-CMP-06.13) On each failed `IAlarmStoreWriter.WriteAsync`, `AlarmQueue` shall log `OpcUaLog.AlarmStoreWriteFailed` [PROPOSED] (EventId 37, Warning) with `{DeviceName}` and the exception, before the retry delay.
- **SDS-CMP-208** (FDS-CMP-06.14) `EventQueue` and `AlarmQueue` shall each run their own channel and loop task, so a failing or slow write of one never delays the other.
- **SDS-CMP-209** (FDS-CMP-06.11, 06.13) `OpcUaDeviceWorker` shall set `AlarmQueue.DeviceName` to `Device.Name` after each configuration load, as SDS-CMP-188 does for `EventQueue`.
- **SDS-CMP-210** (FDS-CMP-06.9) The host shall register one `AlarmQueue` singleton as a hosted service and pass it to `OpcUaDeviceWorker`, as SDS-CMP-194 does for `EventQueue`.
- **SDS-CMP-211** (FDS-CMP-06.7) The host shall register `PublishAlarm` as `AlarmQueue.EnqueueAsync`, as it registers `PublishEvent` for `EventQueue`.
- **SDS-CMP-212** (FDS-CMP-06.7) The host shall register a keyed singleton `NpgsqlDataSource` with key `AlarmStore` on `ConnectionStrings:AlarmStore` [PROPOSED] from environment or user secrets, never `appsettings`.
- **SDS-CMP-213** (FDS-CMP-06.7) The host shall register `NpgsqlAlarmStoreWriter` [PROPOSED] as singleton `IAlarmStoreWriter` [PROPOSED] on the keyed data source, leaving the unkeyed data source of SDS-CMP-189 to the Event store.
- **SDS-CMP-214** (FDS-CMP-06.7) If `ConnectionStrings:AlarmStore` is missing or empty at start-up, then the host shall throw `InvalidOperationException` naming that key, as SDS-CMP-193 does.

Alarm flag of the event record (ADR-0005)

- **SDS-CMP-215** (FDS-CMP-06.15) `CompanionSession.CreateEventRecord` shall set `EventRecord.IsAlarm` [PROPOSED] to true when the condition `NodeId` field of the event is set.
- **SDS-CMP-216** (FDS-CMP-05.20) `CompanionSession.CreateEventRecord` shall set `EventRecord.IsAlarm` to false when the condition `NodeId` field of the event is not set.

Event-type-specific fields (ADR-0007, `EventRecord.Fields` of SDS-EVT-61 in [event-history.sds.md](../../../Scada.EventService/docs/specs/event-history.sds.md))

- **SDS-CMP-228** (FDS-CMP-05.21) `CompanionProfile.EventFields` [PROPOSED] shall be a list of `ProfileEventField(TypeDefinition, BrowsePath)` [PROPOSED], the fields that a profile SDS names in a known event type.
- **SDS-CMP-229** (FDS-CMP-05.21) `CompanionProfile.FieldBaseTypes` [PROPOSED] shall be a list of event types whose machine-specific subtypes have their declared fields selected.
- **SDS-CMP-230** (FDS-CMP-05.21) `DiscoveryResult` shall get an init member `EventFields` [PROPOSED], a list of `EventFieldInfo(TypeDefinition, BrowsePath, Kind)` [PROPOSED] with `Kind` as `ValueKind?`, empty by default.
- **SDS-CMP-231** (FDS-CMP-05.21) `InterfaceDiscovery` shall resolve each `ProfileEventField` with `TranslateBrowsePathsToNodeIdsAsync` from its `TypeDefinition` and read `Kind` with `NodeReader.ReadValueKindAsync` on the declaration node.
- **SDS-CMP-232** (FDS-CMP-05.21) If a `ProfileEventField` does not resolve, then `InterfaceDiscovery` shall throw an `InvalidOperationException` naming the type and the path, which fails the discovery as SDS-CMP-42 logs it.
- **SDS-CMP-233** (FDS-CMP-05.21) `InterfaceDiscovery` shall list the `HasProperty` and `HasComponent` variable children declared on the `HasSubtype` descendant itself, not nested or inherited, of a `FieldBaseTypes` entry as `EventFieldInfo`.
- **SDS-CMP-234** (FDS-CMP-05.21) `EventFilterFactory.Create` shall add one select clause per `EventFieldInfo`, in list order from `FirstEventField` [PROPOSED] 10, with the `TypeDefinition` and the `BrowsePath`.
- **SDS-CMP-235** (FDS-CMP-05.21) `CompanionSession` shall keep the `EventFieldInfo` list of its filter and only append entries that a repeated discovery finds, so earlier indexes stay valid.
- **SDS-CMP-236** (FDS-CMP-05.21) `CompanionSession.CreateEventRecord` shall take the `EventFieldInfo` list and build a `JsonObject` with one member per non-null selected field, named by the `Name`s of its `BrowsePath` joined with `/`.
- **SDS-CMP-237** (FDS-CMP-05.21) `CreateEventRecord` shall convert each member value with `TagValueConverter.TryConvert(Variant, DataType.Json, Kind, out result)`, so an Enumeration is `{ "value", "name" }` and arrays and structures are JSON (ADR-0002).
- **SDS-CMP-238** (FDS-CMP-05.22, 05.23) If the conversion of a selected field fails, then `CreateEventRecord` shall leave that member out of `Fields` and still return the event record, so the alarm record is still written.
- **SDS-CMP-255** (FDS-CMP-05.22, 05.23) `OpcUaLog.EventFieldNotConverted` [PROPOSED] shall log a Warning with `{DeviceName}`, `{EventType}`, and `{Field}` for each field left out by SDS-CMP-238.
- **SDS-CMP-239** (FDS-CMP-05.21) `CreateEventRecord` shall set `EventRecord.Fields` to `JsonObject.ToJsonString()`, and to null when the object has no member.
- **SDS-CMP-240** (FDS-CMP-05.21) A second non-null value for one member name shall make `JsonObject.Add` throw, which SDS-CMP-129 logs with `OpcUaLog.EventDropped`.

Model change in the event item (SDS-CMP-39)

- **SDS-CMP-241** (FDS-CMP-03.6) `EventFilterFactory` shall add the select clause Changes of GeneralModelChangeEventType as `ChangesField` [PROPOSED] 9, after `RetainField`, and keep it out of `Fields`.
- **SDS-CMP-242** (FDS-CMP-03.6) When an event item event has EventType GeneralModelChangeEventType, `CompanionSession.OnEvent` shall apply SDS-CMP-36 to the value at `ChangesField`, before it queues the event.

End-to-end test of the stores (rig in `tests/Scada.OpcUaDeviceService.IntegrationTests`)

- ~~**SDS-CMP-217** (FDS-CMP-06.7, 06.8, 06.15, 05.20) An integration test [PROPOSED] shall run the service on an OPC PLC with an active alarm condition and assert one `alarm_events` row with `active` true and one `events` row with `is_alarm` true.~~ Postponed to the backlog: OPC PLC has no Euromap77 Interface (owner decision 2026-12-23, Q-06).
- ~~**SDS-CMP-218** (FDS-CMP-06.7, 06.8) The test shall start its own OPC PLC with option `--alm` [PROPOSED] through the `StartOwnOpcPlcAsync` overload of `RigFixture` that takes `extraOptions` (see Q-06).~~ Postponed to the backlog: OPC PLC has no Euromap77 Interface (owner decision 2026-12-23, Q-06).
- **SDS-CMP-219** (FDS-CMP-06.7, 06.8) `RigFixture` shall start one PostgreSQL container [PROPOSED] on the rig network with the pinned image `TestImages.PostgreSql` [PROPOSED], using NuGet package `Testcontainers.PostgreSql` 4.17.0 [PROPOSED].
- **SDS-CMP-220** (FDS-CMP-06.7, 06.8) `RigFixture` shall run `001-events.sql` and `001-alarm-events.sql`, linked into the test output from the EventService and the AlarmService, in that one database, and add a DEFAULT partition to `events` and `alarm_events`.
- **SDS-CMP-221** (FDS-CMP-06.7, 06.8) `RigFixture` shall expose `StoresConnectionString` and `NetworkStoresConnectionString` [PROPOSED] for the PostgreSQL container.
- **SDS-CMP-223** (FDS-CMP-06.7, 06.8) `ServiceUnderTest`, `ServiceContainer`, and `OpcUaConnectionIntegrationTests` shall set these as both store connection strings in place of the `.invalid` hosts.
- **SDS-CMP-243** (FDS-CMP-06.7, 06.8, 06.15, 05.20) `AlarmEndToEndTests` [PROPOSED] in `SystemTests/AlarmEndToEndTests.cs` shall run the service against `CompanionTestServer` and assert one `alarm_events` row with `active` true and one `events` row with `is_alarm` true.
- **SDS-CMP-256** (FDS-CMP-06.7, 06.8) `AlarmEndToEndTests` shall count only rows of its device id with kind Device.
- **SDS-CMP-244** (FDS-CMP-06.7, 06.8) `CompanionTestServer` [PROPOSED] in `Rig/CompanionTestServer.cs` shall run an OPC UA server inside the test process on a free local port with security mode None, started and disposed by the test.
- **SDS-CMP-245** (FDS-CMP-06.7, 06.8) The test project shall reference NuGet package `OPCFoundation.NetStandard.Opc.Ua.Server` [PROPOSED] 2.0.3, the version of the client package, for `CompanionTestServer`.
- **SDS-CMP-246** (FDS-CMP-06.7, 06.8) `CompanionTestServer` shall import the NodeSet2 files of DI, OPC 40083, and OPC 40077 from `Rig/NodeSets/` [PROPOSED] into a `CustomNodeManager2` subclass, with each file copied to the test output.
- **SDS-CMP-247** (FDS-CMP-06.7, 06.8) `Rig/NodeSets/` shall hold unmodified UA-Nodeset files: DI, Plastics and Rubber General Types, IMM to MES, and only the files their `RequiredModel` entries name.
- **SDS-CMP-248** (FDS-CMP-06.7, 06.8) `CompanionTestServer` shall create one IMM_MES_InterfaceType instance below the DeviceSet object, with the EventNotifier attribute set to SubscribeToEvents.
- **SDS-CMP-249** (FDS-CMP-06.7, 06.8) `CompanionTestServer` shall create one `AlarmConditionState` of type HelpOffNormalAlarmType with that Interface as its notifier through `AddNotifier`.
- **SDS-CMP-250** (FDS-CMP-06.7, 06.8) `CompanionTestServer.ActivateAlarm` [PROPOSED] shall set the active state and Retain of the condition to true and call `ReportEvent`, which the test calls before the service starts.
- **SDS-CMP-251** (FDS-CMP-06.7, 06.8) `TestDeviceConfiguration` and `ServiceUnderTest` shall let the test set `InterfaceProfile` to `Euromap77` and the endpoint URL to that of `CompanionTestServer`.

### Method calls [phase 3]

- **SDS-CMP-70** (FDS-CMP-07.9) `MethodCallConsumer` shall consume `MethodCallRequest` from queue `scada.device.{Device:Id}.call`, declared non-durable and exclusive, and reply to `ReplyTo` with the request's `CorrelationId`.
- **SDS-CMP-71** (FDS-CMP-07.10) `MethodCallConsumer` shall acknowledge each request on receipt and never requeue it, as SDS-OPC-121.
- **SDS-CMP-72** (FDS-CMP-07.1) `MethodCallHandler` shall make the Method call with `ISession.CallAsync` and one `CallMethodRequest`, whose method and object come from the browse path resolution of SDS-CMP-20.
- **SDS-CMP-73** (FDS-CMP-07.13) `MethodCallRequest` shall name the target object by browse path under the Interface and the method by BrowseName, with no list of allowed methods in `MethodCallHandler`.
- **SDS-CMP-74** (FDS-CMP-07.2) `ArgumentConverter` shall read the InputArguments property of the method and convert each JSON argument to a `Variant` by `Argument.DataType` and `ValueRank`.
- **SDS-CMP-75** (FDS-CMP-07.2) `ArgumentConverter` shall accept as input the JSON shapes that SDS-CMP-45 to 53 publish.
- **SDS-CMP-76** (FDS-CMP-07.7) `ArgumentConverter` shall build a Structure value as an `ExtensionObject` of the `IEncodeable` type that `ComplexTypeSystem` registered for the argument data type.
- **SDS-CMP-260** (FDS-CMP-07.7) `ArgumentConverter` shall look up the registered type of SDS-CMP-76 by the namespace URI of the argument data type, not by its namespace index.
- **SDS-CMP-262** (FDS-CMP-07.7) `ArgumentConverter` shall build a `TimeZoneDataType` from the members `Offset` and `DaylightSavingInOffset`, because this standard type is no `IStructure`, and fail when one is missing or has another data type.
- **SDS-CMP-263** (FDS-CMP-03.24, 07.7) Unit tests shall assert the variables of SDS-CMP-261 with their addresses, and the conversion and refusals of SDS-CMP-262.
- **SDS-CMP-77** (FDS-CMP-07.3) `MethodCallHandler` shall convert `CallMethodResult.OutputArguments` to JSON with the converters of the read path and return them in `outputs`.
- **SDS-CMP-78** (FDS-CMP-07.4) `MethodCallHandler` shall return `CallMethodResult.StatusCode` in `statusCode` with result `ServerStatus`.
- **SDS-CMP-79** (FDS-CMP-07.5) `MethodCallHandler` shall start the call cutoff of each request at its receipt, timed with the injected `TimeProvider`.
- **SDS-CMP-80** (FDS-CMP-07.8) At the call cutoff, `MethodCallHandler` shall call `TryReply` with `OutcomeUnknown`, which does nothing when the server result replied first, as SDS-OPC-190.
- **SDS-CMP-81** (FDS-CMP-07.6) `MethodCallHandler` shall reply `Rejected` with reason `NotConnected` while `OpcUaDeviceWorker.State` is not `Connected`.
- **SDS-CMP-82** (FDS-CMP-07.10) `MethodCallHandler` shall make exactly one `CallAsync` per request with no retry policy, as SDS-OPC-122.
- **SDS-CMP-83** (FDS-CMP-07.5, 07.6, 07.8) The enums shall be `MethodCallResult` `ServerStatus` 0, `Rejected` 1, `OutcomeUnknown` 2, and `MethodCallRejectReason` `NotConnected` 0.
- **SDS-CMP-84** (FDS-CMP-07.11) If the browse path resolution of SDS-CMP-20 does not resolve the method path, then `MethodCallHandler` shall reply `Rejected` with reason `UnknownMethod` and make no `CallAsync`.
- **SDS-CMP-85** (FDS-CMP-07.12) If `ArgumentConverter` cannot convert an input argument, then `MethodCallHandler` shall reply `Rejected` with reason `ConversionFailed` and make no `CallAsync`.
- **SDS-CMP-86** (FDS-CMP-07.11, 07.12) `MethodCallRejectReason` shall also hold `UnknownMethod` 2 and `ConversionFailed` 3, leaving 1 to `FacetMissing` of SDS-EMAP-100.
- **SDS-CMP-140** (FDS-CMP-07.3) `MethodCallHandler` shall return `null` in `outputs` for an output argument that the read-path converters cannot convert.
- **SDS-CMP-141** (FDS-CMP-07.2) `ArgumentConverter` shall keep the default value of a structure field whose JSON member is null.
- **SDS-CMP-142** (FDS-CMP-07.12) `ArgumentConverter` shall fail the conversion of a top-level input that is JSON null.
- **SDS-CMP-143** (FDS-CMP-07.14) When the server's `CallAsync` returns after the call cutoff replied `OutcomeUnknown`, `OpcUaLog.LateCallResult` shall log a Warning with the device, interface, object path, method, and status code.

### File transfer [on hold]

- **SDS-CMP-87** (FDS-CMP-08.1, 08.2) `FileTransferConsumer` shall consume `FileTransferRequest` [PROPOSED] from queue `scada.device.{Device:Id}.file` [PROPOSED], declared non-durable, and reply to `ReplyTo` with the request's `CorrelationId`.
- **SDS-CMP-88** (FDS-CMP-08.1) For a read request, `FileTransferHandler` shall call method GenerateFileForRead of the TemporaryFileTransfer object at `CompanionProfile.ProfileFileObject` through `ISession.CallAsync`.
- **SDS-CMP-89** (FDS-CMP-08.2) For a write request, `FileTransferHandler` shall call method GenerateFileForWrite of the same object through `ISession.CallAsync`.
- **SDS-CMP-90** (FDS-CMP-08.3) A read shall call method Read of the file node with the returned file handle until it returns an empty `ByteString`.
- **SDS-CMP-91** (FDS-CMP-08.4) A write shall call method Write of the file node with the returned file handle for each chunk until the content ends.
- **SDS-CMP-92** (FDS-CMP-08.3, 08.4) `FileTransferHandler.ChunkSize` [PROPOSED] shall be 65536 bytes, which is far below the 1 MiB `MaxByteStringLength` default of the SDK, so one chunk fits one message (see Q-12 of euromap77.sds.md).
- **SDS-CMP-93** (FDS-CMP-08.5) After the last chunk of a read, `FileTransferHandler` shall call method Close of the file node in a `finally` block.
- **SDS-CMP-94** (FDS-CMP-08.5, 08.6) After the last chunk of a write without error, `FileTransferHandler` shall call method CloseAndCommit, which closes the file and commits it.
- **SDS-CMP-95** (FDS-CMP-08.8) If a transfer fails, then `FileTransferHandler` shall call method Close with a token cancelled after 1000 ms, as SDS-OPC-179.
- **SDS-CMP-96** (FDS-CMP-08.7) `FileTransferResponse` [PROPOSED] shall carry `result`, `statusCode` of the last server call, `reason`, and for a read the content.
- **SDS-CMP-97** (FDS-CMP-08.9) `FileTransferHandler` shall make no Read or Write call when the content length of a write or the Size property of a read file is above 104857600 bytes (see Q-09 of euromap77.sds.md).
- **SDS-CMP-98** (FDS-CMP-08.10) For an oversized file, `FileTransferHandler` shall reply `Rejected` with reason `FileTooLarge`.

### Facet-dependent behaviour

- **SDS-CMP-99** (FDS-CMP-10.1, 10.5) `MethodCallHandler` shall reply `Rejected` with reason `FacetMissing` before `CallAsync` when `MissingFacet` of SDS-CMP-227 names a facet for the target object.
- **SDS-CMP-100** (FDS-CMP-10.2) [on hold] `FileTransferHandler` shall reply `Rejected` with reason `FacetMissing` before any call when `CompanionProfile.ProfileFileObject` lies under the object of a facet that the facet set lacks.
- **SDS-CMP-101** (FDS-CMP-10.3) `EventFilterFactory.Create` shall take the facet set and omit the `OfType` elements of the `EventTypes` of each `ProfileFacet` whose `Uri` the facet set lacks.
- **SDS-CMP-102** (FDS-CMP-10.4) `OpcUaLog.FacetMissing` shall log a Warning with `{DeviceName}` and `{Facet}` once per missing facet that has event types, at the first discovery that finds an Interface.
- **SDS-CMP-224** (FDS-CMP-10.1, 10.3, 10.5) `ProfileFacet(Uri, ObjectName, EventTypes)` in `CompanionProfile.cs` shall replace the facet string, with `ObjectName` null for a facet that owns no object.
- **SDS-CMP-252** (FDS-CMP-10.1, 10.3, 10.5) `CompanionProfile.Facets` shall list the `ProfileFacet` values of the profile.
- **SDS-CMP-225** (FDS-CMP-03.5, 10.1, 10.3) `CompanionSession.Facets` shall hold the facet set of the `DiscoveryResult` of the first discovery, written before `AddItems` adds the event items.
- **SDS-CMP-226** (FDS-CMP-10.1, 10.5) `CompanionSession.MissingFacet` shall return the `ProfileFacet` that the first element of a parsed object path names and whose `Uri` `Facets` lacks, comparing a plain name (SDS-CMP-24) by `ObjectName` only, otherwise null.
- **SDS-CMP-254** (FDS-CMP-10.6) If `CompanionSession.Facets` is unset because no discovery has completed, then `MissingFacet` shall treat the facet set as empty, so SDS-CMP-99 rejects a facet method with `FacetMissing`.
- **SDS-CMP-227** (FDS-CMP-10.1, 10.5) `IOpcUaConnection.MissingFacet` shall take the object path elements of SDS-CMP-226, which `OpcUaConnection` forwards to its `CompanionSession`, returning null without one.

### Watchdog [on hold]

- **SDS-CMP-103** (FDS-CMP-12.3) `MethodCallHandler` shall activate the `InterfaceWatchdog` of an Interface when it makes a Good call of `CompanionProfile.WatchdogSetMethod` on it with a watchdog time argument above 0.
- **SDS-CMP-104** (FDS-CMP-12.4) While active, `InterfaceWatchdog` shall keep the watchdog time of the last Good watchdog set call that `MethodCallHandler` made and wait half of it, timed with `TimeProvider`.
- **SDS-CMP-105** (FDS-CMP-12.1) After each wait, `InterfaceWatchdog` shall call `CompanionProfile.WatchdogResetMethod` of the Interface through `ISession.CallAsync`.
- **SDS-CMP-106** (FDS-CMP-12.2) If the watchdog reset call throws or returns a Bad status, then `OpcUaLog.WatchdogResetFailed` [PROPOSED] shall log an Error with `{DeviceName}` and the `StatusCode`.
- **SDS-CMP-107** (FDS-CMP-12.1, 12.5) `CompanionSession` shall stop each `InterfaceWatchdog` through a linked `CancellationToken` when its session ends, so it is not active.
- **SDS-CMP-108** (FDS-CMP-12.6) After a watchdog reset call throws or returns a Bad status, `InterfaceWatchdog` shall stay active and make its next call after the next wait.

## Notes
- **Event store write, owner decisions 2026-12-22:** events still in the session channel of SDS-CMP-180 when a session ends are skipped, because the condition refresh of the next session sends active Conditions again. A batch that always fails blocks the queue of SDS-CMP-184 (accepted risk, made visible by SDS-CMP-192). A severity above 32,767 does not fit `EventRecord.Severity`, so the event is logged and dropped as SDS-CMP-129 states. Event times are UTC (SDS-EVT-43).

- **Alarm store write, owner decision 2026-12-23:** `RecordQueue<TRecord>` is a behaviour-preserving extraction of `EventQueue`. The Alarm queue gets its own log entries 35 to 37, because the messages of entries 32 to 34 name event records. The project already references `Scada.EventStore` (SDS-CMP-191), which holds the alarm types.

- **Test rig stores, owner request 2026-12-23:** the real PostgreSQL of SDS-CMP-219 to 221 also ends the Warning every 5 s that the dummy hosts `event-store.invalid` and `alarm-store.invalid` caused (SDS-CMP-192, 207). The DEFAULT partition exists in the rig only, because the schema scripts create none (SDS-EVT-18, SDS-ALM-12). Tests share the stores and each uses its own device id.

Members of `CompanionProfile` [PROPOSED], on-hold members commented. Names are `(string? NamespaceUri, string Name)`:

```csharp
internal sealed record CompanionProfile(
    ExpandedNodeId DeviceSet, ExpandedNodeId InterfaceType,
    (string? NamespaceUri, string Name) Identification,
    IReadOnlyList<(string? NamespaceUri, string Name)> IdentificationProperties,
    IReadOnlyList<PlaceholderContainer> Containers, IReadOnlyList<ProfileFacet> Facets,
    IReadOnlyList<string> VariableNamespaces,
    IReadOnlyList<ExpandedNodeId> EventTypes,
    IReadOnlyList<ProfileEventField> EventFields, IReadOnlyList<ExpandedNodeId> FieldBaseTypes
    /* on hold: IReadOnlyList<(string?, string)> ProfileFileObject
       on hold: (string?, string) WatchdogSetMethod, WatchdogResetMethod */);
internal sealed record PlaceholderContainer(Name, ExpandedNodeId PlaceholderType, IsPresent?, NestedContainer? Nested);
internal sealed record NestedContainer(Name, ExpandedNodeId Type);
internal sealed record ProfileFacet(string Uri, (string? NamespaceUri, string Name)? ObjectName, IReadOnlyList<ExpandedNodeId> EventTypes);
internal sealed record ProfileEventField(ExpandedNodeId TypeDefinition, IReadOnlyList<(string? NamespaceUri, string Name)> BrowsePath);
```

Event field indexes (SDS-CMP-234, 241): 0 to 8 as built, `ChangesField` 9, extra fields from 10.

Repeated discoveries are serialised per session (SDS-CMP-114), and Interfaces or containers that first appear in a repeated discovery are watched from the next session.

An image byte array is compared by reference, so every image notification is published (accepted risk).

In `EventRecord`, `EventType` and `ConditionId` use `nsu=` for namespace 0 too.

The batch held by the loop of SDS-CMP-184 is outside the channel, so up to `MaxBatchSize` records beyond 10,000 may be in memory (accepted risk, owner decision 2026-12-22).

Rejected event item (SDS-CMP-259): the engineer chooses between removing it from the subscription and leaving it unmonitored, and reports which. A later `ApplyChanges` may retry an item that is left in.

Accepted risks of phase 2: a discovery may still publish once after `End` if the server ignores cancellation, and an event item that never becomes Created means no refresh and no log.

Accepted risk (owner decision 2026-12-21): a `UInt64` value above `long.MaxValue` in a discovery result or tag value is a JSON number that a reader parsing signed 64-bit integers or JavaScript numbers cannot read exactly.

Arrays and structures are designed in [opc-ua-device.sds.md](opc-ua-device.sds.md) for FDS-OPC-14.17 … 14.23. The converters above call that design for them.

## Out of scope

- Everything listed under Out of scope in the FDS.
- Method call inputs of standard structure types without `IStructure`, Variant, Guid, NodeId, QualifiedName, abstract number types, and arrays of more than one dimension — they fail as `ConversionFailed` until a method needs them, owner decision 2026-12-21.
- Alarm acknowledgement, and the schema and reading of the Event store — only the write as `EventRecord` is designed.

`MethodCallRejectReason` value 1 (`FacetMissing`) becomes a member through SDS-EMAP-100 (owner decision 2026-12-23, facets built).

- **Facets and watchdog, owner decision 2026-12-23:** facet behaviour (SDS-CMP-99, 101, 102) is built, file transfer (SDS-CMP-100) and the watchdog (SDS-CMP-103 to 108) are on hold. The Event store write of `Fields` (SDS-CMP-236 to 240) is built.
- **End-to-end test:** `ActivateAlarm` runs before the service starts, so the ConditionRefresh of SDS-CMP-69 delivers the condition and the test has no race with the event item.

Accepted risks of phase 3 (owner decision 2026-12-21): the call queue stays declared while a device is Misconfigured, a LocalizedText input loses its locale, and a request whose path resolution or input conversion takes longer than the call cutoff is replied `OutcomeUnknown` although no call was made. A shutdown event of the closed call connection may cause one extra channel restart after reactivation, and a request in progress when `MethodCallHandler` is disposed may still try its `OutcomeUnknown` reply, skipped once the channel is closed.

## Open questions

- **Q-01** [on hold] [RAISE TO FDS] @ivu — Moved from SDS-EMAP Q-07. On hold since 2026-12-20 with file transfer. Who sends a file transfer request, what names the dataset, and how does the content travel? Default: TagService, `immName` and `dataset` in the body, content as Base64 in the body.

- ~~**Q-02**~~ Resolved 2026-12-22 (owner): withdrawn with the Discover command (owner decision 2026-12-22).
- ~~**Q-03**~~ Resolved 2026-12-22 (owner): variables below sub-objects count, SDS-CMP-165, 166.
- ~~**Q-04**~~ Resolved 2026-12-22 (owner): a variable whose DataType cannot be read is left out.
- ~~**Q-05**~~ Resolved 2026-12-22 (owner): a string, SDS-CMP-163, 168.
- ~~**Q-06**~~ Resolved in 0.15.1: the end-to-end test is postponed to the backlog, SDS-CMP-217 and 218 struck (owner decision 2026-12-23).
- ~~**Q-07**~~ Resolved 2026-12-23 (owner): empty facet set before the first discovery, SDS-CMP-254.
- ~~**Q-08**~~ Resolved 2026-12-23 (owner): a null field is left out of `fields`, SDS-CMP-236, 239.
- ~~**Q-09**~~ Resolved 2026-12-23 (owner): only variables declared on the subtype itself, SDS-CMP-233.
- ~~**Q-10**~~ Resolved 2026-12-23 (owner): `Changes` is not stored in `fields`, SDS-CMP-241.
- ~~**Q-11**~~ Resolved 2026-12-23 (owner): rows counted for the device id and kind Device, SDS-CMP-243.

## Changelog
- 0.20.0 2026-12-26 @ivu — FDS 0.18.0: Message and Severity (261), TimeZoneDataType input (262), tests (263).

- 0.19.1 2026-12-26 @ivu — Owner decision 2026-12-26: structure type found by namespace URI (new 260).
- 0.19.0 2026-12-25 @ivu — Owner decision 2026-12-25 (FDS-CMP-05.24): rejected event item keeps the session (new 259; 127, 131, 137, 138 edited).
- 0.18.0 2026-12-25 @ivu — Owner decision 2026-12-25 (FDS-CMP-03.23): discovery lists properties in Variable list namespaces (new 257, 258), 167 struck.
- 0.17.1 2026-12-24 @ivu — Owner decisions: facet event types requested (177), missing-facet log per facet at Warning (102), facet gate matches a plain name by name (226), `[PROPOSED]` dropped on built facet names (102, 224, 225, 226, 227).
- 0.17.0 2026-12-23 @ivu — Owner decisions: facet read fails discovery (new 253), facet call before facets read rejected (new 254), unconvertible event field left out (238 edited, new 255), Q-07 to Q-11 resolved (226, 233, 236, 239, 241, 243 edited). Line rules: 243 split into 243 and 256, 253 shortened.
- 0.16.0 2026-12-23 @ivu — Owner decisions 2026-12-23: facets built (99, 101, 102 live, 100 on hold, new 224 to 227), watchdog on hold, 39 built (new 241, 242), event fields (new 228 to 240, 196 and 35 edited), end-to-end test (new 243 to 251), Q-07 to Q-11. Line rules: 224 split into 224 and 252, 247 shortened.
- 0.15.1 2026-12-23 @ivu — Owner decision 2026-12-23: Q-06 resolved, end-to-end test postponed to the backlog (217, 218 struck), 205 no longer cites Q-06 as open.
- 0.15.0 2026-12-23 @ivu — FDS 05.20, 06.15 (ADR-0005): new SDS-CMP-215, 216 (alarm flag), 217 to 221 and 223 (end-to-end test, PostgreSQL rig), 222 (abstract members), Q-06. Reworded to the code: 196 (not IsAlarm), 202.
- 0.14.0 2026-12-23 @ivu — FDS 0.12.0 (06.7 to 06.14): alarm change records into the Alarm store, new SDS-CMP-195 to 214 (mapping, `RecordQueue<TRecord>`, `AlarmQueue`, DI), Terms and Notes.
- 0.13.0 2026-12-22 @ivu — Owner decisions 2026-12-22: start-up check of the Event store connection string (193), session-end skip and blocking batch recorded in Notes, UTC only. SDS-CMP-194 replaces 181 (host singleton).

- 0.1.0 2026-12-21 @ivu — Created from euromap77.sds.md 0.11.0 (owner decision: generic companion interfaces), SDS-EMAP lines moved to SDS-CMP-01 … 108 and renamed classes.
- 0.2.0 2026-12-21 @ivu — Owner decisions, architecture review: discovery wire group per ADR-0002 amendment 11 (120 … 124), stored NodeId (15, 16 replaced by 109, 110), DiIds (111, 112), one gate (38 replaced by 114, 115), session end and resolution failure (116, 117, 42), session lifecycle (118, 119), facet URIs (35, Notes), leftovers.
- 0.3.0 2026-12-21 @ivu — Implementation details from the architecture-review runs, owner decision 2026-12-21 (Connection-loss failure term, 05, 116, 117, 118, 119, 122, `[PROPOSED]` dropped on built items).
- 0.4.0 2026-12-21 @ivu — Owner decision, phase 2 minimum (log and throw): 64, 65, 68 replaced by 125 … 127, new 128 … 130, 39 and 61 deferred, `EventTypes` in the Notes.
- 0.5.0 2026-12-21 @ivu — Owner decisions: 128 replaced by 132, 133 (06.4, 06.5), event order 134, 135, neutral 42, wording of 59, 69, 127, 130, 131, accepted risks in the Notes.
- 0.6.0 2026-12-21 @ivu — Owner decision: 32 narrowed to other integer types, new 139 maps UInt64 properties to `DataType.UInt64`.
- 0.7.0 2026-12-21 @ivu — Owner decisions for phase 3: 73 moved from phase 4 to phase 3, queue of 70 exclusive as the write queue, wire contract in ADR-0002 amendment 13.
- 0.8.0 2026-12-21 @ivu — Owner decisions (phase 3 review): 07 reworded (activate), new 140 to 143, Out-of-scope input types, Notes on `FacetMissing` and accepted risks, `[PROPOSED]` dropped on built items.
- 0.8.1 2026-12-22 @ivu — Owner decisions (phase 3 checkpoint): 143 adds the object path, two more accepted risks in Notes.
- 0.9.0 2026-12-22 @ivu — Owner decisions 2026-12-22: new 144 to 154 (Discover command, Automatic discovery), 155 to 161 (Variable list by namespace), 162 to 164 (variables on the wire), Q-02 to Q-05.
- 0.9.1 2026-12-22 @ivu — Owner decisions: Q-02 to Q-05 resolved, 156 replaced by 165, new 166 to 168 (paths, no properties, arrays), 01 names the `Scada.Messaging` enum, 144, 145, 151 as built, `[PROPOSED]` dropped on 144 to 154.
- 0.9.2 2026-12-22 @ivu — Aligned with the build: 120, 123, 162 (path `src/Scada.Messaging`, init member), 158 (ValueRank read, unreadable variable left out), 163 (`session.TypeTree`), 165 (Containers by name), `[PROPOSED]` dropped on 155 … 162.
- 0.10.0 2026-12-22 @ivu — Owner decisions: discovery is always automatic, 144 to 154 struck (151 replaced by 172), new 169 (depth 10), 170 (unreadable data type), 171 (first discovery fails), Q-02 reworded.
- 0.11.0 2026-12-22 @ivu — Owner decision 2026-12-22: Reconnect on failed discovery (173 to 176 replace 171).
- 0.12.0 2026-12-22 @ivu — For FDS 0.10.1 (ADR-0004): 61, 63, 66, 125, 126, 134 struck, 60, 129, 130, 135, 137 re-cited, new 177 to 190 (Event store write, `EventQueue`).
- 0.12.1 2026-12-22 @ivu — For FDS 0.11.0 (owner decisions): new 192 (Warning log per failed write, FDS-CMP-05.19), batch-in-memory risk accepted in Notes.
