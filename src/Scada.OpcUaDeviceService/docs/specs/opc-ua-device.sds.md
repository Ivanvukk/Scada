---
title: OPC UA device service
level: SDS
area: OPC
project: Scada.OpcUaDeviceService
parents: [opc-ua-device.fds.md]
status: In Review
owner: "@ivu"
version: 0.35.0
last_updated: 2026-12-23
---

# OPC UA device service — Software Design

FDS 0.27.0 ([opc-ua-device.fds.md](opc-ua-device.fds.md)) is implemented as a .NET 10 hosted service in the `Scada.OpcUaDeviceService` namespaces (root, `Configuration`, `OpcUa`, `Processing`, `Messaging`) on OPC Foundation client SDK 2.0.3 and `RabbitMQ.Client` 7.3.0 ([ADR-0001](../../../../docs/adr/0001-rabbitmq-client-library.md)) and the wire contract of [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md), using the `Scada.Domain` device and tag types.

## Terms

- **Attempt start:** the start of `OpcUaConnection.ConnectAsync`, which makes one attempt (SDS-OPC-309, see Q-20).
- **Failure path:** the `OpcUaDeviceWorker` branch of SDS-OPC-41 that runs when `ConnectAsync` throws or `OpcUaConnection.Completion` completes.
- **Retry delay** [PROPOSED]**:** the worker's wait before loading the configuration again after a load failure (also a failed reload with a loaded configuration, which keeps the state) or while `Misconfigured` (SDS-OPC-133, 134, 184, 208, 293).
- **Command override** [PROPOSED]**:** the last start command (start override) or stop command (stop override) received since process start, held in memory by `OpcUaDeviceWorker`. A start override never overrides `Device.IsEnabled` false (SDS-OPC-06, 200).
- **Configuration checks:** after each configuration load, the device type check (SDS-OPC-204), the validation of SDS-OPC-13, and the credential check (SDS-OPC-205), in that order, whether or not the device is enabled.
- **Integer type:** `Tag.DataType` `Byte` (`System.Byte`, SDS-OPC-253), `Int16`, `Int32`, `Int64`, `UInt16`, `UInt32`, or `UInt64` on reads, and a `BuiltInType` from `SByte` to `UInt64` on writes.
- **Non-finite value:** as in the FDS, a `float` or `double` for which `double.IsFinite` is false.
- **Last server contact:** as in the FDS, held in `OpcUaConnection.LastServerContact` [PROPOSED].
- **Bad publication:** one `TagValueChanged` with `Quality.Bad` and a `null` value per tag passed to `TagValuePipeline.PublishAllBadAsync` (SDS-OPC-162, 212).
- **Tag-error path:** `TagValuePipeline.PublishTagErrorAsync` [PROPOSED] (SDS-OPC-74).
- **Per-tag add routine:** `MonitoredTags.AddTagAsync` (SDS-OPC-185).
- **Queued value:** one `QueuedTagValue` (`Processing/QueuedTagValue.cs`), holding a ready-to-publish `TagValueChanged` and the UTC `ReceivedAt` of its notification.
- **Value channel:** the bounded `Channel<QueuedTagValue>` of `TagValuePipeline`, from `OnDataChangeNotificationAsync` to the value reader. It is the FDS value queue.
- **Value reader, Bad reader:** the two reader tasks of `TagValuePipeline`, one for the value channel and one for the priority channel.
- **Current value:** the last converted value, quality, and timestamp of a tag, held by `TagValuePipeline` (SDS-OPC-104).
- **Overflow episode:** as in the FDS, ending when the value channel holds at most 50 % of the value channel capacity (SDS-OPC-230, 331).
- **Drop counters** [PROPOSED]**:** the total drop counter and the episode drop counter of `TagValuePipeline`, both incremented by the `itemDropped` callback of the value channel (SDS-OPC-227).
- **Republish-pending flag** [PROPOSED]**:** a `TagValuePipeline` flag, set when an overflow episode ends and cleared by the republish of SDS-OPC-235.
- **Broker-down flag** [PROPOSED]**:** a `TagValuePipeline` flag, set from construction and on `BrokerUnavailable` until the next `BrokerAvailable` (SDS-OPC-237, 240).
- **Reply deadline:** as in the FDS, 5000 ms after the receipt of a write request.
- **Write cutoff** [PROPOSED]**:** 4500 ms after the receipt of a write request, when `WriteRequestHandler` decides the reply of a request without a server result, leaving 500 ms of the reply deadline for delivery (see Q-28).
- **Cause key** [PROPOSED]**:** the fixed string that is the `ConditionId` of a System alarm and the `EventType` of its event records (SDS-OPC-384).
- **Credential item:** one of `CredentialId`, the credential itself, `UserName`, `Password`, or `CertificatePath`.

## Design

### Configuration loading

- **SDS-OPC-01** (FDS-OPC-01.1) `OpcUaDeviceWorker.ExecuteAsync` shall call `IDeviceConfigurationProvider.GetConfigurationAsync` before the first connection attempt.
- **SDS-OPC-02** (FDS-OPC-01.2) `ManagementServiceConfigurationProvider` [PROPOSED] shall implement `IDeviceConfigurationProvider` with a typed `HttpClient` calling `GET /api/devices/{id}/configuration`, relative to `ManagementService:BaseUrl` [PROPOSED] including any path prefix such as `https://host/mgmt/`, over HTTPS (ADR-0002).
- **SDS-OPC-302** (FDS-OPC-05.4, 17.22, 19.7) While connecting or connected, `OpcUaDeviceWorker` shall run a reload beside command and `Completion` handling, cancelling and restarting it on a stop, configuration command, attempt end, or connection end.
- **SDS-OPC-295** (FDS-OPC-19.7) The typed `HttpClient` of `ManagementServiceConfigurationProvider` shall use a 5000 ms `Timeout`, so a timeout counts as a load failure for SDS-OPC-292 and 293.
- **SDS-OPC-296** (FDS-OPC-01.2) On every load, `ManagementServiceConfigurationProvider` shall treat a `ManagementService:BaseUrl` that is not https as a load failure.
- **SDS-OPC-297** (FDS-OPC-01.2) `ManagementServiceConfigurationProvider` shall read the response body as `{ "device": <Device>, "tags": [<Tag>, …] }` with `MessageSerializer.Options`, with `device.settings` as a JSON string.
- **SDS-OPC-03** (FDS-OPC-01.2) The served device id shall come from config key `Device:Id` [PROPOSED], set per container by environment variable `Device__Id`.
- **SDS-OPC-351** (FDS-OPC-01.2) `DeviceIdConfiguration` [PROPOSED] (`Configuration/DeviceIdConfiguration.cs`, `internal static`) shall hold the key `Device:Id` and `TryRead`, the only place that reads the device id (see docs/opc-ua-device-refactoring.md R1).
- **SDS-OPC-04** (FDS-OPC-01.2, 01.6, 01.7) `Program` shall register `ManagementServiceConfigurationProvider` outside Development and `AppSettingsDeviceConfigurationProvider` only in Development.
- **SDS-OPC-05** (FDS-OPC-01.3) `OpcUaDeviceWorker` shall create no `OpcUaConnection` for a `Device.DeviceType` other than `DeviceType.OpcUa`.
- **SDS-OPC-06** (FDS-OPC-01.4) While `Device.IsEnabled` is false, `OpcUaDeviceWorker` shall wait on its command channel without creating an `OpcUaConnection`, whatever the command override.
- **SDS-OPC-07** (FDS-OPC-01.5) `OpcUaDeviceWorker` shall pass to `OpcUaConnection` only tags with `Tag.IsEnabled` true and `Tag.TagType` `Input` or `Output`.

### Settings validation

- **SDS-OPC-08** (FDS-OPC-02.1, 02.3, 02.4) `OpcUaSettings.Validate` shall keep its checks of the `EndpointUrl` scheme, `PublishingInterval` > 0, and `SessionTimeout` > 0.
- **SDS-OPC-09** (FDS-OPC-02.2) `OpcUaSettings.Validate` shall add an error when `SecurityMode` is not a defined `OpcUaSecurityMode` value.
- **SDS-OPC-10** (FDS-OPC-02.6) `OpcUaDeviceValidator` [PROPOSED] (`Configuration/OpcUaDeviceValidator.cs`) shall turn the `InvalidOperationException` of `DeviceSettingsSerializer.Deserialize<OpcUaSettings>` into a validation error.
- **SDS-OPC-11** (FDS-OPC-02.7) `OpcUaDeviceValidator` shall add an error when `Device.ReconnectPeriod` is ≤ 0.
- **SDS-OPC-267** (FDS-OPC-02.12) `OpcUaSettings.Validate` shall add an error when `SilenceLimit` [PROPOSED] is ≤ 1000.
- **SDS-OPC-270** (FDS-OPC-02.13) `OpcUaSettings.Validate` shall add an error when `SilenceLimit` [PROPOSED] is ≤ 2 × `PublishingInterval`.
- **SDS-OPC-12** (FDS-OPC-02.8) `OpcUaDeviceValidator` shall add an error when `Device.Authentication` is not a defined `DeviceAuthentication` value.
- **SDS-OPC-13** (FDS-OPC-02.5) `OpcUaDeviceValidator.Validate` [PROPOSED] shall return the `Device` errors and every `OpcUaSettings.Validate` error in one list.
- **SDS-OPC-14** (FDS-OPC-02.5) `OpcUaDeviceWorker` shall write one Error log entry per validation error with `{DeviceName}` and `{ValidationError}`.
- **SDS-OPC-15** (FDS-OPC-02.9, 02.10, 11.6, 11.7) `AddTagAsync` shall route a tag with `Tag.ScanRate` ≤ 0 or `Tag.Deadband` < 0 to the tag-error path instead of monitoring it.
- **SDS-OPC-256** (FDS-OPC-02.11) `OpcUaDeviceValidator.Validate` shall add no error for any tag, so an invalid tag leaves the device settings and every other tag valid.

### Configuration defaults

- **SDS-OPC-16** (FDS-OPC-03.1) `Device.ReconnectPeriod` shall keep its initializer of 5000 ms, which applies when the configuration omits the property.
- **SDS-OPC-17** (FDS-OPC-03.2, 03.4, 03.5) `OpcUaSettings` shall keep its initializers `SecurityMode = SignAndEncrypt`, `SessionTimeout = 60000`, and `AutoAcceptUntrustedCertificates = false`.
- **SDS-OPC-18** (FDS-OPC-03.3) The `OpcUaSettings.PublishingInterval` initializer shall change from 1000 ms to 500 ms.
- **SDS-OPC-266** (FDS-OPC-03.8) `OpcUaSettings.SilenceLimit` [PROPOSED] (`int`, ms) shall have the initializer 2000, which applies when the configuration omits the property.
- ~~**SDS-OPC-19**~~ Removed in 0.4.0 — FDS-OPC-03.6 struck, defaults apply.
- ~~**SDS-OPC-20**~~ Removed in 0.4.0 — FDS-OPC-03.7 struck, defaults apply.

### Credentials

- **SDS-OPC-21** (FDS-OPC-04.1) `OpcUaUserIdentityFactory` shall fetch the credential with `ICredentialProvider.GetCredentialAsync(Device.CredentialId)` only for `DeviceAuthentication.UserName` or `Certificate`.
- **SDS-OPC-22** (FDS-OPC-04.1) `ConfigurationCredentialProvider` shall be the secret store adapter, reading section `Credentials:{CredentialId}` from user secrets in Development and environment variables in containers (see Q-17).
- **SDS-OPC-23** (FDS-OPC-04.2) `OpcUaSettings` shall have no credential properties, so `Device.CredentialId` stays the only credential link in the device configuration.
- **SDS-OPC-24** (FDS-OPC-04.3, 04.8) Log calls and exception messages shall never take `DeviceCredential.Password`, `DeviceCredential.CertificatePassword`, or private-key material as an argument.
- **SDS-OPC-25** (FDS-OPC-04.4) `PfxCertificateProvider` shall keep loading the user certificate with `X509KeyStorageFlags.EphemeralKeySet` and never add it to an OPC UA certificate store.
- **SDS-OPC-26** (FDS-OPC-04.4) `OpcUaUserIdentityFactory` shall hold the `DeviceCredential` only as a local variable of `CreateAsync` and never serialize it.
- **SDS-OPC-27** (FDS-OPC-04.5, 04.8) `OpcUaUserIdentityFactory` shall throw `CredentialException` [PROPOSED] naming `Device.Name` and the missing credential item, never a secret value.
- **SDS-OPC-28** (FDS-OPC-04.5, 04.6) `OpcUaUserIdentityFactory` shall treat a null or empty `DeviceCredential.Password` as a missing item for `UserName` authentication.
- **SDS-OPC-257** (FDS-OPC-04.7) After a `CredentialException`, the retry delay of SDS-OPC-208 shall equal `Device.ReconnectPeriod`, which is above 0 because validation precedes the credential check.

### Runtime configuration and control

- **SDS-OPC-29** (FDS-OPC-05.1, 05.2, 05.4, 05.6, 05.7, 05.8) `ManagementMessageConsumer` [PROPOSED] (`Messaging/`) shall consume `DeviceConfigurationChanged`, `TagConfigurationChanged`, `StartDevice`, and `StopDevice` from queue `scada.device.{Device:Id}` (ADR-0002).
- **SDS-OPC-30** (FDS-OPC-05.1, 05.2, 05.4, 05.6, 05.7, 05.8) `ManagementMessageConsumer` shall write each message as a `DeviceCommand` [PROPOSED] into a single-reader `Channel<DeviceCommand>` that `OpcUaDeviceWorker` reads.
- ~~**SDS-OPC-31** (FDS-OPC-05.1, 17.15) On a device-config command, `OpcUaDeviceWorker` shall close the current `OpcUaConnection` before reloading.~~ Replaced by SDS-OPC-290 (FDS-OPC-05.10).
- **SDS-OPC-290** (FDS-OPC-05.1, 05.10, 17.15) On a device-config command, `OpcUaDeviceWorker` shall reload the configuration first and only after success close the `OpcUaConnection` with `CloseAsync` and restart its loop without delay.
- **SDS-OPC-32** (FDS-OPC-05.2) On a tag-config command, `OpcUaDeviceWorker` shall reload the configuration and pass the new active tags to `OpcUaConnection.ApplyTagsAsync` [PROPOSED].
- **SDS-OPC-294** (FDS-OPC-05.2, 05.9) If the reload fails on a tag-config command, `OpcUaDeviceWorker` shall not call `ApplyTagsAsync`, so the current tags stay applied.
- **SDS-OPC-292** (FDS-OPC-05.9) If a reload fails while a configuration is loaded, `OpcUaDeviceWorker` shall keep the `OpcUaConnection`, `State`, and loaded configuration unchanged and log the failure per SDS-OPC-141.
- **SDS-OPC-317** (FDS-OPC-05.9, 18.4) `OpcUaDeviceWorker` shall call `IDeviceConfigurationProvider.GetConfigurationAsync` inside the `StartLoad` wrapper of `TryLoadAsync` and `ReloadAsync`, so a synchronous throw counts as a failed load.
- **SDS-OPC-293** (FDS-OPC-05.9, 19.1) After a failed reload while a configuration is loaded, `OpcUaDeviceWorker` shall retry the reload after the retry delay of SDS-OPC-133 until it succeeds.
- **SDS-OPC-301** (FDS-OPC-05.9) While a failed device-config reload is pending, `OpcUaDeviceWorker` shall handle a tag-config command as a device reload.
- **SDS-OPC-298** (FDS-OPC-18.4) Through `IDeviceStatePublisher.ReportConfigurationOutdated` [PROPOSED], `OpcUaDeviceWorker` shall set `configurationOutdated` on a failed reload with a loaded configuration and clear it on the next successful load.
- **SDS-OPC-355** (FDS-OPC-05.1, 05.4, 05.10, 17.15) `OpcUaDeviceWorker.ReloadDeviceConfigAsync` [PROPOSED] shall handle a device-config command for both the connecting and the connected loop, with a caller-given action run before leaving the loop (see docs/opc-ua-device-refactoring.md R3).
- **SDS-OPC-356** (FDS-OPC-05.2, 05.4) `OpcUaDeviceWorker` shall contain no `goto case`, so a tag-config command followed by a stop in the connected loop calls `StopAsync` directly.
- **SDS-OPC-33** (FDS-OPC-05.2) `ApplyTagsAsync` shall diff tags by `Tag.Id`, remove the items of removed or changed tags, and add new or changed tags through `AddTagAsync` on the existing `ISubscription`.
- **SDS-OPC-254** (FDS-OPC-05.2, 15.8) `ApplyTagsAsync` shall evict the current values of removed tags with `TagValuePipeline.RemoveTags` [PROPOSED], so SDS-OPC-103 and 235 never republish them.
- **SDS-OPC-287** (FDS-OPC-05.2, 11.6, 15.8) `OpcUaConnection` shall keep tags on the tag-error path in its tag diff, so removed ones reach `RemoveTags` and unchanged ones are not reported again.
- **SDS-OPC-273** (FDS-OPC-05.1, 05.2) A command message shall carry only `deviceId`, with its message name in the AMQP `type` property (ADR-0002).
- **SDS-OPC-281** (FDS-OPC-05.1, 05.2) On a configuration command message, `OpcUaDeviceWorker` shall reload the configuration over HTTPS (ADR-0002).
- **SDS-OPC-274** (FDS-OPC-05.1, 05.8) `ManagementMessageConsumer` shall declare queue `scada.device.{Device:Id}` durable (ADR-0002).
- **SDS-OPC-282** (FDS-OPC-16.1) `WriteRequestConsumer` shall declare queue `scada.device.{Device:Id}.write` non-durable and exclusive (ADR-0002 amendment 9).
- **SDS-OPC-34** (FDS-OPC-05.8) While `Device.IsEnabled` is true and `State` is not `Misconfigured`, on a start command `OpcUaDeviceWorker` shall set a start override and start a connection attempt (see FDS Q-44).
- **SDS-OPC-35** (FDS-OPC-05.4) On a stop command, `OpcUaDeviceWorker` shall call `OpcUaConnection.CloseAsync` [PROPOSED] after the Bad publication of SDS-OPC-163.
- **SDS-OPC-36** (FDS-OPC-05.5) While the command override is a stop override, `OpcUaDeviceWorker` shall start no connection attempt, until the next start override or process start (see FDS Q-44).
- **SDS-OPC-285** (FDS-OPC-05.4, 17.22) On a stop command in any device state, including the retry wait after a failed attempt or load, `OpcUaDeviceWorker` shall set device state `Stopped`.
- **SDS-OPC-289** (FDS-OPC-17.8, 17.23, 17.22) After a stop command, the result of a later configuration load shall set `Misconfigured` or `Faulted` as after any other load.
- **SDS-OPC-200** (FDS-OPC-05.6) On a start command while `Device.IsEnabled` is false, `OpcUaDeviceWorker` shall create no `OpcUaConnection` and leave the command override unchanged (see Q-29).
- **SDS-OPC-201** (FDS-OPC-05.7) On a start command while `Device.IsEnabled` is false, `OpcUaLog.StartIgnoredDisabled` [PROPOSED] shall log a Warning with `{DeviceName}`.

### Connection and session

- **SDS-OPC-37** (FDS-OPC-06.1) `ConnectAsync` shall call `ManagedSessionBuilder.UseEndpoint` with `EndpointUrl`, `OpcUaMapper.ToMessageSecurityMode(SecurityMode)`, and a `null` security policy (see FDS Q-11 and SDS Q-20).
- **SDS-OPC-38** (FDS-OPC-06.2) `ConnectAsync` shall call `WithSessionTimeout` with `OpcUaSettings.SessionTimeout` in milliseconds.
- **SDS-OPC-39** (FDS-OPC-06.3) `ConnectAsync` shall call `WithSessionName` with `Scada.` followed by `Device.Name`.
- ~~**SDS-OPC-40**~~ Removed in 0.18.0 — the SDK no longer waits between attempts, replaced by SDS-OPC-309.
- **SDS-OPC-41** (FDS-OPC-06.4, 06.5) When `ConnectAsync` throws or `Completion` completes, `OpcUaDeviceWorker` shall dispose the connection and start the next `ConnectAsync` after `Device.ReconnectPeriod` minus the time elapsed since that event, without a limit on attempts.
- **SDS-OPC-42** (FDS-OPC-06.4, 17.24) `OpcUaConnection.Completion` shall complete with reason `Disconnected` when `ManagedSession.ConnectionStateChanged` reports `ConnectionState.Disconnected` (see SDS Q-20, Q-39).
- **SDS-OPC-309** (FDS-OPC-06.4, 06.5) `OpcUaConnection` shall pass `NoRetryReconnectPolicy`, an `IReconnectPolicy` whose next-delay methods return null, to `WithReconnectPolicy`, so `ConnectAsync` makes one attempt and the SDK never reconnects on its own (see Q-39).
- **SDS-OPC-306** (FDS-OPC-08.4, 08.5) `ConnectAsync` shall switch the host name check on with `ManagedSessionBuilder.WithCheckDomain(true)` [PROPOSED], because the builder default is `CheckDomain = false` (see Q-20).
- **SDS-OPC-43** (FDS-OPC-06.7) On `stoppingToken` cancellation, `OpcUaDeviceWorker` shall call `OpcUaConnection.CloseAsync`, which calls `ManagedSession.CloseAsync`.
- **SDS-OPC-179** (FDS-OPC-17.24, 17.25, 17.26) `OpcUaConnection.DisposeAsync` shall close the `ManagedSession` within 1000 ms, then dispose it, without raising `StateChanged`.
- **SDS-OPC-310** (FDS-OPC-06.7, 19.4, 19.5) `OpcUaDeviceWorker.PublishBadThenCloseAsync` shall pass `OpcUaConnection.CloseAsync` a token cancelled after 1000 ms instead of `CancellationToken.None`, as in SDS-OPC-179.

### Application certificate

- **SDS-OPC-44** (FDS-OPC-07.1) `OpcUaApplicationFactory.CreateAsync` shall run before every connection attempt and call `CheckApplicationInstanceCertificatesAsync` with `silent: true`, which creates a missing certificate.
- **SDS-OPC-45** (FDS-OPC-07.2) `OpcUaApplicationFactory` shall replace `CreateDefaultApplicationCertificates` with one `CertificateIdentifier` of type `RsaSha256ApplicationCertificateType` and key size 2048 (see Q-21).
- **SDS-OPC-46** (FDS-OPC-07.3) The certificate subject shall stay `CN=Scada.OpcUaDeviceService, DC=` followed by `Utils.GetHostName()`.
- **SDS-OPC-47** (FDS-OPC-07.4) `ApplicationInstance.Build` shall keep the application URI `urn:{Utils.GetHostName()}:Scada.OpcUaDeviceService`.
- **SDS-OPC-48** (FDS-OPC-07.5, 08.6) The PKI root shall come from config key `OpcUa:PkiRoot` [PROPOSED], defaulting to `pki` under `ContentRootPath`.
- **SDS-OPC-49** (FDS-OPC-07.5, 08.6) The shipped Docker Compose file `deploy/opcua-device-service/compose.yaml` shall mount `OpcUa:PkiRoot` as a per-device named volume.
- **SDS-OPC-50** (FDS-OPC-07.5) The shipped Docker Compose file shall give each device container a fixed `hostname`.
- **SDS-OPC-342** (FDS-OPC-07.5) The Compose file shall mount the per-device volume on `/home/app`, which the non-root `app` user owns, and set `OpcUa__PkiRoot` to `/home/app/pki`.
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
- **SDS-OPC-63** (FDS-OPC-09.4) A `ServiceResultException` from `ManagedSessionBuilder.ConnectAsync` with `StatusCode` BadUserAccessDenied, BadIdentityTokenInvalid, BadIdentityTokenRejected, or BadUserSignatureInvalid, meaning a rejected user identity, shall take the failure path, which sets `DeviceState.Faulted`.
- **SDS-OPC-64** (FDS-OPC-09.5) The failure path shall log a `ServiceResultException` with its `StatusCode` as structured property `{StatusCode}`.
- **SDS-OPC-65** (FDS-OPC-09.6, 09.7) `FileNotFoundException` and `CryptographicException` from the `PfxCertificateProvider` constructor shall propagate unchanged to the failure path.

### Data acquisition

- **SDS-OPC-66** (FDS-OPC-10.1) `ConnectAsync` shall create exactly one `ISubscription` with `ManagedSession.AddSubscription` and add every active tag to it through `AddTagAsync`.
- **SDS-OPC-67** (FDS-OPC-10.2) The subscription options shall set `PublishingInterval` from `OpcUaSettings.PublishingInterval` and `PublishingEnabled` to true.
- **SDS-OPC-307** (FDS-OPC-10.2) The subscription option `LifetimeCount` [PROPOSED] shall be the larger of 3 × `KeepAliveCount` (SDS-OPC-165) and `OpcUaSettings.SessionTimeout` divided by `PublishingInterval`, rounded up.
- **SDS-OPC-368** (FDS-OPC-06.1, 06.2, 06.3, 08.4, 08.5, 10.2, 22.5, 23.9, 23.10) `SubscriptionSettings` (`OpcUa/SubscriptionSettings.cs`, internal static class) shall hold the subscription and session option calculation of SDS-OPC-37 to 39, 67, 158, 165, 286, 306, and 307, called by `OpcUaConnection`.
- **SDS-OPC-68** (FDS-OPC-10.3) Each monitored item's options shall set `SamplingInterval` from `Tag.ScanRate`.
- **SDS-OPC-69** (FDS-OPC-10.4) `DeadbandFilter.Reset` shall be called before monitored items are added and on every `ConnectionState.Connected` event.
- ~~**SDS-OPC-70**~~ Removed in 0.7.0 — FDS-OPC-10.5 struck, queue size is per device (SDS-OPC-258).
- ~~**SDS-OPC-71**~~ Removed in 0.7.0 — FDS-OPC-10.6 struck, overflow policy is per device (SDS-OPC-259).
- **SDS-OPC-258** (FDS-OPC-10.8, 10.10) `OpcUaSettings.QueueSize` [PROPOSED] (`uint?`) shall set the `QueueSize` option of every monitored item added by `AddTagAsync` when not null, and no option when null (see SDS Q-15).
- **SDS-OPC-259** (FDS-OPC-10.9, 10.11) `OpcUaSettings.DiscardOldest` [PROPOSED] (`bool?`) shall set the `DiscardOldest` option of every monitored item added by `AddTagAsync` when not null, true meaning discard-oldest, and no option when null (see SDS Q-15).
- **SDS-OPC-72** (FDS-OPC-10.7) Each monitored item shall use `TagAddressResolver.Resolve(Tag.Address, NamespaceUris)` as its node with attribute `Value`.
- ~~**SDS-OPC-316**~~ Removed in 0.21.0 — under SDS-OPC-309 the SDK never reactivates a session, so `RefreshValuesOnRecovery` never fires, replaced by SDS-OPC-328.
- **SDS-OPC-328** (FDS-OPC-10.4) Each `ConnectAsync` shall create a new subscription with new monitored items through `AddTagAsync`, whose first notification is published regardless of `DeadbandFilter` because SDS-OPC-69 reset it.
- **SDS-OPC-185** (FDS-OPC-05.2, 10.1, 10.3, 10.7, 11.1, 11.4) `MonitoredTags.AddTagAsync` shall be the only routine that adds a monitored item, called by both `ConnectAsync` and `ApplyTagsAsync`.
- **SDS-OPC-369** (FDS-OPC-05.2, 10.1) `MonitoredTags` (`OpcUa/MonitoredTags.cs`) shall be created per session by `OpcUaConnection.ConnectAsync` with the constructor arguments of the Notes entry "MonitoredTags constructor".
- **SDS-OPC-370** (FDS-OPC-05.2, 10.1, 10.3) `MonitoredTags` shall hold the tag diff and its caches, `ApplyTagsAsync`, and `AddTagAsync`.
- **SDS-OPC-371** (FDS-OPC-10.3, 11.1, 16.3) `MonitoredTags` shall hold the output data type read through the passed `IAsyncTypeTable`, the value kind read switched on by its flag, the tag error publishing, and the item options.
- **SDS-OPC-372** (FDS-OPC-05.2, 10.1, 23.7) `OpcUaConnection` shall keep the session lifecycle, the SDK callbacks, and the watchdog, record server contact, and delegate to `MonitoredTags.ProcessValues` and `MonitoredTags.ReportRejectedItems` for the tags.
- **SDS-OPC-373** (FDS-OPC-10.1) `OpcUaConnection` shall have no internal settable test seam, so tests construct `MonitoredTags` instead.
- **SDS-OPC-374** (FDS-OPC-05.2) `MonitoredTags.IsChanged` shall compare one record projection of the monitored `Tag` properties instead of comparing them one by one.
- **SDS-OPC-375** (FDS-CMP-04.6) `NodeReader` shall return an internal `AnalogItem` record, not the wire type, which the discovery result mapping converts.
- **SDS-OPC-376** (FDS-CMP-03.8) `OpcUaConnection`, `internal` because the delegate uses internal types, shall receive a delegate that publishes a discovery result instead of the concrete `DiscoveryResultPublisher`.
- ~~**SDS-OPC-192**~~ Removed in 0.3.0 — filtering runs before the queue, no filter generation needed.
- ~~**SDS-OPC-193**~~ Removed in 0.3.0 — filtering runs before the queue, no filter generation needed.
- ~~**SDS-OPC-194**~~ Removed in 0.3.0 — filtering runs before the queue, no filter generation needed.

### Tag errors

- **SDS-OPC-73** (FDS-OPC-11.1, 11.3) `AddTagAsync` shall catch a `TagAddressResolver.Resolve` exception, send that tag to the tag-error path, and return without throwing.
- **SDS-OPC-74** (FDS-OPC-11.1, 11.4, 11.6) `TagValuePipeline.PublishTagErrorAsync` [PROPOSED] shall enqueue `TagValueChanged` with `Quality.Bad`, a `null` value, and the current time of the injected `TimeProvider` on the priority channel.
- **SDS-OPC-360** (FDS-OPC-02.9, 02.10, 11.6, 11.7, 14.4, 14.5, 14.15) `TagValidator.Validate` [PROPOSED] (`Configuration/TagValidator.cs`, `internal static string? Validate(Tag)`) shall hold the tag rules of SDS-OPC-15, 169, and 170, moved unchanged from `OpcUaConnection.TagError` (see docs/opc-ua-device-refactoring.md R5a).
- **SDS-OPC-361** (FDS-OPC-11.6, 11.7) `AddTagAsync` shall take the tag-error reason from `TagValidator.Validate`, which holds every tag rule formerly checked inside `OpcUaConnection`.
- **SDS-OPC-283** (FDS-OPC-11.1) No caller of `TagValuePipeline.PublishTagErrorAsync` shall await its broker confirmation.
- **SDS-OPC-75** (FDS-OPC-11.2) An address parse failure shall be logged at Error with `{TagName}`, `{TagId}`, and `{Address}`.
- ~~**SDS-OPC-76**~~ Removed in 0.11.0 — SDK 2.0.3 creates items in the background, replaced by SDS-OPC-276.
- ~~**SDS-OPC-77**~~ Removed in 0.11.0 — replaced by SDS-OPC-277.
- **SDS-OPC-276** (FDS-OPC-11.4) `AddTagAsync` shall send a tag to the tag-error path when `TryAddMonitoredItem` returns false.
- **SDS-OPC-284** (FDS-OPC-11.4) On `Created` or `Modified`, `OnSubscriptionStateChangedAsync` shall send each item that is not `Created` and whose `IMonitoredItem.Error` is Bad to the tag-error path.
- **SDS-OPC-288** (FDS-OPC-11.4, 11.7) `OpcUaConnection` shall remove each rejected monitored item from the subscription with `TryRemove`.
- **SDS-OPC-277** (FDS-OPC-11.5) A refused or rejected monitored item shall be logged at Error with `{TagName}`, `{TagId}`, and `{StatusCode}`, which is `BadMonitoredItemIdInvalid` when `TryAddMonitoredItem` returned false.

### Quality and timestamps

- **SDS-OPC-78** (FDS-OPC-12.1, 12.2, 12.3) `OpcUaMapper.ToQuality` shall keep mapping `StatusCode.IsGood` to Good, `StatusCode.IsUncertain` to Uncertain, and every other code to Bad.
- **SDS-OPC-79** (FDS-OPC-12.4, 12.5) `TagValueProcessor.Evaluate` shall use `SourceTimestamp`, falling back to its `publishTime` parameter when `SourceTimestamp.IsNull`.
- ~~**SDS-OPC-80**~~ Removed in 0.18.0 — SDK Reconnecting no longer occurs, replaced by SDS-OPC-311.
- **SDS-OPC-311** (FDS-OPC-12.6, 17.24, 17.26) Connection loss shall be detected by the earlier of `ConnectionState.Disconnected` (SDS-OPC-42) and the silence watchdog of SDS-OPC-265, each followed by SDS-OPC-161.
- **SDS-OPC-81** (FDS-OPC-12.7) `PublishAllBadAsync` shall stamp every Bad message with the timestamp passed to it as parameter.
- **SDS-OPC-172** (FDS-OPC-12.7) `SetState` shall pass `OpcUaConnection.LastServerContact` as the Bad timestamp when entering `Connecting` from `Connected` after `Completion` reason `Disconnected` or `ServerSilent`.
- **SDS-OPC-173** (FDS-OPC-12.7, 23.7) On every `StateChanged(Connected)`, `OpcUaConnection` shall raise `LastServerContact` to the time of that event when that time is later (see Q-22).

### Change filtering

- **SDS-OPC-82** (FDS-OPC-13.1, 13.2, 13.6) `DeadbandFilter.IsWithinDeadband` shall suppress a numeric value only while `Math.Abs(new − last)` is less than `Tag.Deadband`, whose default is 0 (see FDS Q-30).
- **SDS-OPC-83** (FDS-OPC-13.3) `DeadbandFilter` shall suppress a value when `Equals(last, new)` holds, or `JsonNode.DeepEquals` for a `JsonNode` (SDS-OPC-327), and the quality is unchanged.
- **SDS-OPC-84** (FDS-OPC-13.4) `DeadbandFilter.ShouldSend` shall pass any value whose quality differs from the last published quality of its tag.
- **SDS-OPC-85** (FDS-OPC-13.5) `DeadbandFilter` shall pass a value that `NumericValue.TryToDouble` rejects as non-numeric whenever it differs from the last published value.
- **SDS-OPC-86** (FDS-OPC-13.1, 13.2, 13.3, 13.4, 13.5) `DeadbandFilter.ShouldSend` shall compare the converted, unscaled value and record it as last published when it passes, before broker confirmation (see FDS Q-30).
- **SDS-OPC-365** (FDS-OPC-13.2, 13.5, 14.3) `NumericValue.TryToDouble` [PROPOSED] (`Processing/NumericValue.cs`, `internal static`) shall convert the CLR types `sbyte` to `decimal` to `double` and reject any other type (see docs/opc-ua-device-refactoring.md R5c).
- **SDS-OPC-366** (FDS-OPC-13.2, 13.5, 14.3) `DeadbandFilter` and `TagValueProcessor.TryScale` shall use `NumericValue.TryToDouble`, replacing the private `DeadbandFilter.TryToDouble`.

### Value conversion

- **SDS-OPC-87** (FDS-OPC-14.1) `TagValueConverter.TryConvert` (`Processing/TagValueConverter.cs`) shall convert each value to the CLR type of `Tag.DataType` with `Convert.ChangeType` and `CultureInfo.InvariantCulture`, except for integer types (SDS-OPC-215 … 217).
- **SDS-OPC-88** (FDS-OPC-14.1, 14.13, 14.14) `TagValueConverter` shall map `LocalizedText` to its `Text` (empty string when it has none, SDS-OPC-305) and `DateTime` to an ISO 8601 UTC string.
- ~~**SDS-OPC-89**~~ Removed in 0.19.0 — FDS 0.19.0 supports arrays and structures, replaced by SDS-OPC-319 … 326.
- **SDS-OPC-319** (FDS-OPC-14.17) `TagValueConverter.TryConvert` shall map a `Variant` with `ValueRank` other than `Scalar` to a `JsonArray` [PROPOSED] (`System.Text.Json.Nodes`) holding its elements, converted as in SDS-OPC-88.
- **SDS-OPC-320** (FDS-OPC-14.18) `TagValueConverter.TryConvert` shall map an `ExtensionObject` body that implements `IStructure` to a `JsonObject` [PROPOSED] with one member per field, named as the field.
- **SDS-OPC-343** (FDS-OPC-14.18, 14.21) `TagValueConverter.TryConvert` shall map an `ExtensionObject` body that is an `IEncodeable` without `IStructure`, such as `Opc.Ua.Argument`, by encoding it with the SDK JSON encoder.
- **SDS-OPC-344** (FDS-OPC-14.18) `TagValueConverter` shall parse the encoder output of SDS-OPC-343 into a `JsonObject` whose members are named as the structure fields.
- **SDS-OPC-321** (FDS-OPC-14.19) `OpcUaConnection.ConnectAsync` shall call `ComplexTypeSystem.LoadAsync` [PROPOSED] on each new session, so server-defined structures decode to `BaseComplexType` instances without a configured type.
- **SDS-OPC-322** (FDS-OPC-14.19) The csproj shall reference `OPCFoundation.NetStandard.Opc.Ua.Client.ComplexTypes` 2.0.3, which provides the complex type loading, although `OPCFoundation.NetStandard.Opc.Ua.Client` 2.0.3 already has `DefaultComplexTypeSystemFactory`.
- **SDS-OPC-329** (FDS-OPC-20.11) When `ComplexTypeSystem.LoadAsync` cannot load the definition of a structure data type, `OpcUaLog.StructureTypeLoadFailed` [PROPOSED] shall log an Error with `{DeviceName}` and `{DataTypeName}` (see SDS-OPC-141).
- **SDS-OPC-367** (FDS-OPC-14.19, 20.11) `ComplexTypeLoader` (`OpcUa/Nodes/ComplexTypeLoader.cs`) shall hold the type loading of SDS-OPC-321 and the load-failure logging of SDS-OPC-329, called by `OpcUaConnection.ConnectAsync`.
- **SDS-OPC-323** (FDS-OPC-14.20, 14.21) The JSON mapping of SDS-OPC-319, 320, and 343 shall recurse over each element and field, so nested structures, arrays, and arrays of structures become nested JSON.
- **SDS-OPC-382** (FDS-OPC-14.1, 14.17, 14.18) `TagValueConverter` shall publish every `ByteString`, scalar, array element, or structure field, as a Base64 JSON string.
- **SDS-OPC-345** (FDS-OPC-14.24) `TagValueConverter.ContainsStructure` [PROPOSED] shall report whether a `Variant` holds an `ExtensionObject` or `IEncodeable`, as a scalar or as an array element.
- **SDS-OPC-346** (FDS-OPC-14.24) `TagValuePipeline` shall keep a `ConcurrentDictionary<Guid, bool>` [PROPOSED] of tag ids already warned, beside `_lastBadPublishedAt`, in memory only.
- **SDS-OPC-347** (FDS-OPC-14.24) When `TryConvert` fails and `ContainsStructure` is true, `TagValuePipeline.Process` shall log through `OpcUaLog.StructureNotConvertible` [PROPOSED] only if `TryAdd` of the tag id succeeds.
- **SDS-OPC-348** (FDS-OPC-14.24) `OpcUaLog.StructureNotConvertible` shall log a Warning with `{DeviceName}`, `{TagName}`, and `{TagId}`, stating that a structure value cannot be converted to JSON.
- **SDS-OPC-324** (FDS-OPC-14.22) `Scada.Domain.Tags.DataType` shall gain the member `Json` after `String`, keeping the existing numeric values.
- **SDS-OPC-325** (FDS-OPC-14.22) For `DataType.Json`, `TagValueConverter` shall return the JSON value of SDS-OPC-319 or 320 as is, without `Convert.ChangeType` (see Q-40).
- **SDS-OPC-326** (FDS-OPC-14.23) When the converted value is a `JsonNode` and any of `RawMin`, `RawMax`, `ScaledMin`, `ScaledMax` is set, `TagValueProcessor.Evaluate` shall treat it as a conversion failure.
- **SDS-OPC-327** (FDS-OPC-13.5) `DeadbandFilter` shall treat a `JsonNode` as non-numeric and compare it with `JsonNode.DeepEquals` against the last published value, instead of `Equals`.
- **SDS-OPC-90** (FDS-OPC-14.2, 14.7, 14.9, 14.10) On a conversion failure, `TagValuePipeline.Process` shall publish `TagValueChanged` with `Quality.Bad`, a `null` value, and the value timestamp (see Q-10).
- **SDS-OPC-91** (FDS-OPC-13.1, 14.1) `OnDataChangeNotificationAsync` shall pass each value to `TagValuePipeline.Process` (`Processing/TagValuePipeline.cs`), which converts, change-filters, and scales it in that order (see FDS Q-30).
- **SDS-OPC-215** (FDS-OPC-14.8) For an integer type, `TagValueConverter` shall round a `float`, `double`, or `decimal` value with `Math.Round(x, MidpointRounding.AwayFromZero)`, never through `Convert.ChangeType`, which rounds half to even.
- **SDS-OPC-216** (FDS-OPC-14.8) For an integer type, `TagValueConverter` shall parse a `string` value as `decimal` with `CultureInfo.InvariantCulture` before the rounding of SDS-OPC-215.
- **SDS-OPC-217** (FDS-OPC-14.7, 14.8) `TagValueConverter` shall narrow the rounded value to the integer CLR type with a C# `checked` explicit conversion.
- **SDS-OPC-218** (FDS-OPC-14.7) `TagValueConverter` shall report every `OverflowException` as a conversion failure, which SDS-OPC-90 publishes with `Quality.Bad`.
- **SDS-OPC-219** (FDS-OPC-14.7) For `Tag.DataType` `Float`, `TagValueConverter` shall report a conversion failure when a finite value becomes infinite as `float`.
- **SDS-OPC-241** (FDS-OPC-14.9) `TagValueConverter.TryConvert` shall report a conversion failure for a non-finite `float` or `double` source before any conversion, for every `Tag.DataType` including `Boolean` and `String`.
- **SDS-OPC-242** (FDS-OPC-14.9) `TagValueConverter.TryConvert` shall report a conversion failure when its `float` or `double` result is non-finite, which covers strings such as `"NaN"` and `"Infinity"`.
- **SDS-OPC-252** (FDS-OPC-14.1) For an integer type, `TagValueConverter` shall convert a `bool` value to 1 for true and 0 for false.
- **SDS-OPC-253** (FDS-OPC-14.1, 14.7) `TagValueConverter` shall map `DataType.Byte` to `System.Byte`, so values outside 0 to 255 are out of range.
- **SDS-OPC-380** (FDS-OPC-14.1) `Scada.Domain.Tags.DataType` shall gain the members `UInt16`, `UInt32`, and `UInt64` after `Json`, as values 9 to 11.
- **SDS-OPC-381** (FDS-OPC-14.1, 14.7, 14.8) `TagValueConverter` shall convert `UInt16`, `UInt32`, and `UInt64` as integer types, with checked conversion to `ushort`, `uint`, and `ulong`.
- **SDS-OPC-269** (FDS-OPC-14.1, 14.7) The XML doc comment of `DataType.Byte` in `Scada.Domain/Tags/DataType.cs` shall change from "8-bit signed" to "8-bit unsigned (`System.Byte`, 0 to 255)".
- **SDS-OPC-255** (FDS-OPC-14.10) When `LinearScaler.TryScale` returns a non-finite result, `TagValueProcessor.Evaluate` shall treat it as a conversion failure, which SDS-OPC-90 publishes with `Quality.Bad` and a `null` value.
- **SDS-OPC-362** (FDS-OPC-12.1, 12.4, 14.1, 14.3, 14.10, 14.23) `TagValueProcessor.Evaluate(Tag, DataValue, DateTime)` [PROPOSED] (`Processing/TagValueProcessor.cs`, `internal static`) shall return a `readonly record struct` with converted value, scaled value, quality, timestamp, and structure-not-convertible flag (see docs/opc-ua-device-refactoring.md R5b).
- **SDS-OPC-363** (FDS-OPC-14.24, 13.1) `TagValuePipeline.Process` shall call `TagValueProcessor.Evaluate`, log `StructureNotConvertible` once per tag as SDS-OPC-347 states, then update the current value, call `DeadbandFilter`, and build the queued value.
- **SDS-OPC-364** (FDS-OPC-15.3, 15.8) `TagValueProcessor` shall hold `TryScale` and `ToUtc`, with `TagValuePipeline.RepublishCurrentValues` calling `TagValueProcessor.TryScale`.
- **SDS-OPC-305** (FDS-OPC-14.16) When a `LocalizedText` value is `null` or its `Text` is `null` or empty, `TagValueConverter` shall return an empty string, never `null`.

### Scaling

- **SDS-OPC-92** (FDS-OPC-14.3) `LinearScaler.TryScale` shall compute `ScaledMin + (raw − RawMin) × ((ScaledMax − ScaledMin) / (RawMax − RawMin))` in `double`, dividing before multiplying (see Q-13).
- **SDS-OPC-93** (FDS-OPC-14.3) `LinearScaler` shall apply only when `RawMin`, `RawMax`, `ScaledMin`, and `ScaledMax` are all set.
- ~~**SDS-OPC-94**~~ Removed in 0.2.0 — replaced by SDS-OPC-169 and 170.
- **SDS-OPC-169** (FDS-OPC-14.4, 11.6, 11.7) `AddTagAsync` shall route a tag whose `RawMin` equals `RawMax` to the tag-error path instead of monitoring it.
- **SDS-OPC-170** (FDS-OPC-14.5, 14.15, 11.6, 11.7) `AddTagAsync` shall route a tag with some but not all of `RawMin`, `RawMax`, `ScaledMin`, and `ScaledMax` set to the tag-error path instead of monitoring it.
- **SDS-OPC-171** (FDS-OPC-14.6) `LinearScaler` shall not clamp the result for a raw value outside `RawMin` to `RawMax`.

### Publishing

- **SDS-OPC-95** (FDS-OPC-15.1) `RabbitMqTagValuePublisher` (`Messaging/RabbitMqTagValuePublisher.cs`) shall implement `ITagValuePublisher` with `RabbitMQ.Client` 7.3.0, pinned in the csproj, replacing the removed `LoggingTagValuePublisher` (see ADR-0001).
- **SDS-OPC-96** (FDS-OPC-15.1) `RabbitMqTagValuePublisher` shall publish to exchange `MessageContracts.TagValuesExchange` (`scada.tag-values`) with routing key `MessageContracts.TagValueRoutingKey` (`tag.{TagId}`) (see ADR-0001, ADR-0002).
- **SDS-OPC-249** (FDS-OPC-15.1) After creating its channel, `RabbitMqTagValuePublisher` shall declare `scada.tag-values` as a durable topic exchange with `IChannel.ExchangeDeclareAsync` (see ADR-0001, ADR-0002).
- **SDS-OPC-97** (FDS-OPC-15.2, 16.15, 18.2) Every message body shall be UTF-8 JSON written with `MessageSerializer.Options`, with camel-case field names and every enum as its integer value, never `JsonStringEnumConverter` (see ADR-0001, ADR-0002).
- **SDS-OPC-243** (FDS-OPC-15.2) The `TagValueChanged` body shall carry `tagId`, `value`, `quality`, and `timestamp`, with `quality` 0 for Good, 1 for Bad, and 2 for Uncertain (ADR-0002).
- **SDS-OPC-272** (FDS-OPC-15.1, 18.2) `RabbitMqTagValuePublisher` and `DeviceStatePublisher` shall publish every message transient with delivery mode 1 (ADR-0002).
- **SDS-OPC-98** (FDS-OPC-15.3) `TagValuePipeline` shall convert every timestamp to `DateTimeKind.Utc` before publishing, treating a timestamp of `DateTimeKind.Unspecified` as UTC (see ADR-0001).
- **SDS-OPC-99** (FDS-OPC-15.4) `OnDataChangeNotificationAsync` shall pass each queued value returned by `TagValuePipeline.Process` to `TagValuePipeline.TryWrite`, leaving broker publication to the value reader (see ADR-0001).
- ~~**SDS-OPC-100**~~ Removed in 0.23.0 — the capacity is no longer configurable, replaced by SDS-OPC-331 and 332.
- **SDS-OPC-331** (FDS-OPC-15.13, 15.4, 15.9) The value channel capacity shall be the constant `TagValuePipeline.ValueQueueCapacity` of 100,000, bound from no configuration key (see ADR-0001).
- **SDS-OPC-332** (FDS-OPC-15.13) For tests only, an internal `TagValuePipeline` constructor parameter shall replace the capacity, out of reach of any configuration key or options property.
- **SDS-OPC-101** (FDS-OPC-15.4, 22.8, 22.10) The value reader shall publish up to `Publishing:MaxBatchSize` (`PublishingOptions.MaxBatchSize`) messages, default 500, then await their publisher confirmations together (see ADR-0001).
- **SDS-OPC-250** (FDS-OPC-15.1, 19.6) `ITagValuePublisher.PublishBatchAsync` shall return the number of messages the broker confirmed, replacing the single-message `PublishAsync`.
- **SDS-OPC-102** (FDS-OPC-15.8) `BrokerConnection.CreateFactory` shall set `ConnectionFactory.AutomaticRecoveryEnabled` to true for the connection of `RabbitMqTagValuePublisher` (see ADR-0001).
- **SDS-OPC-349** (FDS-OPC-15.8, 16.21) `BrokerConnection` (`src/Scada.Messaging/BrokerConnection.cs`, `public static`, SDS-MD-30) shall offer `CreateFactory(RabbitMqOptions)`, which `RabbitMqTagValuePublisher`, `DeviceStatePublisher`, `WriteRequestConsumer`, and `ManagementMessageConsumer` all use (see docs/opc-ua-device-refactoring.md R1).
- **SDS-OPC-350** (FDS-OPC-15.8, 18.2, 05.1) `BrokerConnection.RetryUntilSucceededAsync` [PROPOSED] shall run the start-up attempt of `RabbitMqTagValuePublisher`, `DeviceStatePublisher`, and `ManagementMessageConsumer`, waiting `BrokerConnection.RetryDelay` of 5000 ms and calling the caller's own failure log.
- **SDS-OPC-247** (FDS-OPC-15.1) `RabbitMqTagValuePublisher` shall connect to `RabbitMqOptions.Uri`, bound from config key `RabbitMq:Uri` with default `amqp://localhost:5672/`.
- **SDS-OPC-248** (FDS-OPC-15.1) Broker credentials in `RabbitMq:Uri` shall come only from environment variable `RabbitMq__Uri` or user secrets, never from an `appsettings` file.
- **SDS-OPC-103** (FDS-OPC-15.8) On `ITagValuePublisher.BrokerAvailable`, `TagValuePipeline` shall scale the current value of every active tag and write it into the value channel without calling `DeadbandFilter` (see Q-09, ADR-0001).
- **SDS-OPC-104** (FDS-OPC-15.8) `TagValuePipeline` shall keep the last converted value, quality, and timestamp of every active tag as its current value (see ADR-0001).
- **SDS-OPC-105** (FDS-OPC-19.6, 20.2, 20.8) `RabbitMqTagValuePublisher` shall log one Error entry per outage when the broker connection shuts down, on the `BrokerUnavailable` path of SDS-OPC-236 (see Q-08, ADR-0001).
- **SDS-OPC-195** (FDS-OPC-15.8) If the broker is unreachable at start, then `RabbitMqTagValuePublisher` shall retry `CreateConnectionAsync` every 5000 ms (`BrokerConnection.RetryDelay`) until it succeeds (see ADR-0001).
- **SDS-OPC-196** (FDS-OPC-15.8) `RabbitMqTagValuePublisher` shall raise `BrokerAvailable` after its first successful connection and on every `IConnection.RecoverySucceededAsync` (see ADR-0001).
- **SDS-OPC-197** (FDS-OPC-15.4, 22.4) `OnDataChangeNotificationAsync` shall return without I/O, without an `await`, and without taking any lock other than those inside `ConcurrentDictionary` and the value channel.
- **SDS-OPC-199** (FDS-OPC-15.4, 15.8) The value channel shall be created with `BoundedChannelOptions` setting `SingleReader` to true and `SingleWriter` to false.

### Value queue overflow

- **SDS-OPC-226** (FDS-OPC-15.9) The value channel shall keep `BoundedChannelFullMode.DropOldest`, so a write into the full channel removes the oldest queued value (see FDS Q-48).
- **SDS-OPC-227** (FDS-OPC-15.10, 15.11, 15.12) `TagValuePipeline` shall pass an `itemDropped` callback to `Channel.CreateBounded`, which increments both drop counters with `Interlocked.Increment`.
- **SDS-OPC-228** (FDS-OPC-15.10) When its increment takes the episode drop counter from 0 to 1, the `itemDropped` callback shall log `OpcUaLog.ValueQueueOverflowStarted` [PROPOSED] at Warning with `{DeviceName}`.
- **SDS-OPC-229** (FDS-OPC-15.11) The `itemDropped` callback shall log nothing when its increment takes the episode drop counter above 1.
- **SDS-OPC-230** (FDS-OPC-15.12) When `TagValuePipeline.EndsOverflowEpisode` reports, after a successful `ChannelWriter.TryWrite`, that the value channel holds at most 50 % of its capacity (SDS-OPC-331), `TagValuePipeline.TryWrite` shall swap the episode drop counter to 0 with `Interlocked.Exchange`.
- **SDS-OPC-330** (FDS-OPC-15.12) After each read of values from the value channel, the value reader shall run the same check and swap as SDS-OPC-230, so an episode ends without a new write.
- **SDS-OPC-333** (FDS-OPC-16.21) `WriteRequestConsumer.ExecuteAsync` shall repeat the declare of queue `scada.device.{Device:Id}.write` and the consume until both succeed, skipping attempts while its connection is closed.
- **SDS-OPC-231** (FDS-OPC-15.12) When that swap returns a count above 0, `OpcUaLog.ValueQueueOverflowEnded` [PROPOSED] shall log a Warning with `{DeviceName}` and `{DroppedCount}`.
- **SDS-OPC-232** (FDS-OPC-15.10, 15.12) Every write into the value channel, including the republishes of SDS-OPC-103 and 235, shall go through `TagValuePipeline.TryWrite`.
- **SDS-OPC-233** (FDS-OPC-15.10, 15.12) `OpcUaDeviceWorker` shall set `TagValuePipeline.DeviceName` to `Device.Name` after each configuration load, for the `{DeviceName}` of the overflow Warnings.
- **SDS-OPC-234** (FDS-OPC-15.9) When the swap of SDS-OPC-230 returns a count above 0, `TagValuePipeline` shall set the republish-pending flag (see FDS Q-45).
- **SDS-OPC-235** (FDS-OPC-15.9) When the value channel is empty and the republish-pending flag is set, the value reader shall clear it and republish every current value as SDS-OPC-103 does (see FDS Q-45).

### Value queue during a broker outage

- **SDS-OPC-236** (FDS-OPC-15.9) `ITagValuePublisher` shall gain event `BrokerUnavailable` [PROPOSED], raised by `RabbitMqTagValuePublisher` on `IConnection.ConnectionShutdownAsync` (see FDS Q-47 and ADR-0001).
- **SDS-OPC-237** (FDS-OPC-15.9) `TagValuePipeline` shall set the broker-down flag at construction and on every `BrokerUnavailable` (see FDS Q-47).
- **SDS-OPC-238** (FDS-OPC-15.9) While the broker-down flag is set, `TagValuePipeline.TryWrite` shall return false without writing into the value channel (see FDS Q-47).
- **SDS-OPC-239** (FDS-OPC-15.9) While the broker-down flag is set, the value reader shall empty the value channel with `TryRead` without publishing, which calls no `itemDropped` and so starts no overflow episode (see FDS Q-47).
- **SDS-OPC-240** (FDS-OPC-15.8) On `BrokerAvailable`, `TagValuePipeline` shall clear the broker-down flag before the republish of SDS-OPC-103 (see FDS Q-47).

### Writing

- **SDS-OPC-106** (FDS-OPC-16.1) `WriteRequestConsumer` [PROPOSED] shall consume `WriteValueRequest` from queue `scada.device.{Device:Id}.write` and reply to `ReplyTo` with the request's `CorrelationId` (ADR-0002).
- **SDS-OPC-107** (FDS-OPC-16.1) `OpcUaConnection.WriteAsync` [PROPOSED] shall call the Write service with one `WriteValue` for the tag's `NodeId`, attribute `Value`, and the converted `Variant`.
- ~~**SDS-OPC-352**~~ Replaced by SDS-OPC-377 (owner decision 2026-12-21, architecture review A3).
- **SDS-OPC-377** (FDS-OPC-16.1) `OpcUaConnection.WriteAsync` shall use the `NodeId` that `MonitoredTags` stored for the tag, without resolving the address again (see SDS-CMP-110).
- **SDS-OPC-353** (FDS-OPC-16.1) If `MonitoredTags` holds no `NodeId` for the tag, then `OpcUaConnection.WriteAsync` shall throw `InvalidOperationException`, as it does with no open session.
- **SDS-OPC-358** (FDS-OPC-16.1) `IOpcUaTagWriter` [PROPOSED] (`OpcUa/IOpcUaTagWriter.cs`) shall hold `OutputDataTypes` and `WriteAsync`, with `IOpcUaConnection` extending it (see docs/opc-ua-device-refactoring.md R4).
- **SDS-OPC-359** (FDS-OPC-16.1) `WriteRequestHandler` shall reach the connection through `OpcUaDeviceWorker.TagWriter` [PROPOSED], typed `IOpcUaTagWriter?`, instead of through `IOpcUaConnection`.
- **SDS-OPC-108** (FDS-OPC-16.6) `WriteRequestHandler` [PROPOSED] shall reject a request whose `TagId` is not in the loaded configuration with reason `UnknownTag`.
- **SDS-OPC-109** (FDS-OPC-16.7) `WriteRequestHandler` shall reject a request for a tag with `Tag.IsEnabled` false with reason `TagDisabled`.
- **SDS-OPC-110** (FDS-OPC-16.13) `WriteRequestHandler` shall reject a request for a tag with `TagType.Input` with reason `InputTag`.
- **SDS-OPC-111** (FDS-OPC-16.2) `WriteRequestHandler` shall reject a request for a tag with `DataAccess.ReadOnly` with reason `ReadOnly`.
- **SDS-OPC-112** (FDS-OPC-16.5) `WriteRequestHandler` shall reject a request while `OpcUaDeviceWorker.State` is not `Connected` with reason `NotConnected`.
- **SDS-OPC-113** (FDS-OPC-16.10) `WriteRequestHandler` shall reject a request whose receipt time minus `RequestTimestamp` exceeds 5000 ms with reason `RequestTooOld` (see FDS Q-35).
- **SDS-OPC-114** (FDS-OPC-16.3) For an Output tag, `AddTagAsync` shall read the node's `DataType` attribute through the passed `IAsyncTypeTable` and fill `MonitoredTags.OutputDataTypes` before `Connected` is raised (see Q-12).
- **SDS-OPC-115** (FDS-OPC-16.3) `WriteRequestHandler` shall convert the request value to the cached `BuiltInType` with `WriteValueConverter` [PROPOSED] and `CultureInfo.InvariantCulture`, except as SDS-OPC-220 and 222 state.
- **SDS-OPC-116** (FDS-OPC-16.8) `WriteRequestHandler` shall reject a request whose value `WriteValueConverter` cannot convert with reason `ConversionFailed`.
- **SDS-OPC-117** (FDS-OPC-16.15) `WriteRequestHandler` shall start the write cutoff of each request at its receipt, timed with the injected `TimeProvider` (see SDS Q-28).
- **SDS-OPC-118** (FDS-OPC-16.15) `WriteValueResponse` shall carry a `Result` of `WriteResult` `ServerStatus`, `Rejected`, or `OutcomeUnknown`, plus the server `StatusCode` or the rejection reason where named (ADR-0002).
- **SDS-OPC-119** (FDS-OPC-16.9) `WriteRequestHandler` shall queue requests in one `Channel<WriteJob>` [PROPOSED] per tag, drained by one dispatcher task in consumer arrival order with dispatch concurrency 1.
- **SDS-OPC-120** (FDS-OPC-16.17) The dispatcher shall call `OpcUaConnection.WriteAsync` only after its `CompareExchange` of the `WriteJob` state from `Pending` to `Dispatched` succeeds.
- **SDS-OPC-121** (FDS-OPC-16.12) `WriteRequestConsumer` shall acknowledge each request on receipt and never requeue it.
- **SDS-OPC-334** (FDS-OPC-16.21) After each `IConnection.RecoverySucceededAsync` or `ConnectionShutdownAsync` of its own connection, `WriteRequestConsumer` shall close its channel and start the loop of SDS-OPC-333 again on a new channel.
- **SDS-OPC-336** (FDS-OPC-16.21) `BrokerConnection.CreateFactory` shall set `ConnectionFactory.RequestedHeartbeat` to 10 s for every broker connection, so the broker releases a silently lost connection and its exclusive queue within 30 s.
- **SDS-OPC-335** (FDS-OPC-16.21) Between two failed attempts of the loop, `WriteRequestConsumer` shall wait 5000 ms, ending the wait and the loop when the `CancellationToken` is cancelled.
- **SDS-OPC-122** (FDS-OPC-16.12) `OpcUaConnection.WriteAsync` shall make exactly one Write service call with no retry policy (see Q-20).
- **SDS-OPC-187** (FDS-OPC-16.3) `AddTagAsync` shall resolve the read DataType `NodeId` to a `BuiltInType` with `TypeInfo.GetBuiltInType` over the session's type tree (see Q-20).
- **SDS-OPC-188** (FDS-OPC-16.16, 16.17, 16.18) `WriteJob` shall hold one `int` state that moves from `Pending` to either `Dispatched` or `TimedOut` only through `Interlocked.CompareExchange`.
- **SDS-OPC-189** (FDS-OPC-16.16, 16.17) At the write cutoff, `WriteRequestHandler` shall reply `Rejected` with reason `Timeout` when its `CompareExchange` of the state from `Pending` to `TimedOut` succeeds (see FDS Q-40).
- **SDS-OPC-190** (FDS-OPC-16.15) `ReplyOnce.TryReply`, inherited by `WriteJob`, shall send at most one reply per request, guarded by `Interlocked.Exchange` on a replied flag.
- **SDS-OPC-191** (FDS-OPC-16.18) If the state is `Dispatched` at the write cutoff, then `WriteRequestHandler` shall call `WriteJob.TryReply` with `OutcomeUnknown`, which does nothing when the server result replied first.
- **SDS-OPC-220** (FDS-OPC-16.14) `WriteValueConverter` shall narrow to the CLR type of the cached `BuiltInType` with a `checked` conversion and treat `OverflowException` or a finite value becoming infinite `float` as out of range.
- **SDS-OPC-221** (FDS-OPC-16.14) `WriteRequestHandler` shall reject an out-of-range value with reason `OutOfRange` without calling `OpcUaConnection.WriteAsync`.
- **SDS-OPC-222** (FDS-OPC-16.3, 16.20) For an integer type, `WriteValueConverter` shall round as SDS-OPC-215 and 216 state before narrowing.
- **SDS-OPC-275** (FDS-OPC-16.15) `WriteRejectReason` shall be an enum with the numbers listed in the Notes, which are the wire values of `reason` (ADR-0002).
- **SDS-OPC-223** (FDS-OPC-16.18) `WriteResult.OutcomeUnknown` shall be a value of its own, never a rejection reason and never a server `StatusCode` such as `BadTimeout`.
- **SDS-OPC-224** (FDS-OPC-16.19) When `WriteAsync` returns after the write cutoff has replied `OutcomeUnknown`, `OpcUaLog.LateWriteResult` [PROPOSED] shall log a Warning with `{TagName}`, `{TagId}`, and `{StatusCode}` (see Q-28).

### Device state

- **SDS-OPC-123** (FDS-OPC-17.1) `OpcUaDeviceWorker.State` shall keep its initial value `DeviceState.Stopped`.
- **SDS-OPC-124** (FDS-OPC-17.2) `ConnectAsync` shall raise `StateChanged(Connecting)` as its first action.
- **SDS-OPC-125** (FDS-OPC-17.3) `ConnectAsync` shall raise `StateChanged(Connected)` only after the subscription and its monitored items are created.
- **SDS-OPC-126** (FDS-OPC-17.24) `OpcUaMapper.ToDeviceState` shall map `Reconnecting`, `Failover`, and `Disconnected` to `Connecting`.
- ~~**SDS-OPC-127**~~ Removed in 0.18.0 — FDS-OPC-17.5, 17.6, 17.17 struck, replaced by SDS-OPC-312 and 313.
- **SDS-OPC-312** (FDS-OPC-17.24, 17.26, 06.4) On `Completion` reason `Disconnected` or `ServerSilent`, the failure path shall call `SetState(DeviceState.Connecting)` before the wait of SDS-OPC-41.
- **SDS-OPC-313** (FDS-OPC-17.25, 09.4, 09.6, 09.7) When `ConnectAsync` throws, the failure path shall call `SetState(DeviceState.Faulted)` only for the exceptions of SDS-OPC-63 and 65, and otherwise leave `State` at `Connecting`.
- **SDS-OPC-318** (FDS-OPC-17.24, 18.2) `Scada.Domain.Devices.DeviceState` shall drop `Reconnecting` and give `Faulted` the explicit value 4 and `Misconfigured` the explicit value 5, leaving 3 unused (ADR-0002).
- ~~**SDS-OPC-128**~~ Removed in 0.9.0 — FDS-OPC-17.7 struck, replaced by SDS-OPC-263.
- **SDS-OPC-263** (FDS-OPC-17.14, 17.15) `OpcUaConnection.CloseAsync` shall be the only member that raises `StateChanged(Stopped)`, after `ManagedSession.CloseAsync` returns or fails, for a stop command, a shutdown, or a device configuration change.
- **SDS-OPC-129** (FDS-OPC-17.1, 17.2, 17.3, 17.24, 17.25, 17.26, 17.14, 17.15, 17.8, 17.9, 17.10, 17.23) `SetState` shall update `State` under a lock and call its logging, `DeviceStatePublisher`, and `PublishAllBadAsync` only after releasing it.
- ~~**SDS-OPC-211** (FDS-OPC-17.11) When `GetConfigurationAsync` throws, the worker shall call `SetState(Faulted)`.~~ Replaced by SDS-OPC-291 (FDS-OPC-17.11 struck, only without a loaded configuration).
- **SDS-OPC-291** (FDS-OPC-17.23) When `IDeviceConfigurationProvider.GetConfigurationAsync` throws while no configuration is loaded, `OpcUaDeviceWorker` shall call `SetState(DeviceState.Faulted)` before waiting the retry delay.

### Misconfigured

- **SDS-OPC-202** (FDS-OPC-17.8, 17.9, 17.10) `Scada.Domain.Devices.DeviceState` (`Scada.Domain/Devices/DeviceState.cs`) shall gain the value `Misconfigured` [PROPOSED], appended after `Faulted`, so existing values keep their numbers.
- **SDS-OPC-225** (FDS-OPC-17.8, 17.9, 17.10) The XML doc of `DeviceState.Misconfigured` shall read "Configuration is invalid, so the device does not connect until a valid configuration is received."
- **SDS-OPC-214** (FDS-OPC-17.8, 17.9, 17.10) Only `OpcUaDeviceWorker` shall set `DeviceState.Misconfigured`, never `OpcUaConnection` or `OpcUaMapper.ToDeviceState`.
- **SDS-OPC-203** (FDS-OPC-17.8) When `OpcUaDeviceValidator.Validate` returns errors, `OpcUaDeviceWorker` shall call `SetState(DeviceState.Misconfigured)` after logging them as SDS-OPC-14 states.
- **SDS-OPC-204** (FDS-OPC-17.9) For a `Device.DeviceType` other than `DeviceType.OpcUa`, `OpcUaDeviceWorker` shall call `SetState(DeviceState.Misconfigured)`.
- **SDS-OPC-205** (FDS-OPC-04.5, 17.10) After validation, `OpcUaDeviceWorker` shall call `OpcUaUserIdentityFactory.CheckCredentialAsync` [PROPOSED], which reads the credential and throws `CredentialException` as SDS-OPC-27 and 28 state.
- **SDS-OPC-206** (FDS-OPC-17.10) On `CredentialException` from that check or from `ConnectAsync`, `OpcUaDeviceWorker` shall call `SetState(DeviceState.Misconfigured)` instead of taking the failure path.
- **SDS-OPC-357** (FDS-OPC-04.5, 17.10) `OpcUaDeviceWorker.ReportMissingCredential(CredentialException, string)` [PROPOSED] shall log the missing-credential message and set `Misconfigured` for every place that catches a `CredentialException`.
- **SDS-OPC-207** (FDS-OPC-17.12) While `State` is `Misconfigured`, `OpcUaDeviceWorker` shall create no `OpcUaConnection`, also on a start command.
- **SDS-OPC-208** (FDS-OPC-17.18, 17.19, 17.21, 19.2) While `State` is `Misconfigured`, `OpcUaDeviceWorker` shall reload the configuration and the credential after the retry delay and on every device-config or tag-config command (see FDS Q-42).
- **SDS-OPC-209** (FDS-OPC-17.18) When a reload passes the configuration checks for an enabled device while `State` is `Misconfigured`, `OpcUaDeviceWorker` shall start a connection attempt unless a stop override is held.
- **SDS-OPC-210** (FDS-OPC-01.4, 05.5, 17.19, 17.20) When a reload passes the configuration checks for a disabled or stop-overridden device while `State` is `Misconfigured`, `OpcUaDeviceWorker` shall call `SetState(DeviceState.Stopped)` (see FDS Q-42).

### System alarms

- **SDS-OPC-383** (FDS-OPC-26.9) `SystemAlarmWriter` (`Hosting/SystemAlarmWriter.cs`, public sealed) shall take `AlarmQueue`, `EventQueue`, and `TimeProvider`, and write only through `RecordQueue<TRecord>.Enqueue` (SDS-CMP-203).
- **SDS-OPC-384** (FDS-OPC-26.1, 26.3, 26.5, 26.7) `SystemAlarmCauses` [PROPOSED] (public static class) shall hold the cause keys `scada:ConfigurationError` and `scada:ConfigurationNotApplied` as string constants.
- **SDS-OPC-385** (FDS-OPC-26.1, 26.3, 26.5, 26.7) `SystemAlarmWriter.WriteChange(Guid deviceId, string deviceName, string cause, bool active)` shall enqueue one `AlarmRecord` of `EventKind.System` with `ConditionId`, `EventType`, and `EventTypeName` set to the cause key.
- **SDS-OPC-386** (FDS-OPC-26.2, 26.4, 26.6, 26.8) `WriteChange` shall also enqueue one `EventRecord` of `EventKind.System` with `EventType` and `EventTypeName` set to the cause key and `ConditionId` null.
- **SDS-OPC-387** (FDS-OPC-26.9) `WriteChange` shall give each record a new `Guid.NewGuid().ToString()` as `EventId`, `TimeProvider.GetUtcNow()` as `DeviceTime`, and a null `SourceName`.
- **SDS-OPC-388** (FDS-OPC-26.10) `WriteChange` shall give each record `Severity` 700 and the message "Configuration error of device {name}" or "Configuration change not applied on device {name}" by cause.
- **SDS-OPC-389** (FDS-OPC-26.1, 26.2) When `SetState` changes `State` to `Misconfigured`, `OpcUaDeviceWorker` shall call `WriteChange` with cause `scada:ConfigurationError` and `active` true after the side effects of SDS-OPC-129.
- **SDS-OPC-390** (FDS-OPC-26.3, 26.4) When `SetState` changes `State` from `Misconfigured` to any other value, `OpcUaDeviceWorker` shall call `WriteChange` with cause `scada:ConfigurationError` and `active` false.
- **SDS-OPC-391** (FDS-OPC-26.5, 26.6, 26.7, 26.8) `OpcUaDeviceWorker` shall change its `_configurationOutdated` flag only in `SetConfigurationOutdated(bool)`, which calls `ReportConfigurationOutdated` on each call and which SDS-OPC-298 calls instead of it.
- **SDS-OPC-392** (FDS-OPC-26.5, 26.6, 26.7, 26.8) When the flag changes, `SetConfigurationOutdated` shall call `WriteChange` with cause `scada:ConfigurationNotApplied` and the new value as `active`.
- **SDS-OPC-393** (FDS-OPC-26.11) `SystemAlarmWriter.WriteStart(Guid deviceId, string deviceName, bool misconfigured, bool outdated)` shall enqueue one `AlarmRecord` per cause with `active` as given and no `EventRecord`.
- **SDS-OPC-394** (FDS-OPC-26.11) On its first call, tracked by field `_applied`, `ApplyConfigurationAsync` shall call `WriteStart` with `State == Misconfigured` and `_configurationOutdated` before the configuration checks.
- **SDS-OPC-395** (FDS-OPC-26.9) The host shall register `SystemAlarmWriter` as a singleton passed to `OpcUaDeviceWorker` as optional parameter `SystemAlarmWriter? systemAlarmWriter = null` next to `EventQueue`.
- **SDS-OPC-396** (FDS-OPC-26.12) `WriteChange` shall set `IsAlarm` [PROPOSED] true on the `EventRecord` it enqueues, although that record has no `ConditionId`.

### Device state reporting

- **SDS-OPC-130** (FDS-OPC-18.1) `SetState` shall keep logging `Device state {Previous} -> {New}` at Information.
- **SDS-OPC-131** (FDS-OPC-18.2) `DeviceStatePublisher` [PROPOSED] shall publish `DeviceStateMessage` to exchange `scada.device-state` with routing key `device.{deviceId}` on every `SetState` change while its broker connection is open (ADR-0002).
- **SDS-OPC-271** (FDS-OPC-18.2) After creating its channel, `DeviceStatePublisher` shall declare `scada.device-state` as a durable topic exchange with `IChannel.ExchangeDeclareAsync` (ADR-0002).
- **SDS-OPC-132** (FDS-OPC-18.3) `DeviceStatePublisher` shall republish the current state on each 500 ms `PeriodicTimer` tick (see FDS Q-37).
- ~~**SDS-OPC-213**~~ Removed in 0.5.0 — enums are integers on the wire, see SDS-OPC-97 and 244.
- **SDS-OPC-244** (FDS-OPC-18.2, 18.3, 18.4) `DeviceStateMessage` shall carry `deviceId`, `state`, `configurationOutdated` (bool), and `timestamp`, with `state` as its integer value, which is 5 for `Misconfigured` by SDS-OPC-202 (ADR-0002).
- **SDS-OPC-299** (FDS-OPC-15.1, 18.2) Every published message shall set AMQP `message-id` to a new GUID and `timestamp` to the publish time (ADR-0002 section 1.6).
- **SDS-OPC-300** (FDS-OPC-18.2, 18.3) The `DeviceStatePublisher` change queue shall hold at most 100 changes and drop the oldest change, because the heartbeat restores the current state while the broker connection is open.
- **SDS-OPC-308** (FDS-OPC-18.2, 18.3) While its broker connection is not open, `PublishToBrokerAsync` shall drop each change it reads, as the owner decision of 2026-12-16 excludes those changes.
- ~~**SDS-OPC-303**~~ Struck in 0.17.0: owner decision 2026-12-16 (FDS 0.17.0), changes during a broker outage are not kept.
- ~~**SDS-OPC-304**~~ Struck in 0.17.0: owner decision 2026-12-16 (FDS 0.17.0), changes during a broker outage are not published later.

### Error handling

- **SDS-OPC-133** (FDS-OPC-19.1) After a configuration load failure, `OpcUaDeviceWorker` shall wait the retry delay before loading again, whatever the device state.
- **SDS-OPC-134** (FDS-OPC-19.2) After a validation failure, `OpcUaDeviceWorker` shall wait the retry delay before loading again (see Q-03).
- **SDS-OPC-354** (FDS-OPC-19.1, 19.2, 05.8) `OpcUaDeviceWorker.WaitBeforeReloadAsync(bool misconfigured, CancellationToken)` [PROPOSED] shall serve both the load-failure and the `Misconfigured` wait, logging an ignored start command only when `misconfigured` is true.
- **SDS-OPC-135** (FDS-OPC-19.3) The `ExecuteAsync` loop shall catch every exception except cancellation by `stoppingToken`, so the hosted service never ends early.
- **SDS-OPC-136** (FDS-OPC-19.4) `OpcUaConnection.CloseAsync` shall wrap `ManagedSession.CloseAsync` in a `try`/`catch` block that logs the exception at Error.
- **SDS-OPC-137** (FDS-OPC-19.5) `OpcUaConnection.CloseAsync` shall not rethrow a close failure.
- **SDS-OPC-138** (FDS-OPC-19.6) `OnDataChangeNotificationAsync` shall call `MonitoredTags.ProcessValues`, which wraps the processing of each value in its own `try`/`catch` block and continues with the next value after logging.
- **SDS-OPC-198** (FDS-OPC-19.6) `PublishBatchAsync` shall catch the publish or confirmation failure of each message on its own and continue with the other messages of the batch after logging.
- **SDS-OPC-184** (FDS-OPC-19.1, 19.2) The retry delay shall start at 5000 ms and take `Device.ReconnectPeriod` only after a load whose `ReconnectPeriod` is > 0.

### Logging and health

- **SDS-OPC-139** (FDS-OPC-20.1) `OpcUaLog` [PROPOSED] `[LoggerMessage]` methods shall log the start and outcome of every `ConnectAsync` and every SDK connection-state change with `{DeviceName}`, `{EndpointUrl}`, and `{Outcome}`, as the SDK has no per-reconnect-attempt hook (see Q-20).
- **SDS-OPC-140** (FDS-OPC-20.1, 20.2) `OpcUaDeviceServiceHost` [PROPOSED] shall add the JSON console formatter with `AddJsonConsole`, so template properties appear as JSON fields.
- **SDS-OPC-314** (FDS-OPC-20.9) When `ConnectAsync` throws a `ServiceResultException`, `OpcUaLog.ConnectAttemptFailed` shall log `{DeviceName}`, the `StatusCode`, and the message of the `ServiceResult` the server returned.
- **SDS-OPC-315** (FDS-OPC-20.10) When `ConnectAsync` throws without a server `StatusCode`, `OpcUaLog.ConnectAttemptFailed` shall log the message of the inner `ServiceResult` in the exception chain, taken from its text or `AdditionalInfo`.
- **SDS-OPC-141** (FDS-OPC-20.2, 20.8) Every non-rethrowing `catch` shall log at Error with the exception and `{DeviceName}`, except broker-down drops (SDS-OPC-238, 239), shutdown cancellation, and Try-pattern conversions.
- **SDS-OPC-278** (FDS-OPC-20.2, 20.8) `ITagValuePublisher.DeviceName` [PROPOSED] shall be set from `TagValuePipeline.DeviceName`, for `{DeviceName}` in the publisher's error logs.
- **SDS-OPC-279** (FDS-OPC-20.7) `ManagementMessageConsumer`, `CertificateExpiryMonitor`, and `DeviceStatePublisher`, which have no device name, shall rely on the `scada.device.id` resource attribute of SDS-OPC-261 for the device id.
- **SDS-OPC-142** (FDS-OPC-20.3) `Logging:LogLevel:Opc.Ua` shall stay `Warning` in `appsettings.json`, filtering the SDK logs routed through `ServiceProviderTelemetryContext` (see Q-20).
- **SDS-OPC-143** (FDS-OPC-20.4, 20.5) The project shall switch to `Microsoft.NET.Sdk.Web` [PROPOSED], with `<Using Remove="Microsoft.AspNetCore.Http"/>` in the csproj, and map `/health/live` and `/health/ready` [PROPOSED] with `MapHealthChecks`.
- **SDS-OPC-144** (FDS-OPC-20.4) `DeviceStateHealthCheck` [PROPOSED], tagged `ready`, shall return Healthy only while `OpcUaDeviceWorker.State` is `Connected`, and Unhealthy in every other state including `Misconfigured`.
- **SDS-OPC-145** (FDS-OPC-20.5) `/health/live` shall use a predicate that excludes every registered check.
- ~~**SDS-OPC-146**~~ Struck in 0.24.0: Kubernetes probes, replaced by 337 and 338 (Q-18 resolved for Docker Compose).
- **SDS-OPC-337** (FDS-OPC-20.6) The Docker Compose service in `compose.yaml` shall define a `healthcheck` whose command runs the probe of SDS-OPC-339.
- **SDS-OPC-338** (FDS-OPC-20.6) The Docker Compose file shall not reference `/health/ready` anywhere.
- **SDS-OPC-339** (FDS-OPC-20.6) The image shall contain a probe executable `Scada.HealthProbe` that calls the service's `/health/live` and exits 0 only on Healthy.
- **SDS-OPC-340** (FDS-OPC-20.6) The `healthcheck` shall keep the Compose defaults for `interval`, `timeout`, `retries`, and `start_period`, by setting none of them.
- **SDS-OPC-341** (FDS-OPC-19.5) The Compose service shall set `stop_grace_period: 30s`, because a shutdown against a silent server takes about 11 s.
- **SDS-OPC-261** (FDS-OPC-20.7) `OpcUaDeviceServiceHost` [PROPOSED] shall add the OpenTelemetry resource attribute `scada.device.id` [PROPOSED] from `Device:Id` (SDS-OPC-03) and export logs with `AddOpenTelemetry` [PROPOSED], so every exported record carries the device id.
- ~~**SDS-OPC-262**~~ Removed in 0.8.0 — logs reach Loki only through the OTel collector (SDS-OPC-261), so console entries need no device id.

### Metrics

- **SDS-OPC-147** (FDS-OPC-21.1, 21.2, 21.3, 21.4) `Program` shall add `OpenTelemetry.Extensions.Hosting` and `OpenTelemetry.Exporter.OpenTelemetryProtocol` [PROPOSED] with meter `Scada.OpcUaDeviceService` [PROPOSED], pinned to OpenTelemetry 1.22.0, which pulls `Microsoft.Extensions.*` 11.0.0.
- **SDS-OPC-280** (FDS-OPC-21.1, 21.2, 21.3, 21.4) `OpcUaDeviceMetrics` [PROPOSED] shall hold the instruments of SDS-OPC-148 … 151 on the meter of SDS-OPC-147.
- **SDS-OPC-148** (FDS-OPC-21.1) `ObservableGauge<int>` `scada.opcua.device.state` [PROPOSED] shall report `(int)OpcUaDeviceWorker.State`, which is 5 for `Misconfigured` by SDS-OPC-202.
- **SDS-OPC-149** (FDS-OPC-21.2) `Counter<long>` `scada.opcua.values.published` [PROPOSED] shall count confirmed value-changed messages, from which the backend derives values per second.
- **SDS-OPC-150** (FDS-OPC-21.3) `Histogram<double>` `scada.opcua.publish.latency` [PROPOSED] shall record milliseconds from `QueuedTagValue.ReceivedAt` to the broker confirmation, only for batches that were fully confirmed.
- **SDS-OPC-151** (FDS-OPC-21.4) `ErrorCountingLoggerProvider` [PROPOSED] shall increment `Counter<long>` `scada.opcua.errors` [PROPOSED] for each entry at `LogLevel.Error` or higher.
- ~~**SDS-OPC-152**~~ Removed in 0.8.0 — FDS-OPC-21.5 struck, only summary metrics (FDS Q-36).
- ~~**SDS-OPC-153**~~ Removed in 0.8.0 — FDS-OPC-21.6 struck, only summary metrics (FDS Q-36).

### Deployment and performance

- **SDS-OPC-154** (FDS-OPC-22.1) `OpcUaDeviceServiceHost` [PROPOSED] shall register one `OpcUaDeviceWorker` that serves the single `Device` returned for `Device:Id`.
- **SDS-OPC-155** (FDS-OPC-22.2) The csproj shall set `ContainerRepository` to `scada/opcua-device-service` [PROPOSED] for `dotnet publish /t:PublishContainer`.
- **SDS-OPC-156** (FDS-OPC-22.8) `ITagValuePublisher.PublishBatchAsync` shall publish every message of a batch before awaiting the first publisher confirmation.
- **SDS-OPC-260** (FDS-OPC-22.9) `AddTagAsync` shall apply no client-side limit to the number of tags added, so 1,000 active tags per device are monitored (see FDS Q-49).
- **SDS-OPC-157** (FDS-OPC-22.4) The value reader shall start a batch as soon as one value is readable and never wait on a timer to fill it.
- **SDS-OPC-158** (FDS-OPC-22.5) `ConnectAsync` shall pass `PublishingInterval` and `ScanRate` to the SDK unchanged and add no client-side sampling or delay, so a sub-500 ms configuration meets the limit (see FDS Q-33, Q-34, Q-35).
- **SDS-OPC-159** (FDS-OPC-22.6, 22.11) The csproj shall set `ServerGarbageCollection` to false [PROPOSED] to bound memory and threads per instance.
- **SDS-OPC-160** (FDS-OPC-22.7) After validation, `OpcUaDeviceWorker` shall log a Warning with `{DeviceName}` when `PublishingInterval` is above 500 ms (see FDS Q-32).
- **SDS-OPC-186** (FDS-OPC-22.7) `AddTagAsync` shall log a Warning with `{TagName}` when `Tag.ScanRate` is above 500 ms (see FDS Q-32).
- **SDS-OPC-245** (FDS-OPC-22.2) The container base image shall be the ASP.NET image `aspnet:10.0.16`, set with `ContainerBaseImage` [PROPOSED] in the csproj (advisory GHSA-jhxf-6qff-p2jg).
- **SDS-OPC-246** (FDS-OPC-15.2, 22.2) The service csproj shall pin `System.Text.Json` 11.0.1 (advisory GHSA-jhxf-6qff-p2jg).

### Bad quality on loss and stop

- **SDS-OPC-161** (FDS-OPC-23.11) `SetState` shall call `TagValuePipeline.PublishAllBadAsync` without awaiting it when the new state is `Faulted`, `Stopped`, or `Misconfigured`, or `Connecting` entered from `Connected` (see Q-10).
- **SDS-OPC-212** (FDS-OPC-23.11) `OpcUaDeviceWorker` shall pass to `PublishAllBadAsync` the active tags of the last configuration that passed the configuration checks, and an empty list before one has (see FDS Q-43).
- **SDS-OPC-162** (FDS-OPC-23.11) `PublishAllBadAsync` shall `TryWrite` one Bad `TagValueChanged` per passed tag into an unbounded priority channel and return a task that completes only when the broker has confirmed every one.
- **SDS-OPC-251** (FDS-OPC-23.2, 23.3, 23.11) If a Bad message stays unconfirmed, then the task of `PublishAllBadAsync` shall stay incomplete, leaving only the bounded waits of SDS-OPC-163 and 164 to end a wait for it.
- **SDS-OPC-378** (FDS-OPC-23.11) `OpcUaDeviceWorker._activeTags` shall be written with `Volatile.Write` and read with `Volatile.Read`, as `_loadedTags` is.
- **SDS-OPC-379** (FDS-OPC-23.7) `OpcUaConnection` shall dispose `_watchdogStop` when its session ends.
- **SDS-OPC-163** (FDS-OPC-23.2) On a stop command, `OpcUaDeviceWorker` shall await the confirmation of `PublishAllBadAsync` for at most 1000 ms before calling `OpcUaConnection.CloseAsync`.
- **SDS-OPC-164** (FDS-OPC-23.3) On `stoppingToken` cancellation, `OpcUaDeviceWorker` shall await the confirmation of `PublishAllBadAsync` for at most 1000 ms, then call `OpcUaConnection.CloseAsync`.
- **SDS-OPC-165** (FDS-OPC-23.9) The subscription option `KeepAliveCount` shall be max(1, 1000 / `PublishingInterval`) in integer division (see FDS Q-38).
- **SDS-OPC-166** (FDS-OPC-12.7, 23.7) `OnDataChangeNotificationAsync` and `OnKeepAliveNotificationAsync` shall store the UTC receive time in `OpcUaConnection.LastServerContact` [PROPOSED] with `Interlocked.Exchange`.
- ~~**SDS-OPC-167**~~ Removed in 0.9.0 — silence limit is a setting (FDS-OPC-23.5 struck), replaced by SDS-OPC-265.
- **SDS-OPC-265** (FDS-OPC-23.7) While the device state is `Connected`, a 100 ms `PeriodicTimer` in `OpcUaConnection` shall complete `Completion` with reason `ServerSilent` [PROPOSED] once `LastServerContact` is `OpcUaSettings.SilenceLimit` old.
- ~~**SDS-OPC-168**~~ Removed in 0.9.0 — silence now gives Faulted (FDS-OPC-17.16), replaced by SDS-OPC-264.
- ~~**SDS-OPC-264**~~ Removed in 0.18.0 — FDS-OPC-17.16 struck, silence gives Connecting, replaced by SDS-OPC-312.
- ~~**SDS-OPC-268** (FDS-OPC-23.8) After the subscription is created, `OpcUaConnection` shall log a Warning with the revised keep-alive interval when it exceeds 1000 ms (see Q-20).~~ Removed in 0.12.0 — FDS-OPC-23.8 struck, replaced by SDS-OPC-286.
- **SDS-OPC-286** (FDS-OPC-23.10) After the subscription is created, `OpcUaConnection` shall log a Warning with the revised keep-alive interval when it exceeds the requested one (see Q-20).
- **SDS-OPC-180** (FDS-OPC-12.6, 23.11) `PublishAllBadAsync` shall have a budget of ≤ 800 ms from its call to the broker confirmation of its last Bad message.
- **SDS-OPC-181** (FDS-OPC-12.6, 23.11) The Bad reader shall publish through `ITagValuePublisher.PublishPriorityBatchAsync` on a second RabbitMQ `IChannel` that the value reader never uses or locks (see Notes).
- **SDS-OPC-182** (FDS-OPC-23.11) The value reader shall drop a dequeued `QueuedTagValue` whose `ReceivedAt` precedes the latest Bad publication of its tag (see Q-07).
- **SDS-OPC-183** (FDS-OPC-13.3, 23.2, 23.3, 23.11) `PublishAllBadAsync` shall record each Bad in `DeadbandFilter` and skip a tag whose recorded last value is already Bad with a `null` value.

### Insecure setting warnings

- **SDS-OPC-174** (FDS-OPC-24.1) While `AutoAcceptUntrustedCertificates` is true, `OpcUaLog.AutoAcceptOn` [PROPOSED] shall log a Warning with `{DeviceName}` stating that auto-accept is on, only when the worker starts a connection attempt and not on `ConnectionState.Reconnecting`.
- **SDS-OPC-175** (FDS-OPC-24.2) While `SecurityMode` is `None`, `OpcUaLog.SecurityModeNone` [PROPOSED] shall log a Warning with `{DeviceName}` stating that security mode None is set, only when the worker starts a connection attempt and not on `ConnectionState.Reconnecting`.
- **SDS-OPC-176** (FDS-OPC-25.1) While `Device.Authentication` is `UserName` and `SecurityMode` is `None`, `OpcUaLog.UserNameWithoutSecurity` [PROPOSED] shall log a Warning with `{DeviceName}`, only when the worker starts a connection attempt and not on `ConnectionState.Reconnecting`.
- **SDS-OPC-177** (FDS-OPC-25.2) The message template of `OpcUaLog.UserNameWithoutSecurity` shall state that the user name and password may cross the network unencrypted.
- **SDS-OPC-178** (FDS-OPC-25.3) `OpcUaDeviceValidator` shall add no validation error for `DeviceAuthentication.UserName` combined with `OpcUaSecurityMode.None`.

## Notes

Reload in Idle and Misconfigured: there the worker awaits the load inline, so with no session open a stop or start command waits at most the 5000 ms request timeout (SDS-OPC-295).

AMQP `timestamp` (SDS-OPC-299) holds whole seconds by the AMQP standard. The body `timestamp` keeps milliseconds.

Configuration response (SDS-OPC-297): `device.settings` is a JSON object written as a string, because `Device.Settings` is a string. The ManagementService spec fixes this shape for both sides.

Value path: SDK callback `OnDataChangeNotificationAsync` → `TagValuePipeline.Process` (convert → filter → scale, CPU only) → `TagValuePipeline.TryWrite` (broker-down check, episode end) → value channel of `QueuedTagValue` (`DropOldest`, `itemDropped` → drop counters) → value reader → `RabbitMqTagValuePublisher.PublishBatchAsync` (batched confirms). Only broker I/O sits behind the value channel. Bad publications: `SetState` → `PublishAllBadAsync(tags, timestamp)` → priority channel → Bad reader.

Watchdog stop (SDS-OPC-379): `DetachSession` sets `_watchdogStop` to null before it disposes it, so no test can observe the disposal.

MonitoredTags constructor (SDS-OPC-369): `MonitoredTags(NamespaceTable namespaceUris, IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes, IAsyncTypeTable typeTree, bool readValueKinds, OpcUaSettings? settings, string deviceName, TagValuePipeline pipeline, Action<string?> unknownItem, ILogger logger)`. `readValueKinds` is true when the interface profile is not `None`.

Structure type loading (SDS-OPC-321) runs before the connection state handler is attached, as the owner accepted. A loss during a long load is caught only by the silence watchdog (SDS-OPC-265).

Heartbeat (SDS-OPC-131, 132): it repeats the last reported state, so two quick state changes may be reported out of order until the next heartbeat, at most 500 ms later.

Deferred by the owner on 2026-12-10: the implementation shares one `IChannel` between both readers behind a `SemaphoreSlim`, so a Bad batch can wait. SDS-OPC-181 stays the next-batch target.

Timing budget: FDS-OPC-12.6 (3 s) = silence detection ≤ silence limit + 100 ms (SDS-OPC-265) + Bad publication ≤ 800 ms (SDS-OPC-180). The write cutoff of 4500 ms leaves 500 ms of the 5000 ms reply deadline (see Q-28).

```csharp
// signatures
Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken ct);              // OpcUaConnection
Task<ConnectionEndReason> Completion { get; }                                    // Disconnected | ServerSilent
void SetState(DeviceState state, DateTime? badTimestamp = null);                 // OpcUaDeviceWorker
bool EndsOverflowEpisode();                                                      // TagValuePipeline, SDS-OPC-230
void RemoveTags(IReadOnlyCollection<Guid> tagIds);                               // TagValuePipeline, SDS-OPC-254
ValueTask<int> PublishPriorityBatchAsync(IReadOnlyList<TagValueChanged> m, CancellationToken ct); // SDS-OPC-181
Task OpcUaUserIdentityFactory.CheckCredentialAsync(Device device, CancellationToken ct);
enum WriteResult { ServerStatus = 0, Rejected = 1, OutcomeUnknown = 2 }
enum WriteRejectReason { UnknownTag = 0, TagDisabled = 1, InputTag = 2, ReadOnly = 3, NotConnected = 4,
  RequestTooOld = 5, ConversionFailed = 6, OutOfRange = 7, Timeout = 8 }  // SDS-OPC-275, ADR-0002
```

## Out of scope

- Buffering value changes while the message broker is unavailable — FDS-OPC-15.5 … 15.7 are struck in FDS 0.4.0 (FDS Q-18), so no SDS line implements them, and the value channel is emptied at outage start (SDS-OPC-239).
- Production values for security mode and auto-accept in `appsettings.json` — FDS-OPC-03.6 and 03.7 are struck in FDS 0.6.0, so SDS-OPC-19 and 20 are struck and the defaults of SDS-OPC-17 apply.
- Everything listed under Out of scope in the FDS.

## Open questions

- ~~**Q-01**~~ Resolved in 0.2.0: scaling stays in this service (SDS-OPC-169 … 171).
- ~~**Q-02**~~ Resolved in 0.4.0: new state `Misconfigured` for invalid configuration, Faulted for a load failure (SDS-OPC-202 … 214, 225).
- **Q-03** [RAISE TO FDS] @ivu — Which delay applies to the FDS-OPC-19.2 retry when the reconnect period itself is invalid (≤ 0)? Default: the last valid reconnect period, or 5000 ms if none (SDS-OPC-134, 184).
- ~~**Q-04**~~ Resolved in 0.10.0: validation rule FDS-OPC-02.13, keep-alive per FDS-OPC-23.9.
- ~~**Q-05**~~ Resolved in 0.9.0: Stopped on stop, shutdown, or configuration change, Faulted after silence or stopped reconnection (FDS-OPC-17.14 … 17.17).
- ~~**Q-06**~~ Resolved in 0.5.0: discard oldest with Warnings per overflow episode (SDS-OPC-226 … 235).
- **Q-07** [RAISE TO FDS] @ivu — FDS-OPC-23.6 (Bad within 1 s) conflicts with up to 10 s of queued values (FDS-OPC-15.4), which would also publish stale Good values after the Bad. May queued values older than the Bad be discarded? Default: yes (SDS-OPC-182). The 800 ms budget of SDS-OPC-180 also assumes the broker confirms within it, which FDS-OPC-15.4 does not guarantee.
- ~~**Q-08**~~ Resolved in 0.9.0: one Error entry per broker outage (FDS-OPC-20.2, 20.8, SDS-OPC-105).
- **Q-09** [RAISE TO FDS] @ivu — In FDS-OPC-15.8, is the "current value" the last value received from the server, or a fresh read from the server? Default: the last received value, including a Bad quality published by the service.
- **Q-10** [RAISE TO FDS] @ivu — Which value do Bad publications carry after a connection loss, a stop, or a conversion failure (FDS-OPC-12.6, 14.2, 14.7, 23.6)? Default: no value (`null`), as in FDS-OPC-11.1. Which timestamp do the Bad publications on a stop, a shutdown, a failed initial connection (Faulted), or entering Misconfigured carry (FDS-OPC-23.2, 23.3, 23.6)? Default: the current time of the injected `TimeProvider`.
- ~~**Q-11**~~ Resolved in 0.9.0: invalid tags are published Bad at subscription creation and not monitored (FDS-OPC-11.6, 11.7, 14.15).
- **Q-12** [RAISE TO FDS] @ivu — How is a write handled when the server data type of the node could not be read (SDS-OPC-114)? Default: reject it with reason `ServerDataTypeUnknown` [PROPOSED] without writing.
- **Q-13** [RAISE TO FDS] @ivu — Is a scaled value published as Double, or converted back to the tag's data type? Default: Double.
- ~~**Q-14**~~ Resolved in 0.11.0: fixed by ADR-0002 (Accepted 2026-12-14).
- **Q-15** @ivu — `QueueSize` and `DiscardOldest` are added to the service-local `OpcUaSettings` (SDS-OPC-258, 259), so the shared `Scada.Domain` `Tag` type does not change. Default: no ADR, but ManagementService must offer both settings in the device settings JSON.
- ~~**Q-16**~~ Resolved in 0.9.0: a counter satisfies FDS-OPC-21.2 (SDS-OPC-149).
- **Q-17** @ivu — Which secret store is used in production? Default: `ConfigurationCredentialProvider` over environment variables injected by the orchestrator.
- ~~**Q-18**~~ Resolved in 0.24.0: owner decision 2026-12-17, the device containers run under Docker Compose (SDS-OPC-49, 50, 337, 338).
- ~~**Q-42**~~ Resolved 2026-12-17 by @ivu: a small probe executable in the image (SDS-OPC-339).
- ~~**Q-43**~~ Resolved 2026-12-17 by @ivu: Compose defaults (SDS-OPC-340).
- ~~**Q-19**~~ Resolved in 0.9.0: `DataType.Byte` is `System.Byte`, the comment is corrected (SDS-OPC-253, 269, FDS-OPC-14.1, 14.7).
- **Q-20** @ivu — Verify these OPC UA SDK 2.0.3 members during implementation. Default: update the member names in this SDS if they differ, and raise a design change if a behavior differs.
  - Verified in 0.11.0: SDK 2.0.3 creates items in the background, `TryAddMonitoredItem` false carries no server code (SDS-OPC-276, 277).
  - The option names `QueueSize`, `DiscardOldest`, and `KeepAliveCount`, and `ConnectionState.Disconnected` as "reconnection stopped".
  - That `ManagedSessionBuilder.WithCheckDomain(bool)` exists in SDK 2.0.3 and turns the host name check on (SDS-OPC-306).
  - That the server accepts `LifetimeCount` at the requested value, or that the SDK names the option differently (SDS-OPC-307).
  - `UseEndpoint` with a `null` policy selecting the most secure policy (SDS-OPC-37).
  - That every SDK logger category starts with `Opc.Ua`, so `Logging:LogLevel:Opc.Ua` filters them all (SDS-OPC-142).
  - That a host name mismatch reaches the `CertificateValidation` handler as `BadCertificateHostNameInvalid`, rather than being refused earlier or not checked (SDS-OPC-56).
  - Whether `ManagedSession` retries a service call such as Write internally across a reconnect, which would break SDS-OPC-122.
  - Verified in 0.11.0: no `ManagedSession` hook reports each reconnect attempt, so SDS-OPC-139 logs `ConnectAsync` start and outcome and SDK state changes. SDS-OPC-174 … 176 log at those points.
  - `TypeInfo.GetBuiltInType` and the session type tree used by SDS-OPC-187, and `RejectUnknownRevocationStatus` in SDS-OPC-58.
  - That `ManagedSession` never calls `OnDataChangeNotificationAsync` with a notification from before a reconnect after raising `ConnectionState.Connected`, which SDS-OPC-69 relies on for FDS-OPC-10.4.
- **Q-21** [RAISE TO FDS] @ivu — SDS-OPC-45 stops creating the ECC application certificates that `CreateDefaultApplicationCertificates` creates today, so ECC security policies become unavailable. Default: RSA only, as in FDS-OPC-07.2.
- **Q-22** [RAISE TO FDS] @ivu — Which timestamp do the Bad values carry when the connection is lost before any notification or keep-alive message arrived since the device entered Connected (FDS-OPC-12.7)? Default: the time of entering Connected (SDS-OPC-173).
- ~~**Q-23**~~ Resolved in 0.4.0: shipped production configuration is the defaults, SDS-OPC-19 and 20 struck.
- ~~**Q-24**~~ Resolved in 0.4.0: a start command never overrides a disabled device (SDS-OPC-06, 34, 200, 201).
- **Q-25** [RAISE TO FDS] @ivu — Where auto-accept is on, is a server certificate with unknown revocation status (`BadCertificateRevocationUnknown`, `BadCertificateIssuerRevocationUnknown`) or an incomplete chain (`BadCertificateChainIncomplete`) accepted? Default: refused, as only `BadCertificateUntrusted` is accepted (SDS-OPC-55, 58).
- ~~**Q-26**~~ Resolved in 0.4.0: overflow is Bad or rejected, rounding half away from zero (SDS-OPC-215 … 222).
- ~~**Q-27**~~ Resolved in 0.4.0: write in flight at the cutoff gives outcome unknown (SDS-OPC-191, 223, 224).
- **Q-28** [RAISE TO FDS] @ivu — FDS-OPC-16.15 … 16.19 use the reply deadline (5000 ms) both as the time to return the reply and as the cutoff between sent and unsent writes. The SDS decides at a 4500 ms write cutoff so the reply reaches the requester in time, so a write ready at 4600 ms is rejected and a result at 4700 ms gives outcome unknown and a late-result Warning. Default: FDS reads "by the reply deadline" in 16.16 … 16.19 as "by 4500 ms after receipt".
- **Q-29** [RAISE TO FDS] @ivu — When a start command arrives while the device is disabled (FDS-OPC-05.6), does it still end a stop command (FDS-OPC-05.5), so that the device connects once it is enabled? Default: no, the start command is ignored entirely and a new start command is needed after enabling (SDS-OPC-200).
- ~~**Q-30**~~ Resolved in 0.9.0: a stop command in force gives Stopped (FDS-OPC-17.18, 17.19, SDS-OPC-209, 210).
- ~~**Q-31**~~ Resolved in 0.6.0: a non-finite scaled value is published Bad with no value (FDS-OPC-14.10, SDS-OPC-255).
- ~~**Q-32**~~ Resolved in 0.17.0: owner decision 2026-12-16, changes while the broker is down are not kept or published later (FDS-OPC-18.2, 18.3, SDS-OPC-131, 300).
- ~~**Q-33**~~ Resolved in 0.18.0: initial connect bounded to one attempt, worker retries forever, failures logged (SDS-OPC-309, 314, 315).
- ~~**Q-34**~~ Resolved in 0.18.0: the 1000 ms close budget also applies on the shutdown path (SDS-OPC-310).
- ~~**Q-35**~~ Resolved in 0.18.0: FDS 0.18.0 retries forever, 06.6, 17.6, 17.17 struck (SDS-OPC-41, 42).
- ~~**Q-36**~~ Resolved in 0.18.0: current value of every active tag requested after a reconnect (SDS-OPC-316).
- ~~**Q-37**~~ Resolved in 0.18.0: provider call made inside the load handling, sync or async (SDS-OPC-317).
- ~~**Q-38**~~ Resolved in 0.18.0: divide by the raw span before multiplying (SDS-OPC-92).
- ~~**Q-41**~~ Resolved 2026-12-17 by @ivu: 5000 ms between failed attempts to declare and consume the write queue (SDS-OPC-335).
- ~~**Q-44**~~ Resolved 2026-12-17 (owner, FDS 0.25.0 14.24): once per tag per service run. Was: FDS-OPC-14.24 does not say when "first time" restarts. Default: once per tag per service run, so a tag removed and re-added or a reload keeps its state (SDS-OPC-346).
- **Q-40** [RAISE TO FDS] @ivu — A tag of data type Json that receives a scalar value, or a tag of another data type that receives an array or structure: FDS-OPC-14.17, 14.18, 14.22 do not say. Default: arrays and structures always publish as JSON, a scalar on a Json tag gives Bad (FDS-OPC-14.2).
- ~~**Q-39**~~ Resolved in 0.20.0: MaxRetries 0 means unlimited, so a no-retry policy is used (SDS-OPC-309), the inner `ServiceResult` carries the network text (315), OPC PLC supports ResendData (316).

## Changelog

- 0.1.0 2026-12-10 @ivu — Initial draft against FDS 0.4.0, SDS-OPC-01 … 168 covering every live FDS line.
- 0.2.0 2026-12-10 @ivu — Re-baselined on FDS 0.5.0 with spec review fixes: scaling stays here (169 … 171), Bad timestamp is last server contact (172, 173), insecure-setting warnings (174 … 178), Bad reader budget (180 … 183), write state (188 … 191).
- 0.3.0 2026-12-10 @ivu — Value queue moved after conversion, filtering, and scaling, replacing `RawTagValue` with `QueuedTagValue`, struck 192 … 194, added 197 … 199, rewrote 91, 99, 103, 138, 150, 182.
- 0.4.0 2026-12-10 @ivu — Re-baselined on FDS 0.6.0: struck 19 and 20, added state `Misconfigured` (202 … 214, 225), start never overrides disabled (200, 201), integer conversion and overflow (215 … 222), outcome unknown (223, 224).
- 0.5.0 2026-12-10 @ivu — Re-baselined on FDS 0.7.0 and the implemented pipeline: non-finite values (241, 242), value queue overflow (226 … 240), integer enums on the wire (243, 244), RabbitMQ per ADR-0001 (247 … 250), image and package pins (245, 246), 251 … 254.
- 0.6.0 2026-12-10 @ivu — Re-baselined on FDS 0.8.0: added 255 (14.10), episode ends at ≤ 50 % full (230), 105 and 141 follow the `BrokerUnavailable` path, Q-31 resolved, coverage table removed, struck lines, questions, and Changelog slimmed.
- 0.7.0 2026-12-10 @ivu — Re-baselined on FDS 0.9.0: added 256 … 260, struck 70 and 71 (per-device queue, 258, 259), repointed 101 and 156 to 22.8, cited new FDS lines in 04, 24, 27, 28, 82, 88, 89, 159, removed resolved FDS Q references, rewrote Q-15.
- 0.8.0 2026-12-14 @ivu — Re-baselined on FDS 0.10.0: struck 152 and 153 (spans dropped), 147 drops `ActivitySource`, group renamed Metrics, added 261 (FDS-OPC-20.7). Added and struck 262 (console scope), as decided by the owner: logs reach Loki only through the OTel collector.
- 0.9.0 2026-12-14 @ivu — Re-baselined on FDS 0.11.0: struck 128, 167, 168, added 263 … 269 (close states, silence limit, keep-alive warning, Byte comment), repointed 15, 31, 74, 105, 127, 129, 141, 166, 169, 170, 173, 179, 208 … 210, 222, resolved Q-05, 08, 11, 16, 19, 30.
- 0.10.0 2026-12-14 @ivu — Re-baselined on FDS 0.12.0: added 270 (02.13), 165 repointed to 23.9, 208 and 210 cite 17.21 and 17.20, Q-04 resolved.
- 0.11.0 2026-12-14 @ivu — ADR-0002 accepted: cited, `[PROPOSED]` removed from fixed names, added 271 … 275, 278 … 280, 281 … 284 (two-shall lines split), struck 76 and 77 for 276 and 277, folded implementer findings into 74, 139, 141, 143, 147, 150, 172, 245, resolved Q-14.
- 0.12.0 2026-12-14 @ivu — Follows FDS 0.13.0: added 285 (stop gives Stopped in every state), struck 268 for 286 (keep-alive warning against the requested interval), 287, 288 (error tags in the tag diff, rejected items removed), 140, 154, 261 name `OpcUaDeviceServiceHost`, 289 (owner: after a stop, a later load still gives Misconfigured or Faulted), 284 reworded to match the SDK behaviour.
- 0.13.0 2026-12-14 @ivu — Follows FDS 0.14.0: struck 31 and 211 for 290 (reload before close) and 291 (Faulted only without a loaded configuration), added 292 … 294 (failed reload keeps the device), repointed 129, 289 to 17.23, 133 and Retry delay term widened.
- 0.14.0 2026-12-14 @ivu — Follows FDS 0.15.0 and amended ADR-0002: 02 extended, added 295 … 301 (timeout, https, body shape, outdated flag, message-id, state queue, tag-config during failed reload), 244 and 279 extended, heartbeat note.
- 0.15.0 2026-12-14 @ivu — Implementer findings: 302 (reload runs beside command and connection handling), 298 names `ReportConfigurationOutdated`, 300 holds 100 changes, two Notes (inline reload in Idle and Misconfigured, AMQP timestamp in seconds).
- 0.16.0 2026-12-16 @ivu — Follows FDS 0.16.0 and the phase 1 integration test findings: added 305 (empty localized text), 306 (host name check on), 307 (lifetime count), 303, 304 (state changes kept until the broker connection opens), Q-32, 88 cites 305.
- 0.17.0 2026-12-16 @ivu — Follows FDS 0.17.0 (owner decision, Q-32): struck 303 and 304, 131 limited to an open connection, added 308 (drop while closed), 300 rationale limited to an open connection, Q-32 resolved.
- 0.17.1 2026-12-16 @ivu — Questions only: Q-33 … 38 from the phase 3 integration test defects, no design line changed.
- 0.18.0 2026-12-16 @ivu — Follows FDS 0.18.0: struck 40, 80, 127, 264, added 309 … 318 (one-attempt connect, loss and failure states, logging, resend, reload catch, enum), amended 41, 42, 92, 126, 129, 161, 162, 172, 179, 180 … 183, 212, 251, resolved Q-33 … 38, Q-39.
- 0.19.0 2026-12-16 @ivu — Follows FDS 0.20.0: struck 89, added 319 … 327 (arrays and structures as JSON, ComplexTypes, Json data type, no scaling, whole-value change filter), Q-40.
- 0.20.0 2026-12-16 @ivu — Phase 4 run A findings: amended 309 (no-retry policy), 316, 63 (rejected-identity codes), 315, 172, 317, 322, resolved Q-39.
- 0.21.0 2026-12-16 @ivu — Follows FDS 0.21.0: struck 316, added 328 (first value of a new subscription), 329 (structure type load failure log), amended 174 … 176 (warn at attempt start only), removed accepted `[PROPOSED]` markers (42, 181, 309, 314, 322, 324).
- 0.22.0 2026-12-17 @ivu — Owner decisions: write queue non-durable and exclusive (282, ADR-0002 amendment 9), overflow episode end also checked after each channel read (330).
- 0.23.0 2026-12-17 @ivu — Follows FDS 0.22.0: struck 100 for fixed value queue capacity 100,000 with test-only override (331, 332), write queue consume retried after broker recovery (333 … 335), retry period 5000 ms (Q-41 resolved), broker heartbeat 10 s to meet the 30 s of 16.21 (336). Implementer findings: 333 skips attempts on a closed connection (keeps one Error per outage, FDS-20.8), 334 uses a new channel, `[PROPOSED]` removed from built names.
- 0.24.0 2026-12-17 @ivu — Follows FDS 0.23.0 (owner decision): Q-18 resolved for Docker Compose, 49 and 50 reworded to `compose.yaml`, struck 146 for 337 and 338 (liveness-only healthcheck), Q-42 and Q-43 added.
- 0.25.0 2026-12-17 @ivu — Owner decisions: probe executable (339, Q-42), Compose default healthcheck timings (340, Q-43), stop grace 30 s (341). Phase 5 finding: volume on `/home/app` with PKI root `/home/app/pki` (342), `[PROPOSED]` removed from built names (49, 337, 339).
- 0.26.0 2026-12-17 @ivu — Follows FDS 0.24.0: standard structures as JSON (320 narrowed to `IStructure`, added 343, 344, 323 cites 343), one Warning per tag on a structure that cannot convert (345 … 348, Q-44), intro names FDS 0.24.0, Changelog order made oldest first.
- 0.27.0 2026-12-17 @ivu — Q-44 resolved by the owner: once per tag per service run (FDS 0.25.0). Owner declined removing warned tags on tag removal.
- 0.28.0 2026-12-17 @ivu — Owner-accepted refactorings R1 to R5, design only: broker set-up and device id (349 … 351, 102, 195, 336), write path (352, 353, 358, 359, 72, 73), worker (354 … 357), tag rules (360, 361), value processing (362 … 364, 79, 255, 326), numeric check (365, 366, 85).
- 0.29.0 2026-12-21 @ivu — Owner decision: OpcUaConnection split, new 367 and 368, no existing line changed.
- 0.30.0 2026-12-21 @ivu — Owner decisions, architecture review: `MonitoredTags` (new 369 … 374, 185 and 114 and Terms reworded), `AnalogItem` and publish delegate (375, 376), 352 replaced by 377 (353 reworded), `Volatile` (378), `_watchdogStop` (379).
- 0.31.0 2026-12-21 @ivu — Implementation details from the architecture-review runs, owner decision 2026-12-21 (369, 371, 372, 376, 114, 138, Notes, `[PROPOSED]` dropped on built items).
- 0.32.0 2026-12-21 @ivu — Owner decision 2026-12-21: unsigned data types, new SDS-OPC-380, 381, Integer type term extended, Notes entry "Watchdog stop".
- 0.33.0 2026-12-21 @ivu — Owner decisions (phase 3 review): 190 names `ReplyOnce`, new 382 (every ByteString as Base64).
- 0.33.1 2026-12-22 @ivu — 349 names the shared `Scada.Messaging` location (SDS-MD-30).
- 0.34.0 2026-12-23 @ivu — FDS 0.27.0 (group 26, owner-requested change while In Review): new SDS-OPC-383 to 395, `SystemAlarmWriter` and System alarm hooks in the worker, Terms entry Cause key.
- 0.35.0 2026-12-23 @ivu — FDS 0.28.0 (26.12): new SDS-OPC-396. Reworded to the code: 383, 384, 385, 388, 391, 393, 394 (Q-53, Q-54 resolved). 26.10, 26.11 cites still fit.
