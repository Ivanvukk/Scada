---
title: OPC UA device service
level: SDS
area: OPC
project: Scada.OpcUaDeviceService
parents: [opc-ua-device.fds.md]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-10
---

# OPC UA device service — Software Design

FDS 0.5.0 ([opc-ua-device.fds.md](opc-ua-device.fds.md)) is implemented as a .NET 10 hosted service in the `Scada.OpcUaDeviceService` namespaces (root, `Configuration`, `OpcUa`, `Processing`, `Messaging`) on OPC Foundation client SDK 2.0.3, using the `Scada.Domain` device and tag types.

## Terms

- **Attempt start:** the start of `OpcUaConnection.ConnectAsync`, or of one reconnect attempt inside `ManagedSession` (see Q-20).
- **Failure path:** the `OpcUaDeviceWorker` branch of SDS-OPC-41 that runs when `ConnectAsync` throws or `OpcUaConnection.Completion` completes.
- **Retry delay** [PROPOSED]**:** the worker's wait before loading the configuration again after a load or validation failure (SDS-OPC-133, 134, 184).
- **Command override** [PROPOSED]**:** the last start command (start override) or stop command (stop override) received since process start, held in memory by `OpcUaDeviceWorker`.
- **Last server contact:** as in the FDS, held in `OpcUaConnection.LastServerContact` [PROPOSED].
- **Bad publication:** one `TagValueChanged` with `Quality.Bad` and a `null` value per active tag, written by `TagValuePipeline.PublishAllBadAsync` [PROPOSED].
- **Tag-error path:** `TagValuePipeline.PublishTagErrorAsync` [PROPOSED] (SDS-OPC-74).
- **Per-tag add routine:** `OpcUaConnection.AddTagAsync` [PROPOSED] (SDS-OPC-185).
- **Queued value:** one `QueuedTagValue` [PROPOSED] (`Processing/`), holding a ready-to-publish `TagValueChanged` and the UTC `ReceivedAt` of its notification.
- **Value channel:** the bounded `Channel<QueuedTagValue>` [PROPOSED] from `OnDataChangeNotificationAsync` to the value reader.
- **Value reader, Bad reader:** the two reader tasks of `TagValuePipeline`, one for the value channel and one for the priority channel.
- **Reply deadline:** 4500 ms after the receipt of a write request.
- **Credential item:** one of `CredentialId`, the credential itself, `UserName`, `Password`, or `CertificatePath`.

## Design

### Configuration loading

- **SDS-OPC-01** (FDS-OPC-01.1) `OpcUaDeviceWorker.ExecuteAsync` shall call `IDeviceConfigurationProvider.GetConfigurationAsync` before the first connection attempt.
- **SDS-OPC-02** (FDS-OPC-01.2) `ManagementServiceConfigurationProvider` [PROPOSED] shall implement `IDeviceConfigurationProvider` with a typed `HttpClient` calling `GET /api/devices/{id}/configuration` [PROPOSED] on `ManagementService:BaseUrl` [PROPOSED] over HTTPS.
- **SDS-OPC-03** (FDS-OPC-01.2) The served device id shall come from config key `Device:Id` [PROPOSED], set per container by environment variable `Device__Id`.
- **SDS-OPC-04** (FDS-OPC-01.2) `Program` shall register `ManagementServiceConfigurationProvider` outside Development and `AppSettingsDeviceConfigurationProvider` only in Development (see FDS Q-03).
- **SDS-OPC-05** (FDS-OPC-01.3) `OpcUaDeviceWorker` shall treat a `Device.DeviceType` other than `DeviceType.OpcUa` as a configuration failure that creates no `OpcUaConnection` (see FDS Q-04 and SDS Q-02).
- **SDS-OPC-06** (FDS-OPC-01.4) While `Device.IsEnabled` is false and the command override is not a start override, `OpcUaDeviceWorker` shall wait on its command channel without creating an `OpcUaConnection` (see FDS Q-26 and SDS Q-24).
- **SDS-OPC-07** (FDS-OPC-01.5) `OpcUaDeviceWorker` shall pass to `OpcUaConnection` only tags with `Tag.IsEnabled` true and `Tag.TagType` `Input` or `Output`.

### Settings validation

- **SDS-OPC-08** (FDS-OPC-02.1, 02.3, 02.4) `OpcUaSettings.Validate` shall keep its checks of the `EndpointUrl` scheme, `PublishingInterval` > 0, and `SessionTimeout` > 0.
- **SDS-OPC-09** (FDS-OPC-02.2) `OpcUaSettings.Validate` shall add an error when `SecurityMode` is not a defined `OpcUaSecurityMode` value.
- **SDS-OPC-10** (FDS-OPC-02.6) `OpcUaDeviceValidator` [PROPOSED] (`Configuration/OpcUaDeviceValidator.cs`) shall turn the `InvalidOperationException` of `DeviceSettingsSerializer.Deserialize<OpcUaSettings>` into a validation error.
- **SDS-OPC-11** (FDS-OPC-02.7) `OpcUaDeviceValidator` shall add an error when `Device.ReconnectPeriod` is ≤ 0.
- **SDS-OPC-12** (FDS-OPC-02.8) `OpcUaDeviceValidator` shall add an error when `Device.Authentication` is not a defined `DeviceAuthentication` value.
- **SDS-OPC-13** (FDS-OPC-02.5) `OpcUaDeviceValidator.Validate` [PROPOSED] shall return the `Device` errors and every `OpcUaSettings.Validate` error in one list.
- **SDS-OPC-14** (FDS-OPC-02.5) `OpcUaDeviceWorker` shall write one Error log entry per validation error with `{DeviceName}` and `{ValidationError}` (see FDS Q-05).
- **SDS-OPC-15** (FDS-OPC-02.9, 02.10) `AddTagAsync` shall route a tag with `Tag.ScanRate` ≤ 0 or `Tag.Deadband` < 0 to the tag-error path instead of monitoring it (see FDS Q-27 and SDS Q-11).

### Configuration defaults

- **SDS-OPC-16** (FDS-OPC-03.1) `Device.ReconnectPeriod` shall keep its initializer of 5000 ms, which applies when the configuration omits the property.
- **SDS-OPC-17** (FDS-OPC-03.2, 03.4, 03.5) `OpcUaSettings` shall keep its initializers `SecurityMode = SignAndEncrypt`, `SessionTimeout = 60000`, and `AutoAcceptUntrustedCertificates = false`.
- **SDS-OPC-18** (FDS-OPC-03.3) The `OpcUaSettings.PublishingInterval` initializer shall change from 1000 ms to 500 ms.
- **SDS-OPC-19** (FDS-OPC-03.6) `appsettings.json` shall set `Device:Settings:SecurityMode` to `SignAndEncrypt` instead of today's `None` (see Q-23).
- **SDS-OPC-20** (FDS-OPC-03.7) `appsettings.json` shall keep `Device:Settings:AutoAcceptUntrustedCertificates` at `false`, with `true` set only in `appsettings.Development.json` (see Q-23).

### Credentials

- **SDS-OPC-21** (FDS-OPC-04.1) `OpcUaUserIdentityFactory` shall fetch the credential with `ICredentialProvider.GetCredentialAsync(Device.CredentialId)` only for `DeviceAuthentication.UserName` or `Certificate`.
- **SDS-OPC-22** (FDS-OPC-04.1) `ConfigurationCredentialProvider` shall be the secret store adapter, reading section `Credentials:{CredentialId}` from user secrets in Development and environment variables in containers (see Q-17).
- **SDS-OPC-23** (FDS-OPC-04.2) `OpcUaSettings` shall have no credential properties, so `Device.CredentialId` stays the only credential link in the device configuration.
- **SDS-OPC-24** (FDS-OPC-04.3) Log calls and exception messages shall never take `DeviceCredential.Password`, `DeviceCredential.CertificatePassword`, or private-key material as an argument.
- **SDS-OPC-25** (FDS-OPC-04.4) `PfxCertificateProvider` shall keep loading the user certificate with `X509KeyStorageFlags.EphemeralKeySet` and never add it to an OPC UA certificate store.
- **SDS-OPC-26** (FDS-OPC-04.4) `OpcUaUserIdentityFactory` shall hold the `DeviceCredential` only as a local variable of `CreateAsync` and never serialize it (see FDS Q-09).
- **SDS-OPC-27** (FDS-OPC-04.5) `OpcUaUserIdentityFactory` shall throw `CredentialException` [PROPOSED] naming `Device.Name` and the missing credential item (see FDS Q-08).
- **SDS-OPC-28** (FDS-OPC-04.5) `OpcUaUserIdentityFactory` shall treat an empty `DeviceCredential.Password` as a missing item for `UserName` authentication (see FDS Q-08).

### Runtime configuration and control

- **SDS-OPC-29** (FDS-OPC-05.1, 05.2, 05.3, 05.4) `ManagementMessageConsumer` [PROPOSED] (`Messaging/`) shall consume device-config, tag-config, start, and stop messages [PROPOSED] from queue `scada.device.{Device:Id}` [PROPOSED] (see Q-14).
- **SDS-OPC-30** (FDS-OPC-05.1, 05.2, 05.3, 05.4) `ManagementMessageConsumer` shall write each message as a `DeviceCommand` [PROPOSED] into a single-reader `Channel<DeviceCommand>` that `OpcUaDeviceWorker` reads.
- **SDS-OPC-31** (FDS-OPC-05.1) On a device-config command, `OpcUaDeviceWorker` shall close the current `OpcUaConnection` with `CloseAsync` and restart its loop with reloaded configuration without delay (see FDS Q-06 and SDS Q-05).
- **SDS-OPC-32** (FDS-OPC-05.2) On a tag-config command, `OpcUaDeviceWorker` shall reload the configuration and pass the new active tags to `OpcUaConnection.ApplyTagsAsync` [PROPOSED] (see FDS Q-06).
- **SDS-OPC-33** (FDS-OPC-05.2) `ApplyTagsAsync` shall diff tags by `Tag.Id`, remove the items of removed or changed tags, and add new or changed tags through `AddTagAsync` on the existing `ISubscription`.
- **SDS-OPC-34** (FDS-OPC-05.3) On a start command, `OpcUaDeviceWorker` shall set the command override to a start override and start a connection attempt (see FDS Q-26).
- **SDS-OPC-35** (FDS-OPC-05.4) On a stop command, `OpcUaDeviceWorker` shall call `OpcUaConnection.CloseAsync` [PROPOSED] after the Bad publication of SDS-OPC-163.
- **SDS-OPC-36** (FDS-OPC-05.5) While the command override is a stop override, `OpcUaDeviceWorker` shall start no connection attempt (see FDS Q-26).

### Connection and session

- **SDS-OPC-37** (FDS-OPC-06.1) `ConnectAsync` shall call `ManagedSessionBuilder.UseEndpoint` with `EndpointUrl`, `OpcUaMapper.ToMessageSecurityMode(SecurityMode)`, and a `null` security policy (see FDS Q-11 and SDS Q-20).
- **SDS-OPC-38** (FDS-OPC-06.2) `ConnectAsync` shall call `WithSessionTimeout` with `OpcUaSettings.SessionTimeout` in milliseconds.
- **SDS-OPC-39** (FDS-OPC-06.3) `ConnectAsync` shall call `WithSessionName` with `Scada.` followed by `Device.Name`.
- **SDS-OPC-40** (FDS-OPC-06.4) `ConnectAsync` shall call `WithReconnectPolicy` with `InitialDelay` and `MaxDelay` both equal to `Device.ReconnectPeriod`.
- **SDS-OPC-41** (FDS-OPC-06.5, 06.6) When `ConnectAsync` throws or `Completion` completes, `OpcUaDeviceWorker` shall dispose the connection and wait `Device.ReconnectPeriod` minus the time elapsed since that event.
- **SDS-OPC-42** (FDS-OPC-06.6) `OpcUaConnection.Completion` [PROPOSED] shall complete with reason `Disconnected` [PROPOSED] when `ManagedSession.ConnectionStateChanged` reports `ConnectionState.Disconnected` (see FDS Q-07 and SDS Q-20).
- **SDS-OPC-43** (FDS-OPC-06.7) On `stoppingToken` cancellation, `OpcUaDeviceWorker` shall call `OpcUaConnection.CloseAsync`, which calls `ManagedSession.CloseAsync`.
- **SDS-OPC-179** (FDS-OPC-17.4, 17.7) `OpcUaConnection.DisposeAsync` shall close the `ManagedSession` within 1000 ms, then dispose it, without raising `StateChanged`.

### Application certificate

- **SDS-OPC-44** (FDS-OPC-07.1) `OpcUaApplicationFactory.CreateAsync` shall run before every connection attempt and call `CheckApplicationInstanceCertificatesAsync` with `silent: true`, which creates a missing certificate.
- **SDS-OPC-45** (FDS-OPC-07.2) `OpcUaApplicationFactory` shall replace `CreateDefaultApplicationCertificates` with one `CertificateIdentifier` of type `RsaSha256ApplicationCertificateType` and key size 2048 (see Q-21).
- **SDS-OPC-46** (FDS-OPC-07.3) The certificate subject shall stay `CN=Scada.OpcUaDeviceService, DC=` followed by `Utils.GetHostName()`.
- **SDS-OPC-47** (FDS-OPC-07.4) `ApplicationInstance.Build` shall keep the application URI `urn:{Utils.GetHostName()}:Scada.OpcUaDeviceService`.
- **SDS-OPC-48** (FDS-OPC-07.5, 08.6) The PKI root shall come from config key `OpcUa:PkiRoot` [PROPOSED], defaulting to `pki` under `ContentRootPath`.
- **SDS-OPC-49** (FDS-OPC-07.5, 08.6) The shipped container definition [PROPOSED] shall mount `OpcUa:PkiRoot` as a per-device named volume (see Q-18).
- **SDS-OPC-50** (FDS-OPC-07.5) The shipped container definition shall give each device container a fixed host name (see Q-18).
- **SDS-OPC-51** (FDS-OPC-07.6) `CheckApplicationInstanceCertificatesAsync` shall be called with `lifeTimeInMonths: 12` instead of `null` (see FDS Q-28).
- **SDS-OPC-52** (FDS-OPC-07.7) Before that call, `OpcUaApplicationFactory` shall delete the certificate from `{PkiRoot}/own` when its `NotAfter` is less than 7 days away (see FDS Q-28).
- **SDS-OPC-53** (FDS-OPC-07.8) `CertificateExpiryMonitor` [PROPOSED] `BackgroundService` shall check `NotAfter` at start and on each 24 h `PeriodicTimer` tick, logging a Warning while it is ≤ 30 days away (see FDS Q-28).

### Server trust

- **SDS-OPC-54** (FDS-OPC-08.1, 08.2) `OpcUaApplicationFactory` shall call `SetAutoAcceptUntrustedCertificates(false)` and decide acceptance in a `CertificateValidator.CertificateValidation` handler (see FDS Q-29).
- **SDS-OPC-55** (FDS-OPC-08.2) The `CertificateValidation` handler shall accept only `BadCertificateUntrusted`, and only while `OpcUaSettings.AutoAcceptUntrustedCertificates` is true (see Q-25).
- **SDS-OPC-56** (FDS-OPC-08.5, 08.7, 08.8) The handler shall never accept `BadCertificateHostNameInvalid`, `BadCertificateTimeInvalid`, `BadCertificateIssuerTimeInvalid`, `BadCertificateRevoked`, or `BadCertificateIssuerRevoked` (see FDS Q-29).
- **SDS-OPC-57** (FDS-OPC-08.3) `AddSecurityConfiguration` shall keep the rejected store at `{PkiRoot}/rejected`, where the SDK `CertificateValidator` saves each refused server certificate.
- **SDS-OPC-58** (FDS-OPC-08.4) Certificate checks shall use the SDK `CertificateValidator` with stores `{PkiRoot}/trusted` and `{PkiRoot}/issuer`, no suppression options, and `RejectUnknownRevocationStatus` true (see Q-25).

### Authentication

- **SDS-OPC-59** (FDS-OPC-09.1) `ConnectAsync` shall skip `WithUserIdentity` when `OpcUaUserIdentityFactory.CreateAsync` returns `null` for `DeviceAuthentication.None`.
- **SDS-OPC-60** (FDS-OPC-09.2) For `UserName`, `OpcUaUserIdentityFactory` shall return a `UserIdentity` built from `UserName` and the UTF-8 bytes of `Password`.
- **SDS-OPC-61** (FDS-OPC-09.3) For `Certificate`, `OpcUaUserIdentityFactory` shall call `UserIdentity.CreateAsync` with a `PfxCertificateProvider` for `CertificatePath` and a `CertificatePasswordProvider`.
- **SDS-OPC-62** (FDS-OPC-04.5, 09.6, 09.7) `ConnectAsync` shall drop its `IUserIdentity?` parameter and call the injected `OpcUaUserIdentityFactory.CreateAsync` after raising `Connecting`.
- **SDS-OPC-63** (FDS-OPC-09.4) A `ServiceResultException` from `ManagedSessionBuilder.ConnectAsync` for a rejected user identity shall take the failure path, which sets `DeviceState.Faulted`.
- **SDS-OPC-64** (FDS-OPC-09.5) The failure path shall log a `ServiceResultException` with its `StatusCode` as structured property `{StatusCode}`.
- **SDS-OPC-65** (FDS-OPC-09.6, 09.7) `FileNotFoundException` and `CryptographicException` from the `PfxCertificateProvider` constructor shall propagate unchanged to the failure path.

### Data acquisition

- **SDS-OPC-66** (FDS-OPC-10.1) `ConnectAsync` shall create exactly one `ISubscription` with `ManagedSession.AddSubscription` and add every active tag to it through `AddTagAsync`.
- **SDS-OPC-67** (FDS-OPC-10.2) The subscription options shall set `PublishingInterval` from `OpcUaSettings.PublishingInterval` and `PublishingEnabled` to true.
- **SDS-OPC-68** (FDS-OPC-10.3) Each monitored item's options shall set `SamplingInterval` from `Tag.ScanRate`.
- **SDS-OPC-69** (FDS-OPC-10.4) `DeadbandFilter.Reset` shall be called before monitored items are added and on every `ConnectionState.Connected` event.
- **SDS-OPC-70** (FDS-OPC-10.5) `Tag.QueueSize` [PROPOSED] (`uint?` in `Scada.Domain`) shall set the monitored item's `QueueSize` option when not null (see FDS Q-13 and SDS Q-15).
- **SDS-OPC-71** (FDS-OPC-10.6) `Tag.DiscardOldest` [PROPOSED] (`bool?` in `Scada.Domain`) shall set the monitored item's `DiscardOldest` option when not null (see FDS Q-13 and SDS Q-15).
- **SDS-OPC-72** (FDS-OPC-10.7) Each monitored item shall use `NodeId.Parse(Tag.Address)` as its node with attribute `Value`.
- **SDS-OPC-185** (FDS-OPC-05.2, 10.1, 10.3, 10.7, 11.1, 11.4) `OpcUaConnection.AddTagAsync` [PROPOSED] shall be the only routine that adds a monitored item, called by both `ConnectAsync` and `ApplyTagsAsync`.
- ~~**SDS-OPC-192** (FDS-OPC-10.4) `DeadbandFilter.Reset` shall increment the filter generation [PROPOSED].~~ Removed in 0.3.0 — owner decision 2026-12-10: filtering runs in the notification callback before the queue, so values from before a reconnect never reach the filter.
- ~~**SDS-OPC-193** (FDS-OPC-10.4) `OnDataChangeNotificationAsync` shall stamp each `RawTagValue` with the current filter generation.~~ Removed in 0.3.0 — owner decision 2026-12-10: filtering runs in the notification callback before the queue, so values from before a reconnect never reach the filter.
- ~~**SDS-OPC-194** (FDS-OPC-10.4) `DeadbandFilter.ShouldSend` shall not record a value whose filter generation is older than the current one.~~ Removed in 0.3.0 — owner decision 2026-12-10: filtering runs in the notification callback before the queue, so values from before a reconnect never reach the filter.

### Tag errors

- **SDS-OPC-73** (FDS-OPC-11.1, 11.3) `AddTagAsync` shall catch a `NodeId.Parse` exception, send that tag to the tag-error path, and return without throwing.
- **SDS-OPC-74** (FDS-OPC-11.1, 11.4) `TagValuePipeline.PublishTagErrorAsync` [PROPOSED] shall enqueue `TagValueChanged` with `Quality.Bad`, a `null` value, and the current time of the injected `TimeProvider`.
- **SDS-OPC-75** (FDS-OPC-11.2) An address parse failure shall be logged at Error with `{TagName}`, `{TagId}`, and `{Address}`.
- **SDS-OPC-76** (FDS-OPC-11.4) When `TryAddMonitoredItem` returns false or the item's server create `StatusCode` is not Good, `AddTagAsync` shall send that tag to the tag-error path (see Q-20).
- **SDS-OPC-77** (FDS-OPC-11.5) A monitored item rejected by the server shall be logged at Error with `{TagName}`, `{TagId}`, and `{StatusCode}`.

### Quality and timestamps

- **SDS-OPC-78** (FDS-OPC-12.1, 12.2, 12.3) `OpcUaMapper.ToQuality` shall keep mapping `StatusCode.IsGood` to Good, `StatusCode.IsUncertain` to Uncertain, and every other code to Bad.
- **SDS-OPC-79** (FDS-OPC-12.4, 12.5) `OnDataChangeNotificationAsync` shall keep using `SourceTimestamp`, falling back to `publishTime` when `SourceTimestamp.IsNull`.
- **SDS-OPC-80** (FDS-OPC-12.6) Connection loss shall be detected by the earlier of `ConnectionState.Reconnecting` and the silence watchdog of SDS-OPC-167, each followed by SDS-OPC-161.
- **SDS-OPC-81** (FDS-OPC-12.7) `PublishAllBadAsync` shall stamp every Bad message with the timestamp passed to it as parameter.
- **SDS-OPC-172** (FDS-OPC-12.7) `SetState` shall pass `OpcUaConnection.LastServerContact` as the Bad timestamp when entering `Reconnecting`, or `Faulted` after `Completion` reason `Disconnected`.
- **SDS-OPC-173** (FDS-OPC-12.7, 23.5) On every `StateChanged(Connected)`, `OpcUaConnection` shall raise `LastServerContact` to the time of that event when that time is later (see Q-22).

### Change filtering

- **SDS-OPC-82** (FDS-OPC-13.1, 13.2) `DeadbandFilter.IsWithinDeadband` shall suppress a numeric value only while `Math.Abs(new − last)` is less than `Tag.Deadband` (see FDS Q-15, Q-30).
- **SDS-OPC-83** (FDS-OPC-13.3) `DeadbandFilter` shall suppress a value when `Equals(last, new)` holds and the quality is unchanged.
- **SDS-OPC-84** (FDS-OPC-13.4) `DeadbandFilter.ShouldSend` shall pass any value whose quality differs from the last published quality of its tag.
- **SDS-OPC-85** (FDS-OPC-13.5) `DeadbandFilter` shall pass a value that `TryToDouble` rejects as non-numeric whenever it differs from the last published value.
- **SDS-OPC-86** (FDS-OPC-13.1, 13.2, 13.3, 13.4, 13.5) `DeadbandFilter.ShouldSend` shall compare the converted, unscaled value and record it as last published when it passes, before broker confirmation (see FDS Q-30).

### Value conversion

- **SDS-OPC-87** (FDS-OPC-14.1) `TagValueConverter` [PROPOSED] (`Processing/`) shall convert each value to the CLR type of `Tag.DataType` with `Convert.ChangeType` and `CultureInfo.InvariantCulture` (see Q-19, Q-26).
- **SDS-OPC-88** (FDS-OPC-14.1) `TagValueConverter` shall map `LocalizedText` to its `Text` and `DateTime` to an ISO 8601 UTC string (see FDS Q-16).
- **SDS-OPC-89** (FDS-OPC-14.1, 14.2) `TagValueConverter` shall report a conversion failure for arrays and `ExtensionObject` values (see FDS Q-16).
- **SDS-OPC-90** (FDS-OPC-14.2) On a conversion failure, `TagValuePipeline` shall publish `TagValueChanged` with `Quality.Bad`, a `null` value, and the value timestamp (see Q-10).
- **SDS-OPC-91** (FDS-OPC-13.1, 14.1) `OnDataChangeNotificationAsync` shall pass each value to `TagValuePipeline.Process` [PROPOSED] (`Processing/`), which converts, change-filters, and scales it in that order (see FDS Q-30).

### Scaling

- **SDS-OPC-92** (FDS-OPC-14.3) `LinearScaler.TryScale(Tag tag, double raw, out double scaled)` (`Processing/LinearScaler.cs`) shall compute `ScaledMin + (raw − RawMin) × (ScaledMax − ScaledMin) / (RawMax − RawMin)` as `double` (see Q-13).
- **SDS-OPC-93** (FDS-OPC-14.3) `LinearScaler` shall apply only when `RawMin`, `RawMax`, `ScaledMin`, and `ScaledMax` are all set.
- ~~**SDS-OPC-94** (FDS-OPC-14.3) `TagValuePipeline` shall publish Bad for a tag whose `RawMin` equals `RawMax` or that has only some of the four ranges set (see FDS Q-02).~~ Removed in 0.2.0 — FDS 0.5.0 added 14.4 and 14.5, replaced by SDS-OPC-169 and 170.
- **SDS-OPC-169** (FDS-OPC-14.4) `AddTagAsync` shall route a tag whose `RawMin` equals `RawMax` to the tag-error path instead of monitoring it (see Q-11).
- **SDS-OPC-170** (FDS-OPC-14.5) `AddTagAsync` shall route a tag with some but not all of `RawMin`, `RawMax`, `ScaledMin`, and `ScaledMax` set to the tag-error path instead of monitoring it (see Q-11).
- **SDS-OPC-171** (FDS-OPC-14.6) `LinearScaler` shall not clamp the result for a raw value outside `RawMin` to `RawMax`.

### Publishing

- **SDS-OPC-95** (FDS-OPC-15.1) `RabbitMqTagValuePublisher` [PROPOSED] (`Messaging/`) shall implement `ITagValuePublisher` with `RabbitMQ.Client` 7.x [PROPOSED] and replace `LoggingTagValuePublisher` in `Program`.
- **SDS-OPC-96** (FDS-OPC-15.1) `RabbitMqTagValuePublisher` shall publish to topic exchange `scada.tag-values` [PROPOSED] with routing key `tag.{TagId}` [PROPOSED] (see Q-14).
- **SDS-OPC-97** (FDS-OPC-15.2) The message body shall be `TagValueChanged` as JSON with `tagId`, `value`, `quality`, and `timestamp`, serialized with `MessageSerializer.Options` [PROPOSED] (see Q-14).
- **SDS-OPC-98** (FDS-OPC-15.3) `TagValuePipeline` shall convert every timestamp to `DateTimeKind.Utc` before publishing.
- **SDS-OPC-99** (FDS-OPC-15.4) `OnDataChangeNotificationAsync` shall `TryWrite` the queued value of each value passed by `TagValuePipeline.Process` into the value channel, leaving broker publication to the value reader.
- **SDS-OPC-100** (FDS-OPC-15.4) The channel capacity shall come from `Publishing:QueueCapacity` [PROPOSED], default 100,000, which holds 10 s at 10,000 changes per second (see FDS Q-17 and SDS Q-06).
- **SDS-OPC-101** (FDS-OPC-15.4, 22.3) The value reader shall publish up to `Publishing:MaxBatchSize` [PROPOSED] messages, default 500, then await their publisher confirmations together.
- **SDS-OPC-102** (FDS-OPC-15.8) `RabbitMqTagValuePublisher` shall open its connection with `ConnectionFactory.AutomaticRecoveryEnabled` set to true.
- **SDS-OPC-103** (FDS-OPC-15.8) On `ITagValuePublisher.BrokerAvailable` [PROPOSED], `TagValuePipeline` shall scale the current value of every active tag and write it into the value channel without calling `DeadbandFilter` (see Q-09).
- **SDS-OPC-104** (FDS-OPC-15.8) `TagValuePipeline` shall keep the last converted value, quality, and timestamp of every active tag as its current value.
- **SDS-OPC-105** (FDS-OPC-19.6, 20.2) While the broker connection is closed, `RabbitMqTagValuePublisher` shall drop messages and log one Error entry per outage (see Q-08).
- **SDS-OPC-195** (FDS-OPC-15.8) If the broker is unreachable at start, then `RabbitMqTagValuePublisher` shall retry `CreateConnectionAsync` every 5000 ms [PROPOSED] until it succeeds.
- **SDS-OPC-196** (FDS-OPC-15.8) `RabbitMqTagValuePublisher` shall raise `BrokerAvailable` after its first successful connection and on every `IConnection.RecoverySucceededAsync`.
- **SDS-OPC-197** (FDS-OPC-15.4, 22.4) `OnDataChangeNotificationAsync` shall return without I/O, without an `await`, and without taking any lock other than those inside `ConcurrentDictionary`.
- **SDS-OPC-199** (FDS-OPC-15.4, 15.8) The value channel shall be created with `BoundedChannelOptions` setting `SingleReader` to true and `SingleWriter` to false.

### Writing

- **SDS-OPC-106** (FDS-OPC-16.1) `WriteRequestConsumer` [PROPOSED] shall consume `WriteValueRequest` [PROPOSED] from queue `scada.device.{Device:Id}.write` [PROPOSED] and reply to `ReplyTo` with the request's `CorrelationId` (see Q-14).
- **SDS-OPC-107** (FDS-OPC-16.1) `OpcUaConnection.WriteAsync` [PROPOSED] shall call the Write service with one `WriteValue` for the tag's `NodeId`, attribute `Value`, and the converted `Variant`.
- **SDS-OPC-108** (FDS-OPC-16.6) `WriteRequestHandler` [PROPOSED] shall reject a request whose `TagId` is not in the loaded configuration with reason `UnknownTag` [PROPOSED].
- **SDS-OPC-109** (FDS-OPC-16.7) `WriteRequestHandler` shall reject a request for a tag with `Tag.IsEnabled` false with reason `TagDisabled` [PROPOSED].
- **SDS-OPC-110** (FDS-OPC-16.13) `WriteRequestHandler` shall reject a request for a tag with `TagType.Input` with reason `InputTag` [PROPOSED] (see FDS Q-19).
- **SDS-OPC-111** (FDS-OPC-16.2) `WriteRequestHandler` shall reject a request for a tag with `DataAccess.ReadOnly` with reason `ReadOnly` [PROPOSED].
- **SDS-OPC-112** (FDS-OPC-16.5) `WriteRequestHandler` shall reject a request while `OpcUaDeviceWorker.State` is not `Connected` with reason `NotConnected` [PROPOSED].
- **SDS-OPC-113** (FDS-OPC-16.10) `WriteRequestHandler` shall reject a request whose receipt time minus `RequestTimestamp` exceeds 5000 ms with reason `RequestTooOld` [PROPOSED] (see FDS Q-35).
- **SDS-OPC-114** (FDS-OPC-16.3) For an Output tag, `AddTagAsync` shall read the node's `DataType` attribute and fill `OpcUaConnection.OutputDataTypes` [PROPOSED] before `Connected` is raised (see Q-12).
- **SDS-OPC-115** (FDS-OPC-16.3) `WriteRequestHandler` shall convert the request value to the cached `BuiltInType` with `WriteValueConverter` [PROPOSED] and `CultureInfo.InvariantCulture` (see Q-26).
- **SDS-OPC-116** (FDS-OPC-16.8) `WriteRequestHandler` shall reject a request whose value `WriteValueConverter` cannot convert with reason `ConversionFailed` [PROPOSED].
- **SDS-OPC-117** (FDS-OPC-16.4) `WriteRequestHandler` shall start the reply deadline of each request at its receipt (see FDS Q-19).
- **SDS-OPC-118** (FDS-OPC-16.4) `WriteValueResponse` [PROPOSED] shall carry the server `StatusCode` of the Write result or the rejection reason.
- **SDS-OPC-119** (FDS-OPC-16.9) `WriteRequestHandler` shall queue requests in one `Channel<WriteJob>` [PROPOSED] per tag, drained by one dispatcher task in consumer arrival order with dispatch concurrency 1 (see FDS Q-19).
- **SDS-OPC-120** (FDS-OPC-16.11) The dispatcher shall call `OpcUaConnection.WriteAsync` only after its `CompareExchange` of the `WriteJob` state from `Pending` to `Dispatched` succeeds.
- **SDS-OPC-121** (FDS-OPC-16.12) `WriteRequestConsumer` shall acknowledge each request on receipt and never requeue it.
- **SDS-OPC-122** (FDS-OPC-16.12) `OpcUaConnection.WriteAsync` shall make exactly one Write service call with no retry policy (see Q-20).
- **SDS-OPC-187** (FDS-OPC-16.3) `AddTagAsync` shall resolve the read DataType `NodeId` to a `BuiltInType` with `TypeInfo.GetBuiltInType` over the session's type tree (see Q-20).
- **SDS-OPC-188** (FDS-OPC-16.4, 16.11) `WriteJob` shall hold one `int` state that moves from `Pending` to either `Dispatched` or `TimedOut` only through `Interlocked.CompareExchange`.
- **SDS-OPC-189** (FDS-OPC-16.4, 16.11) At the reply deadline, `WriteRequestHandler` shall reply `BadTimeout` when its `CompareExchange` of the state from `Pending` to `TimedOut` succeeds.
- **SDS-OPC-190** (FDS-OPC-16.4) `WriteJob.TryReply` [PROPOSED] shall send at most one reply per request, guarded by `Interlocked.Exchange` on a replied flag.
- **SDS-OPC-191** (FDS-OPC-16.4) If the state is `Dispatched` at the reply deadline, then `WriteRequestHandler` shall reply `BadTimeout` and discard the later server result (see Q-27).

### Device state

- **SDS-OPC-123** (FDS-OPC-17.1) `OpcUaDeviceWorker.State` shall keep its initial value `DeviceState.Stopped`.
- **SDS-OPC-124** (FDS-OPC-17.2) `ConnectAsync` shall raise `StateChanged(Connecting)` as its first action.
- **SDS-OPC-125** (FDS-OPC-17.3) `ConnectAsync` shall raise `StateChanged(Connected)` only after the subscription and its monitored items are created.
- **SDS-OPC-126** (FDS-OPC-17.4, 17.6) `OpcUaMapper.ToDeviceState` shall keep mapping `Reconnecting` and `Failover` to `Reconnecting`, and `Disconnected` to `Faulted`.
- **SDS-OPC-127** (FDS-OPC-17.5, 17.6) The failure path shall call `SetState(DeviceState.Faulted)` only when `ConnectAsync` threw or `Completion` reported `Disconnected`.
- **SDS-OPC-128** (FDS-OPC-17.7) `OpcUaConnection.CloseAsync` shall be the only member that raises `StateChanged(Stopped)`, after `ManagedSession.CloseAsync` returns or fails (see Q-05).
- **SDS-OPC-129** (FDS-OPC-17.1, 17.2, 17.3, 17.4, 17.5, 17.6, 17.7) `SetState` shall update `State` under a lock and call its logging, `DeviceStatePublisher`, and `PublishAllBadAsync` only after releasing it.

### Device state reporting

- **SDS-OPC-130** (FDS-OPC-18.1) `SetState` shall keep logging `Device state {Previous} -> {New}` at Information.
- **SDS-OPC-131** (FDS-OPC-18.2) `DeviceStatePublisher` [PROPOSED] shall publish `DeviceStateMessage` [PROPOSED] to exchange `scada.device-state` [PROPOSED] on every `SetState` change (see FDS Q-20 and SDS Q-14).
- **SDS-OPC-132** (FDS-OPC-18.3) `DeviceStatePublisher` shall republish the current state on each 500 ms `PeriodicTimer` tick (see FDS Q-37).

### Error handling

- **SDS-OPC-133** (FDS-OPC-19.1) After a configuration load failure, `OpcUaDeviceWorker` shall wait the retry delay before loading again (see Q-02).
- **SDS-OPC-134** (FDS-OPC-19.2) After a validation failure, `OpcUaDeviceWorker` shall wait the retry delay before loading again (see Q-03).
- **SDS-OPC-135** (FDS-OPC-19.3) The `ExecuteAsync` loop shall catch every exception except cancellation by `stoppingToken`, so the hosted service never ends early.
- **SDS-OPC-136** (FDS-OPC-19.4) `OpcUaConnection.CloseAsync` shall wrap `ManagedSession.CloseAsync` in a `try`/`catch` block that logs the exception at Error.
- **SDS-OPC-137** (FDS-OPC-19.5) `OpcUaConnection.CloseAsync` shall not rethrow a close failure (see FDS Q-21).
- **SDS-OPC-138** (FDS-OPC-19.6) `OnDataChangeNotificationAsync` shall wrap the processing of each value in its own `try`/`catch` block and continue with the next value after logging.
- **SDS-OPC-198** (FDS-OPC-19.6) `PublishBatchAsync` shall catch the publish or confirmation failure of each message on its own and continue with the other messages of the batch after logging.
- **SDS-OPC-184** (FDS-OPC-19.1, 19.2) The retry delay shall start at 5000 ms and take `Device.ReconnectPeriod` only after a load whose `ReconnectPeriod` is > 0.

### Logging and health

- **SDS-OPC-139** (FDS-OPC-20.1) `OpcUaLog` [PROPOSED] `[LoggerMessage]` methods shall log every attempt start, attempt outcome, and SDK connection-state change with `{DeviceName}`, `{EndpointUrl}`, and `{Outcome}` (see Q-20).
- **SDS-OPC-140** (FDS-OPC-20.1, 20.2) `Program` shall add the JSON console formatter with `AddJsonConsole`, so template properties appear as JSON fields.
- **SDS-OPC-141** (FDS-OPC-20.2) Every `catch` block that does not rethrow shall log at Error with the exception and `{DeviceName}`, except the per-message drops of SDS-OPC-105.
- **SDS-OPC-142** (FDS-OPC-20.3) `Logging:LogLevel:Opc.Ua` shall stay `Warning` in `appsettings.json`, filtering the SDK logs routed through `ServiceProviderTelemetryContext` (see Q-20).
- **SDS-OPC-143** (FDS-OPC-20.4, 20.5) The project shall switch to `Microsoft.NET.Sdk.Web` [PROPOSED] and map `/health/live` and `/health/ready` [PROPOSED] with `MapHealthChecks`.
- **SDS-OPC-144** (FDS-OPC-20.4) `DeviceStateHealthCheck` [PROPOSED], tagged `ready`, shall return Healthy only while `OpcUaDeviceWorker.State` is `Connected` (see FDS Q-22).
- **SDS-OPC-145** (FDS-OPC-20.5) `/health/live` shall use a predicate that excludes every registered check (see FDS Q-22).
- **SDS-OPC-146** (FDS-OPC-20.6) The shipped deployment manifest [PROPOSED] shall use `/health/live` as liveness probe and `/health/ready` only as readiness probe (see FDS Q-22 and SDS Q-18).

### Metrics and traces

- **SDS-OPC-147** (FDS-OPC-21.1, 21.2, 21.3, 21.4, 21.5, 21.6) `Program` shall add `OpenTelemetry.Extensions.Hosting` and `OpenTelemetry.Exporter.OpenTelemetryProtocol` [PROPOSED] with meter and `ActivitySource` `Scada.OpcUaDeviceService` [PROPOSED].
- **SDS-OPC-148** (FDS-OPC-21.1) `ObservableGauge<int>` `scada.opcua.device.state` [PROPOSED] shall report `(int)OpcUaDeviceWorker.State`.
- **SDS-OPC-149** (FDS-OPC-21.2) `Counter<long>` `scada.opcua.values.published` [PROPOSED] shall count confirmed value-changed messages, from which the backend derives values per second (see Q-16).
- **SDS-OPC-150** (FDS-OPC-21.3) `Histogram<double>` `scada.opcua.publish.latency` [PROPOSED] shall record milliseconds from `QueuedTagValue.ReceivedAt` to the broker confirmation.
- **SDS-OPC-151** (FDS-OPC-21.4) `ErrorCountingLoggerProvider` [PROPOSED] shall increment `Counter<long>` `scada.opcua.errors` [PROPOSED] for each entry at `LogLevel.Error` or higher.
- **SDS-OPC-152** (FDS-OPC-21.5) The value reader shall wrap each batch in one `Activity` named `PublishBatch` [PROPOSED] (see FDS Q-23, Q-36).
- **SDS-OPC-153** (FDS-OPC-21.6) `WriteRequestHandler` shall wrap each request in one `Activity` named `WriteValue` [PROPOSED] (see FDS Q-23, Q-36).

### Deployment and performance

- **SDS-OPC-154** (FDS-OPC-22.1) `Program` shall register one `OpcUaDeviceWorker` that serves the single `Device` returned for `Device:Id`.
- **SDS-OPC-155** (FDS-OPC-22.2) The csproj shall set `ContainerRepository` to `scada/opcua-device-service` [PROPOSED] for `dotnet publish /t:PublishContainer`.
- **SDS-OPC-156** (FDS-OPC-22.3) `ITagValuePublisher.PublishBatchAsync` [PROPOSED] shall publish every message of a batch before awaiting the first publisher confirmation (see FDS Q-24).
- **SDS-OPC-157** (FDS-OPC-22.4) The value reader shall start a batch as soon as one value is readable and never wait on a timer to fill it.
- **SDS-OPC-158** (FDS-OPC-22.5) `ConnectAsync` shall pass `PublishingInterval` and `ScanRate` to the SDK unchanged and add no client-side sampling or delay (see FDS Q-33, Q-34, Q-35).
- **SDS-OPC-159** (FDS-OPC-22.6) The csproj shall set `ServerGarbageCollection` to false [PROPOSED] to bound memory and threads per instance (see FDS Q-24).
- **SDS-OPC-160** (FDS-OPC-22.7) After validation, `OpcUaDeviceWorker` shall log a Warning with `{DeviceName}` when `PublishingInterval` is above 500 ms (see FDS Q-32).
- **SDS-OPC-186** (FDS-OPC-22.7) `AddTagAsync` shall log a Warning with `{TagName}` when `Tag.ScanRate` is above 500 ms (see FDS Q-32).

### Bad quality on loss and stop

- **SDS-OPC-161** (FDS-OPC-23.1) `SetState` shall call `TagValuePipeline.PublishAllBadAsync` without awaiting it when the new state is `Faulted`, `Reconnecting`, or `Stopped` (see Q-10).
- **SDS-OPC-162** (FDS-OPC-23.1) `PublishAllBadAsync` shall `TryWrite` one Bad `TagValueChanged` per active tag into an unbounded priority channel and return a task that completes on broker confirmation.
- **SDS-OPC-163** (FDS-OPC-23.2) On a stop command, `OpcUaDeviceWorker` shall await the confirmation of `PublishAllBadAsync` for at most 1000 ms before calling `OpcUaConnection.CloseAsync`.
- **SDS-OPC-164** (FDS-OPC-23.3) On `stoppingToken` cancellation, `OpcUaDeviceWorker` shall await the confirmation of `PublishAllBadAsync` for at most 1000 ms, then call `OpcUaConnection.CloseAsync`.
- **SDS-OPC-165** (FDS-OPC-23.4) The subscription option `KeepAliveCount` shall be max(1, 1000 / `PublishingInterval`) in integer division (see FDS Q-38 and SDS Q-04).
- **SDS-OPC-166** (FDS-OPC-12.7, 23.5) `OnDataChangeNotificationAsync` and `OnKeepAliveNotificationAsync` shall store the UTC receive time in `OpcUaConnection.LastServerContact` [PROPOSED] with `Interlocked.Exchange`.
- **SDS-OPC-167** (FDS-OPC-23.5) While the device state is `Connected`, a 100 ms `PeriodicTimer` in `OpcUaConnection` shall complete `Completion` with reason `ServerSilent` [PROPOSED] once `LastServerContact` is 2000 ms old (see FDS Q-38).
- **SDS-OPC-168** (FDS-OPC-06.4, 17.4, 23.5) On `Completion` reason `ServerSilent`, `OpcUaDeviceWorker` shall set device state `Reconnecting` and keep it until the retry of SDS-OPC-41 raises `Connecting` (see Q-05).
- **SDS-OPC-180** (FDS-OPC-12.6, 23.1) `PublishAllBadAsync` shall have a budget of ≤ 800 ms from its call to the broker confirmation of its last Bad message.
- **SDS-OPC-181** (FDS-OPC-12.6, 23.1) The Bad reader shall publish the priority channel on its own RabbitMQ `IChannel`, never waiting for a value batch in flight.
- **SDS-OPC-182** (FDS-OPC-23.1) The value reader shall drop a dequeued `QueuedTagValue` whose `ReceivedAt` precedes the latest Bad publication of its tag (see Q-07).
- **SDS-OPC-183** (FDS-OPC-13.3, 23.1, 23.2, 23.3) `PublishAllBadAsync` shall record each Bad in `DeadbandFilter` and skip a tag whose recorded last value is already Bad with a `null` value.

### Insecure setting warnings

- **SDS-OPC-174** (FDS-OPC-24.1) While `AutoAcceptUntrustedCertificates` is true, `OpcUaLog.AutoAcceptOn` [PROPOSED] shall log a Warning with `{DeviceName}` stating that auto-accept is on at every attempt start.
- **SDS-OPC-175** (FDS-OPC-24.2) While `SecurityMode` is `None`, `OpcUaLog.SecurityModeNone` [PROPOSED] shall log a Warning with `{DeviceName}` stating that security mode None is set at every attempt start.
- **SDS-OPC-176** (FDS-OPC-25.1) While `Device.Authentication` is `UserName` and `SecurityMode` is `None`, `OpcUaLog.UserNameWithoutSecurity` [PROPOSED] shall log a Warning with `{DeviceName}` at every attempt start.
- **SDS-OPC-177** (FDS-OPC-25.2) The message template of `OpcUaLog.UserNameWithoutSecurity` shall state that the user name and password may cross the network unencrypted.
- **SDS-OPC-178** (FDS-OPC-25.3) `OpcUaDeviceValidator` shall add no validation error for `DeviceAuthentication.UserName` combined with `OpcUaSecurityMode.None`.

## Notes

Value path: SDK callback `OnDataChangeNotificationAsync` (convert → filter → scale, CPU only) → value channel of `QueuedTagValue` → value reader → `RabbitMqTagValuePublisher` (batched confirms). Only broker I/O sits behind the value channel. Bad publications: `SetState` → priority channel → Bad reader on its own `IChannel`.

Timing budget for FDS-OPC-12.6 (3 s from loss, confirmed by FDS Q-14): silence detection ≤ 2000 ms + one 100 ms watchdog tick (SDS-OPC-167) = ≤ 2100 ms, then the Bad publication ≤ 800 ms (SDS-OPC-180), leaving ≥ 100 ms margin. The same 800 ms meets FDS-OPC-23.1 (1 s). The write reply deadline of 4500 ms leaves 500 ms of the 5000 ms in FDS-OPC-16.4 for the reply to reach the requester.

```csharp
// OpcUaConnection (changed and [PROPOSED] members)
Task ConnectAsync(Device device, OpcUaSettings settings, IReadOnlyList<Tag> tags, CancellationToken ct); // IUserIdentity? removed
Task AddTagAsync(Tag tag, CancellationToken ct);
Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken ct);
Task CloseAsync(CancellationToken ct);                // only raiser of StateChanged(Stopped)
Task<ConnectionEndReason> Completion { get; }         // Disconnected | ServerSilent
DateTime LastServerContact { get; }
// OpcUaDeviceWorker and TagValuePipeline
void SetState(DeviceState state, DateTime? badTimestamp = null);
Task PublishAllBadAsync(DateTime timestamp);
QueuedTagValue? Process(Tag tag, DataValue value, DateTime publishTime, DateTime receivedAt); // null when filtered out
// Value channel item [PROPOSED], DeadbandFilter (generation parameter removed), LinearScaler (exists)
sealed record QueuedTagValue(TagValueChanged Message, DateTime ReceivedAt);
bool ShouldSend(Tag tag, object? value, Quality quality);
static bool TryScale(Tag tag, double raw, out double scaled);
```

Coverage, one row per FDS group, listing every SDS line that names a line of the group. Existing files are under `src/Scada.OpcUaDeviceService/` unless they start with `Scada.Domain/` (under `src/Scada.Domain/`).

| FDS group | FDS lines | SDS lines | Main types/files |
|---|---|---|---|
| 01 Configuration loading | 01.1–01.5 | 01–07 | `OpcUaDeviceWorker.cs`, `Configuration/IDeviceConfigurationProvider.cs`, `Configuration/AppSettingsDeviceConfigurationProvider.cs`, `ManagementServiceConfigurationProvider` [PROPOSED] |
| 02 Settings validation | 02.1–02.10 | 08–15 | `OpcUa/OpcUaSettings.cs`, `OpcUa/OpcUaSecurityMode.cs`, `Scada.Domain/Devices/DeviceSettingsSerializer.cs`, `OpcUaDeviceValidator` [PROPOSED] |
| 03 Configuration defaults | 03.1–03.7 | 16–20 | `Scada.Domain/Devices/Device.cs`, `OpcUa/OpcUaSettings.cs`, `appsettings.json`, `appsettings.Development.json` |
| 04 Credentials | 04.1–04.5 | 21–28, 62 | `OpcUa/OpcUaUserIdentityFactory.cs`, `Configuration/ICredentialProvider.cs`, `Configuration/ConfigurationCredentialProvider.cs`, `OpcUa/PfxCertificateProvider.cs`, `Scada.Domain/Devices/DeviceCredential.cs`, `CredentialException` [PROPOSED] |
| 05 Runtime configuration and control | 05.1–05.5 | 29–36, 185 | `OpcUaDeviceWorker.cs`, `ManagementMessageConsumer` [PROPOSED], `DeviceCommand` [PROPOSED] |
| 06 Connection and session | 06.1–06.7 | 37–43, 168 | `OpcUa/OpcUaConnection.cs`, `OpcUa/OpcUaMapper.cs`, `OpcUaDeviceWorker.cs`, `ConnectionEndReason` [PROPOSED] |
| 07 Application certificate | 07.1–07.8 | 44–53 | `OpcUa/OpcUaApplicationFactory.cs`, `CertificateExpiryMonitor` [PROPOSED], container definition [PROPOSED] |
| 08 Server trust | 08.1–08.8 | 48, 49, 54–58 | `OpcUa/OpcUaApplicationFactory.cs` (SDK `CertificateValidator`) |
| 09 Authentication | 09.1–09.7 | 59–65 | `OpcUa/OpcUaUserIdentityFactory.cs`, `OpcUa/PfxCertificateProvider.cs`, `OpcUa/OpcUaConnection.cs` |
| 10 Data acquisition | 10.1–10.7 | 66–72, 185 | `OpcUa/OpcUaConnection.cs`, `Processing/DeadbandFilter.cs`, `Scada.Domain/Tags/Tag.cs` |
| 11 Tag errors | 11.1–11.5 | 73–77, 185 | `OpcUa/OpcUaConnection.cs`, `TagValuePipeline` [PROPOSED] |
| 12 Quality and timestamps | 12.1–12.7 | 78–81, 166, 172, 173, 180, 181 | `OpcUa/OpcUaMapper.cs`, `OpcUa/OpcUaConnection.cs`, `OpcUaDeviceWorker.cs`, `TagValuePipeline` [PROPOSED] |
| 13 Change filtering | 13.1–13.5 | 82–86, 91, 183 | `Processing/DeadbandFilter.cs`, `TagValuePipeline` [PROPOSED] |
| 14 Value conversion | 14.1, 14.2 | 87–91 | `TagValueConverter` [PROPOSED], `TagValuePipeline` [PROPOSED], `Scada.Domain/Tags/DataType.cs` |
| 14 Scaling | 14.3–14.6 | 92, 93, 169–171 | `Processing/LinearScaler.cs`, `OpcUa/OpcUaConnection.cs` |
| 15 Publishing | 15.1–15.4, 15.8 | 95–104, 195–197, 199 | `Messaging/ITagValuePublisher.cs`, `Messaging/TagValueChanged.cs`, `OpcUa/OpcUaConnection.cs`, `RabbitMqTagValuePublisher` [PROPOSED], `MessageSerializer` [PROPOSED], `QueuedTagValue` [PROPOSED] |
| 16 Writing | 16.1–16.13 | 106–122, 187–191 | `WriteRequestConsumer` [PROPOSED], `WriteRequestHandler` [PROPOSED], `WriteJob` [PROPOSED], `WriteValueConverter` [PROPOSED], `WriteValueResponse` [PROPOSED], `OpcUa/OpcUaConnection.cs` |
| 17 Device state | 17.1–17.7 | 123–129, 168, 179 | `OpcUaDeviceWorker.cs`, `OpcUa/OpcUaConnection.cs`, `OpcUa/OpcUaMapper.cs`, `Scada.Domain/Devices/DeviceState.cs` |
| 18 Device state reporting | 18.1–18.3 | 130–132 | `OpcUaDeviceWorker.cs`, `DeviceStatePublisher` [PROPOSED], `DeviceStateMessage` [PROPOSED] |
| 19 Error handling | 19.1–19.6 | 105, 133–138, 184, 198 | `OpcUaDeviceWorker.cs`, `OpcUa/OpcUaConnection.cs`, `TagValuePipeline` [PROPOSED], `RabbitMqTagValuePublisher` [PROPOSED] |
| 20 Logging and health | 20.1–20.6 | 105, 139–146 | `Program.cs`, `appsettings.json`, `OpcUaLog` [PROPOSED], `DeviceStateHealthCheck` [PROPOSED] |
| 21 Metrics and traces | 21.1–21.6 | 147–153 | `Program.cs`, `ErrorCountingLoggerProvider` [PROPOSED], OpenTelemetry instruments [PROPOSED] |
| 22 Deployment and performance | 22.1–22.7 | 101, 154–160, 186, 197 | `Program.cs`, `Scada.OpcUaDeviceService.csproj`, `TagValuePipeline` [PROPOSED], `OpcUa/OpcUaConnection.cs` |
| 23 Bad quality on loss and stop | 23.1–23.5 | 161–168, 173, 180–183 | `OpcUaDeviceWorker.cs`, `OpcUa/OpcUaConnection.cs`, `TagValuePipeline` [PROPOSED] |
| 24 Insecure setting warnings | 24.1, 24.2 | 174, 175 | `OpcUa/OpcUaConnection.cs`, `OpcUaLog` [PROPOSED] |
| 25 UserName without protection | 25.1–25.3 | 176–178 | `OpcUaLog` [PROPOSED], `OpcUaDeviceValidator` [PROPOSED] |

## Out of scope

- Buffering value changes while the message broker is unavailable — FDS-OPC-15.5 … 15.7 are struck in FDS 0.4.0 (FDS Q-18), so no SDS line implements them.
- Everything listed under Out of scope in the FDS.

## Open questions

- ~~**Q-01** [BLOCKING] @ivu — Group *Scaling* (SDS-OPC-92 … 94) depends on FDS Q-02 [BLOCKING]: if TagService scales, these lines are struck. Default: keep them as Draft until FDS Q-02 is decided.~~ Resolved in 0.2.0 — owner decision 2026-12-10 (FDS Q-02): scaling stays in this service, SDS-OPC-169 … 171 added for FDS-OPC-14.4 … 14.6.
- **Q-02** [RAISE TO FDS] @ivu — Group FDS-OPC-17 names no device state for a configuration load failure, invalid settings, or a non-OPC UA device type (SDS-OPC-05, 133, 134). Default: Faulted, as in FDS Q-04 and Q-05.
- **Q-03** [RAISE TO FDS] @ivu — Which delay applies to the FDS-OPC-19.2 retry when the reconnect period itself is invalid (≤ 0)? Default: the last valid reconnect period, or 5000 ms if none (SDS-OPC-134, 184).
- **Q-04** [RAISE TO FDS] @ivu — FDS-OPC-23.4 cannot hold when the publishing interval exceeds 1000 ms, and FDS-OPC-23.5 cannot hold when it exceeds 2000 ms. What applies? Default: `KeepAliveCount` 1 and a silence limit of max(2000 ms, 2 × publishing interval).
- **Q-05** [RAISE TO FDS] @ivu — Which device state applies when the service itself tears down the session after a server silence (FDS-OPC-23.5), after reconnection stopped (FDS-OPC-06.6), or on a device configuration change (FDS-OPC-05.1, SDS-OPC-31)? FDS-OPC-17.7 would give Stopped. Default: keep Reconnecting (silence) or Faulted (reconnection stopped) until the next Connecting, and for a configuration change close with Stopped, then Connecting.
- **Q-06** [RAISE TO FDS] @ivu — What happens when the value queue is full, because broker acknowledgements are delayed by more than 10 s or the change rate exceeds the queue capacity? Default: discard the oldest queued values, log one Error per episode, and publish the current values (as in FDS-OPC-15.8) once the queue has drained. Since 0.3.0 a discarded value has already been recorded by `DeadbandFilter` (SDS-OPC-86), so without that republish a tag can stay stale until its value changes by the deadband.
- **Q-07** [RAISE TO FDS] @ivu — FDS-OPC-23.1 (Bad within 1 s) conflicts with up to 10 s of queued values (FDS-OPC-15.4), which would also publish stale Good values after the Bad. May queued values older than the Bad be discarded? Default: yes (SDS-OPC-182). The 800 ms budget of SDS-OPC-180 also assumes the broker confirms within it, which FDS-OPC-15.4 does not guarantee.
- **Q-08** [RAISE TO FDS] @ivu — While the broker is unavailable, values are dropped. Does FDS-OPC-20.2 require one Error entry per dropped value, or one per outage? Default: one per outage (SDS-OPC-105).
- **Q-09** [RAISE TO FDS] @ivu — In FDS-OPC-15.8, is the "current value" the last value received from the server, or a fresh read from the server? Default: the last received value, including a Bad quality published by the service.
- **Q-10** [RAISE TO FDS] @ivu — Which value do Bad publications carry after a connection loss, a stop, or a conversion failure (FDS-OPC-12.6, 14.2, 23.1)? Default: no value (`null`), as in FDS-OPC-11.1. Which timestamp do the Bad publications on a stop, a shutdown, or a failed initial connection (Faulted) carry (FDS-OPC-23.1 … 23.3)? Default: the current time of the injected `TimeProvider`.
- **Q-11** [RAISE TO FDS] @ivu — When, and with which timestamp, is a tag that is invalid under FDS-OPC-02.9, 02.10, 14.4, or 14.5 published, and is such a tag still monitored? Default: when the subscription is created, with the detection time as in FDS-OPC-11.1, and not monitored. A half-configured range (for example only `RawMin`) is treated like FDS-OPC-14.5 (SDS-OPC-170).
- **Q-12** [RAISE TO FDS] @ivu — How is a write handled when the server data type of the node could not be read (SDS-OPC-114)? Default: reject it with reason `ServerDataTypeUnknown` [PROPOSED] without writing.
- **Q-13** [RAISE TO FDS] @ivu — Is a scaled value published as Double, or converted back to the tag's data type? Default: Double.
- **Q-14** @ivu — Exchange names, queue names, JSON message bodies, rejection reasons, and the ManagementService configuration endpoint are contracts shared with TagService, ManagementService, and the consumers. Default: as proposed here. The owner has not yet decided whether they need an ADR.
- **Q-15** @ivu — `Tag.QueueSize` and `Tag.DiscardOldest` change the shared `Scada.Domain` `Tag` type. Default: add them as proposed (per tag, see FDS Q-13). The owner has not yet decided whether this needs an ADR.
- **Q-16** [RAISE TO FDS] @ivu — Does a counter, with the per-second rate computed by the metrics backend, satisfy FDS-OPC-21.2? Default: yes.
- **Q-17** @ivu — Which secret store is used in production? Default: `ConfigurationCredentialProvider` over environment variables injected by the orchestrator.
- **Q-18** @ivu — Which orchestrator runs the device containers? Plain Docker does not restart a container on a failed health check, which affects SDS-OPC-49, 50, and 146. Default: Kubernetes manifests under `deploy/opcua-device-service/` [PROPOSED].
- **Q-19** [RAISE TO FDS] @ivu — `DataType.Byte` is documented as "8-bit signed" in `Scada.Domain/Tags/DataType.cs`, but its name suggests `System.Byte`. Default: map to `System.Byte` and correct the comment.
- **Q-20** @ivu — Verify these OPC UA SDK 2.0.3 members during implementation. Default: update the member names in this SDS if they differ, and raise a design change if a behavior differs.
  - The per-item create `StatusCode`, and whether `TryAddMonitoredItem` returning false means a server rejection or only a client-side refusal (SDS-OPC-76).
  - The option names `QueueSize`, `DiscardOldest`, and `KeepAliveCount`, and `ConnectionState.Disconnected` as "reconnection stopped".
  - `UseEndpoint` with a `null` policy selecting the most secure policy (SDS-OPC-37).
  - That every SDK logger category starts with `Opc.Ua`, so `Logging:LogLevel:Opc.Ua` filters them all (SDS-OPC-142).
  - That a host name mismatch reaches the `CertificateValidation` handler as `BadCertificateHostNameInvalid`, rather than being refused earlier or not checked (SDS-OPC-56).
  - Whether `ManagedSession` retries a service call such as Write internally across a reconnect, which would break SDS-OPC-122.
  - Which `ManagedSession` hook reports each reconnect attempt and its outcome, for the attempt start of SDS-OPC-139 and 174 … 176. If none exists, only state changes are logged and this becomes a design change.
  - `TypeInfo.GetBuiltInType` and the session type tree used by SDS-OPC-187, and `RejectUnknownRevocationStatus` in SDS-OPC-58.
  - That `ManagedSession` never calls `OnDataChangeNotificationAsync` with a notification from before a reconnect after raising `ConnectionState.Connected`, which SDS-OPC-69 relies on for FDS-OPC-10.4.
- **Q-21** [RAISE TO FDS] @ivu — SDS-OPC-45 stops creating the ECC application certificates that `CreateDefaultApplicationCertificates` creates today, so ECC security policies become unavailable. Default: RSA only, as in FDS-OPC-07.2.
- **Q-22** [RAISE TO FDS] @ivu — Which timestamp do the Bad values carry when the connection is lost before any notification or keep-alive message arrived since the device entered Connected (FDS-OPC-12.7)? Default: the time of entering Connected (SDS-OPC-173).
- **Q-23** [RAISE TO FDS] @ivu — In production the device settings come from ManagementService (SDS-OPC-04), so the `Device` section of `appsettings.json` is never read there. What does "production configuration shipped with the service" mean in FDS-OPC-03.6 and 03.7? Default: the defaults in `OpcUaSettings` (FDS-OPC-03.2, 03.5) plus the ManagementService device template, with SDS-OPC-19 and 20 kept for Development only.
- **Q-24** [RAISE TO FDS] @ivu — FDS-OPC-01.4 forbids connecting a disabled device, while FDS-OPC-05.3 and FDS Q-26 let a start command override this (SDS-OPC-06, 34). Default: FDS-OPC-01.4 gains "unless a start command has been received since process start".
- **Q-25** [RAISE TO FDS] @ivu — Where auto-accept is on, is a server certificate with unknown revocation status (`BadCertificateRevocationUnknown`, `BadCertificateIssuerRevocationUnknown`) or an incomplete chain (`BadCertificateChainIncomplete`) accepted? Default: refused, as only `BadCertificateUntrusted` is accepted (SDS-OPC-55, 58).
- **Q-26** [RAISE TO FDS] @ivu — How are values rounded and how is overflow handled when converting to an integer tag data type or server data type (SDS-OPC-87, 115)? Default: round to nearest with midpoints to even, and overflow is a conversion failure (Bad quality on read, `ConversionFailed` on write).
- **Q-27** [RAISE TO FDS] @ivu — What is replied when the Write service call is still in flight at the reply deadline (SDS-OPC-191)? Default: `BadTimeout` at the deadline, the later server result is discarded and logged at Warning, while the server may still apply the value.

## Changelog

- 0.1.0 2026-12-10 @ivu — Initial draft (drafted by sds-writer) against FDS 0.4.0: SDS-OPC-01 … 168 cover every live FDS line, a coverage table is in Notes, and Q-01 … Q-21 are open.
- 0.2.0 2026-12-10 @ivu — Re-baselined on FDS 0.5.0 and applied spec review (drafted by sds-writer). Owner decisions of 2026-12-10: scaling stays here (Q-01 resolved, 94 struck, 169 … 171 added for 14.4 … 14.6), Bad timestamp is the last server contact (81 re-traced to 12.7, 172, 173 added), warnings for insecure settings (174 … 178 for groups 24 and 25, no UserName-with-None check existed to remove), and 74, 80, 165 … 168 checked against the confirmed FDS Q-14 defaults. Review fixes: 800 ms Bad budget with own reader and channel (180 … 183), ServerSilent keeps Reconnecting (127, 168), only `CloseAsync` raises Stopped (128, 179), retry delay ignores periods ≤ 0 (133, 134, 184), one per-tag add routine (185, 186, 15, 33, 73, 76, 114, 187), atomic write state with a 4500 ms deadline (117, 120, 188 … 191), filter generation and record at filter time (86, 192 … 194), broker start retry and first-connect republish (103, 195, 196), bounded Bad wait on stop and shutdown (163, 164), and edits to 06, 27, 31, 34, 36, 37, 41, 42, 50, 53, 55, 56, 58, 59, 62, 97, 98, 129, 132, 137, 139, 141, 145, 151, 156, 160 … 162, 166, 167. Added Terms, Out of scope, and Q-22 … Q-27, extended Q-05, Q-07, Q-10, Q-11, Q-14, Q-15, Q-20, reclassified Q-16, Q-19, Q-21 as [RAISE TO FDS], and rebuilt the coverage table from the line references.
- 0.3.0 2026-12-10 @ivu — Owner decision of 2026-12-10 (drafted by sds-writer): the value queue moves after conversion, filtering, and scaling, which run CPU-only in `OnDataChangeNotificationAsync`, so only broker I/O sits behind the value channel. Struck 192 … 194 and the filter generation term (FDS-OPC-10.4 stays covered by 69). `RawTagValue` [PROPOSED] is replaced by `QueuedTagValue` [PROPOSED], kept for `ReceivedAt` (150, 182) because `TagValueChanged` is the message contract. Rewrote 91, 99, 103, 138, 150, 182, named the existing `LinearScaler.TryScale` in 92, and added 197 (non-blocking callback), 198 (per-message publish isolation, FDS-OPC-19.6), and 199 (multi-writer channel options, as the callback and `BrokerAvailable` both write). Added the Queued value and Value channel terms, extended Q-06 and Q-20, and updated Notes and the coverage table.
