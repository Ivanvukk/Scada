---
title: Device configuration
level: SDS
area: CFG
project: Scada.ManagementService
parents: [device-configuration.fds.md]
status: Draft
owner: "@ivu"
version: 0.10.0
last_updated: 2026-12-22
---

# Device configuration — Software Design

ManagementService [PROPOSED] is a new ASP.NET Core minimal-API project (`src/Scada.ManagementService`, namespace `Scada.ManagementService`) that stores the shared `Scada.Domain` entities `Device` and `Tag` in PostgreSQL through EF Core, and serves them as JSON over HTTPS.

## Design

### Group 1 — Project, hosting, persistence, migrations, device CRUD

#### Project and hosting
- **SDS-CFG-01** (FDS-CFG-01.1, 06.1) [PROPOSED] Project `Scada.ManagementService` shall be a `Microsoft.NET.Sdk.Web` project on `net10.0` in `src/Scada.sln` with a project reference to `Scada.Domain`.
- **SDS-CFG-02** (FDS-CFG-01.1, 07.1) [PROPOSED] `Program.cs` shall bind only a Kestrel HTTPS endpoint, configured under the `Kestrel:Endpoints:Https` key of `appsettings.json`.
- **SDS-CFG-03** (FDS-CFG-01.2, 07.4) [PROPOSED] `ConfigureHttpJsonOptions` shall use `JsonSerializerDefaults.Web` without a `JsonStringEnumConverter`, so names are camelCase and every enum is an integer.
- **SDS-CFG-04** (FDS-CFG-01.2, 07.4) [PROPOSED] Record `DeviceDto` in `Scada.ManagementService.Contracts` shall carry `Id` and the device configuration fields under the property names of `Device`, with `Settings` as a JSON string.
- **SDS-CFG-05** (FDS-CFG-01.2, 02.2) [PROPOSED] Mapper `ConfigurationMapper` shall convert between `Device`, `Tag`, and their DTOs, so runtime and alarm fields never leave or enter the API.

#### Persistence and migrations
- **SDS-CFG-06** (FDS-CFG-06.1, 06.2) [PROPOSED] `ManagementDbContext` in `Scada.ManagementService.Persistence` shall expose `DbSet<Device>` and `DbSet<Tag>` using the Npgsql provider (`Npgsql.EntityFrameworkCore.PostgreSQL`).
- **SDS-CFG-07** (FDS-CFG-06.1) [PROPOSED] The connection string shall come from the key `ConnectionStrings:ManagementDb`, with its secret part kept out of committed files.
- **SDS-CFG-08** (FDS-CFG-06.2, 02.2) [PROPOSED] `TagConfiguration` shall `Ignore` `CurrentValue`, `PreviousValue`, `Quality`, `ValueTimestamp`, `AlarmEnabled`, `HighAlarmLimit`, and `LowAlarmLimit`, so they have no column.
- **SDS-CFG-09** (FDS-CFG-06.1, 06.2) [PROPOSED] Entity configurations shall store enums as integers, `Settings` as `text`, and timestamps as `timestamptz`, so stored items stay unchanged.
- ~~**SDS-CFG-10** (FDS-CFG-06.1, 06.2) [PROPOSED] Migration `InitialCreate` in `Persistence/Migrations` shall create the tables `devices` and `tags`.~~ Struck in 0.5.0: `tags` comes from SDS-CFG-66, replaced by SDS-CFG-67.
- **SDS-CFG-67** (FDS-CFG-06.1, 06.2) [PROPOSED] Migration `InitialCreate` in `Persistence/Migrations` shall create the table `devices`.
- **SDS-CFG-11** (FDS-CFG-06.1) [PROPOSED] `Program.cs` shall call `Database.MigrateAsync` once at start, before the endpoints accept requests.
- **SDS-CFG-12** (FDS-CFG-06.3) [PROPOSED] Every create, update, and delete handler shall write with one `SaveChangesAsync` call and send its response only after that call completes.
- **SDS-CFG-13** (FDS-CFG-01.3, 01.5, 01.6) [PROPOSED] `DeviceConfiguration` shall set a global query filter `ArchivedAt == null` on `Device`, so archived devices are hidden from device reads and lists.

#### Device operations
- **SDS-CFG-14** (FDS-CFG-01.1, 01.7) [PROPOSED] `POST /api/devices` shall store a new `Device`, whose `Entity` constructor sets `Id` with `Guid.CreateVersion7`, and return `201` with the `DeviceDto`.
- **SDS-CFG-15** (FDS-CFG-01.2) [PROPOSED] `GET /api/devices/{deviceId}` shall return the `DeviceDto` of one device found with `AsNoTracking`.
- **SDS-CFG-16** (FDS-CFG-01.3) [PROPOSED] `GET /api/devices` shall return the `DeviceDto` of every device that the query filter lets through.
- **SDS-CFG-17** (FDS-CFG-01.4, 01.7, 01.8) [PROPOSED] `PUT /api/devices/{deviceId}` shall copy every configuration field of a `Device` built from the request onto the stored `Device`, set `UpdatedAt`, and leave `Id` unchanged.
- **SDS-CFG-68** (FDS-CFG-01.4) [PROPOSED] `PUT /api/devices/{deviceId}` shall return `200` with the `DeviceDto` of the stored device after a successful update.
- **SDS-CFG-18** (FDS-CFG-01.5, 02.9) [PROPOSED] `DELETE /api/devices/{deviceId}` shall set `ArchivedAt` and `UpdatedAt` of the `Device`, leave every `Tag` row untouched, and return `204`.
- **SDS-CFG-19** (FDS-CFG-01.6) [PROPOSED] A read, update, delete, or enabled request for a missing or archived device shall return `404` with a `ProblemDetails` body.
- **SDS-CFG-20** (FDS-CFG-03.2) [PROPOSED] `PUT /api/devices/{deviceId}/enabled` with body `{ "isEnabled": bool }` shall store `Device.IsEnabled`, so later reads return it.
- **SDS-CFG-21** (FDS-CFG-03.1, 03.3) [PROPOSED] The device enabled handler shall change only `IsEnabled` and `UpdatedAt`, without loading or writing any `Tag`.

#### Configuration errors
- **SDS-CFG-22** (FDS-CFG-05.4) [PROPOSED] `ConfigurationRequestReader` shall read the request body as a `JsonObject` and return `400` with a `ProblemDetails` body if it is not a JSON object.
- **SDS-CFG-23** (FDS-CFG-05.1, 05.3) [PROPOSED] `ConfigurationErrors` shall collect every error as an item name and a message, for the response to list in the `errors` member of `ValidationProblemDetails`.
- **SDS-CFG-24** (FDS-CFG-05.1, 05.8, 05.11, 05.17, 05.21) [PROPOSED] `DeviceRequestValidator` shall check only that `name`, `deviceType`, and `settings` are present, each item has its JSON type, and each enumeration item passes `Enum.IsDefined`.
- **SDS-CFG-25** (FDS-CFG-05.2) [PROPOSED] A create or update handler shall return `422` before it changes any entity if `ConfigurationErrors` is not empty.
- **SDS-CFG-26** (FDS-CFG-05.6, 05.12, 05.13) [PROPOSED] `DeviceRequestValidator` shall add an error on item `name` if a non-archived `Device` with another `Id` has a name that is equal by ordinal comparison.
- **SDS-CFG-27** (FDS-CFG-05.6, 05.12, 05.13) [PROPOSED] The table `devices` shall have a case-sensitive unique index on `Name` filtered by `"ArchivedAt" IS NULL`, so a violation is reported as the error of SDS-CFG-26.
- **SDS-CFG-28** (FDS-CFG-01.9) [PROPOSED] `ConfigurationMapper` shall build a `Device` from a new instance and copy only the items present in the request, so omitted items hold the defaults of the Notes.
- **SDS-CFG-70** (FDS-CFG-05.1, 05.11, 05.17, 05.21) The JSON item checks for presence, JSON type, and `Enum.IsDefined` shall be internal static methods of `Requests/JsonItemChecks.cs`, used by `DeviceRequestValidator` and `TagRequestValidator`.
- **SDS-CFG-72** (FDS-CFG-05.14, 05.21) `DeviceRequestValidator` shall add the error "The name must not be empty." on item `name` if `name` is "", without trimming.
- **SDS-CFG-73** (FDS-CFG-05.15, 05.21) `TagRequestValidator` shall add the error "The name must not be empty." on item `name` if `name` is "", without trimming.
- **SDS-CFG-74** (FDS-CFG-05.17) `JsonItemChecks` shall report "A value is required." for a required item that is missing or JSON null, before any type check.
- **SDS-CFG-75** (FDS-CFG-05.18) `JsonItemChecks` shall accept JSON null for an optional item without a type check.
- **SDS-CFG-76** (FDS-CFG-05.18, 01.9, 02.13) `ConfigurationMapper` shall treat a JSON null optional item as left out, so it holds the default of the Notes.
- **SDS-CFG-77** (FDS-CFG-05.19, 05.21) `TagRequestValidator` shall add the error `JsonItemChecks.NameEmptyPart`, "The name must not have an empty part between dots.", on item `name` if a non-empty `name` split at `.` has an empty part.
- **SDS-CFG-78** (FDS-CFG-05.20) When `TagRequestValidator` adds the error of SDS-CFG-77, `TagRequestLog.NameEmptyPart` shall log an Error with `{TagName}` set to the rejected name, through an `ILogger<TagRequestValidator>` constructor argument.
- **SDS-CFG-71** (FDS-CFG-01.6, 02.6, 05.2, 05.6, 05.7, 05.12, 07.5) The results `Unprocessable`, `DeviceNotFound`, and the name-conflict mapping shall be internal static members of `Endpoints/ConfigurationResults.cs`, used by the device, tag, and configuration endpoints.

### Group 2 — Tag CRUD

#### Tag model and storage
- **SDS-CFG-30** (FDS-CFG-02.2, 07.4) [PROPOSED] Record `TagDto` in `Scada.ManagementService.Contracts` shall carry `Id`, `DeviceId`, and the tag configuration fields under the property names of `Tag`.
- **SDS-CFG-31** (FDS-CFG-02.9) [PROPOSED] `TagConfiguration` shall map `Tag.DeviceId` as a foreign key to `Device` with `OnDelete(DeleteBehavior.Restrict)` and no navigation property.
- **SDS-CFG-32** (FDS-CFG-05.7) [PROPOSED] The table `tags` shall have a unique index on `Name` that covers the tags of archived devices.
- **SDS-CFG-33** (FDS-CFG-08.1) [PROPOSED] The table `tags` shall have an index on `DeviceId`.
- ~~**SDS-CFG-34** (FDS-CFG-06.2) [PROPOSED] Migration `AddTags` shall create the foreign key and the indexes of SDS-CFG-31 to SDS-CFG-33.~~ Struck in 0.5.0: replaced by SDS-CFG-66, which also makes `DeviceId` nullable.
- **SDS-CFG-66** (FDS-CFG-06.2, 02.17) [PROPOSED] Migration `AddTags` shall create the table `tags` with a nullable `DeviceId`, and the foreign key and indexes of SDS-CFG-31 to SDS-CFG-33.

#### Tag operations
- **SDS-CFG-35** (FDS-CFG-02.1, 02.10) [PROPOSED] `POST /api/devices/{deviceId}/tags` shall store a new `Tag`, whose `Entity` constructor sets `Id` with `Guid.CreateVersion7`, and return `201` with the `TagDto`.
- **SDS-CFG-36** (FDS-CFG-02.6) [PROPOSED] The tag create handler shall look up the device before validation, so a missing or archived device gives `404` and nothing is written.
- **SDS-CFG-37** (FDS-CFG-02.2) [PROPOSED] `GET /api/tags/{tagId}` shall return the `TagDto` of one tag found with `AsNoTracking`.
- **SDS-CFG-38** (FDS-CFG-02.3, 02.14) [PROPOSED] `GET /api/devices/{deviceId}/tags` shall return the `TagDto` of every tag with that `DeviceId`, or `404` under SDS-CFG-19 if the device is missing or archived.
- **SDS-CFG-39** (FDS-CFG-02.11, 02.9) [PROPOSED] `GET /api/tags` shall return the `TagDto` of every tag, with no join to `Device`, so tags of archived devices are included.
- **SDS-CFG-40** (FDS-CFG-02.4, 02.10, 02.12, 02.15) [PROPOSED] `PUT /api/tags/{tagId}` shall copy every configuration field, including `DeviceId`, of a `Tag` built from the request onto the stored `Tag`, set `UpdatedAt`, and leave `Id` unchanged.
- **SDS-CFG-69** (FDS-CFG-02.4) [PROPOSED] `PUT /api/tags/{tagId}` shall return `200` with the `TagDto` of the stored tag after a successful update.
- **SDS-CFG-41** (FDS-CFG-02.5) [PROPOSED] `DELETE /api/tags/{tagId}` shall remove the `Tag` row and return `204`.
- **SDS-CFG-42** (FDS-CFG-02.7) [PROPOSED] A read, update, delete, or enabled request for a missing tag shall return `404` with a `ProblemDetails` body.
- **SDS-CFG-43** (FDS-CFG-04.1) [PROPOSED] `PUT /api/tags/{tagId}/enabled` with body `{ "isEnabled": bool }` shall store `Tag.IsEnabled`, so later reads return it.
- **SDS-CFG-44** (FDS-CFG-04.2) [PROPOSED] The tag enabled handler shall change only `IsEnabled` and `UpdatedAt`.

#### Tag configuration errors
- **SDS-CFG-45** (FDS-CFG-05.1, 05.9, 05.11, 05.17, 05.21) `TagRequestValidator` shall check only that `name`, `tagType`, `dataType`, and `address` are present, each item has its JSON type, each enumeration item passes `Enum.IsDefined`, and `deviceId` is validated on update only.
- **SDS-CFG-46** (FDS-CFG-05.7, 05.12) [PROPOSED] `TagRequestValidator` shall add an error on item `name` if any `Tag` with another `Id` has a name that is equal by ordinal comparison, whatever the state of its device.
- **SDS-CFG-47** (FDS-CFG-05.7, 05.12) [PROPOSED] A unique-index violation of SDS-CFG-32 shall give the error of SDS-CFG-46.
- **SDS-CFG-48** (FDS-CFG-02.13) [PROPOSED] `ConfigurationMapper` shall build a `Tag` from a new instance and copy only the items present in the request, so omitted items hold the defaults of the Notes.
- **SDS-CFG-49** (FDS-CFG-02.16) [PROPOSED] `TagRequestValidator` shall add an error on item `deviceId` if its value is not null and no non-archived `Device` has that `DeviceId` in an update request.

#### Tag without device
- **SDS-CFG-58** (FDS-CFG-02.17, 02.18, 02.19, 02.20) [PROPOSED] `Tag.DeviceId` in `src/Scada.Domain/Tags/Tag.cs` shall change from `Guid` to `Guid?`, with `TagDto.DeviceId` following the same type.
- ~~**SDS-CFG-59** (FDS-CFG-02.17) [PROPOSED] Migration `MakeTagDeviceIdNullable` in `Persistence/Migrations` shall alter the column `DeviceId` of `tags` to allow null, with the foreign key and index of SDS-CFG-31 and 33 kept.~~ Struck in 0.5.0: owner decision, there is no `tags` table yet, so SDS-CFG-66 creates `DeviceId` nullable from the start.
- **SDS-CFG-60** (FDS-CFG-02.17) [PROPOSED] `POST /api/tags` shall store a new `Tag` with `DeviceId` null, whose `Entity` constructor sets `Id` with `Guid.CreateVersion7`, and return `201` with the `TagDto`.
- **SDS-CFG-61** (FDS-CFG-02.17) [PROPOSED] `POST /api/tags` shall read and validate its body with `TagRequestValidator` and `ConfigurationMapper` as SDS-CFG-35 does, and ignore a `deviceId` item in the body.
- **SDS-CFG-62** (FDS-CFG-02.18, 02.19) [PROPOSED] `PUT /api/tags/{tagId}` shall store `DeviceId` as null, or as the given existing device id, so SDS-CFG-40 sets or removes the device with one copy.
- **SDS-CFG-63** (FDS-CFG-02.20) [PROPOSED] `GET /api/tags` of SDS-CFG-39 shall return tags with `DeviceId` null, because it filters on nothing and joins no `Device`.
- **SDS-CFG-64** (FDS-CFG-02.21, 07.2) The query of SDS-CFG-51 shall compare `Tag.DeviceId == deviceId`, so a tag with `DeviceId` null never enters any configuration document.
- **SDS-CFG-65** (FDS-CFG-02.19, 02.22) [PROPOSED] `TagRequestValidator` shall add the error "A value is required." on item `deviceId` if an update request has no `deviceId` property, while an explicit null passes.

### Group 3 — Configuration endpoint and scale

#### Configuration endpoint
- **SDS-CFG-50** (FDS-CFG-07.1) `GET /api/devices/{deviceId:guid}/configuration` shall be mapped as a minimal-API route in `Endpoints/ConfigurationEndpoint.cs`.
- **SDS-CFG-51** (FDS-CFG-07.2) Record `ConfigurationDocument(DeviceDto Device, IReadOnlyList<TagDto> Tags)` shall be returned with the device and all tags whose `DeviceId` equals the route value.
- **SDS-CFG-52** (FDS-CFG-07.3) The document shall contain disabled devices and disabled tags with `isEnabled` set from `Device.IsEnabled` and `Tag.IsEnabled`.
- **SDS-CFG-53** (FDS-CFG-07.4) The document shall be serialized with `DeviceDto`, `TagDto`, and the options of SDS-CFG-03, so it parses into `Device` and `Tag` with `JsonSerializerDefaults.Web` as in `ManagementServiceConfigurationProvider`.
- **SDS-CFG-54** (FDS-CFG-07.5) The endpoint shall return `404` with a `ProblemDetails` body if the device is missing or archived.
- **SDS-CFG-55** (FDS-CFG-07.6) The endpoint shall read from the database on every call, so no cache is used.

#### Scale
- **SDS-CFG-56** (FDS-CFG-08.1) The service shall enforce no count limit on devices or tags, with the indexes of SDS-CFG-27, 32, and 33 serving the name checks and the tag queries.
- **SDS-CFG-57** (FDS-CFG-08.2) The endpoint shall load the tags with one `AsNoTracking` query projected to `TagDto` with `Select`, so no change tracking cost grows with the tag count.

## Notes

Wire shape of the configuration document, parsed by `ManagementServiceConfigurationProvider.ConfigurationDocument(Device? Device, List<Tag>? Tags)`:

```json
{ "device": { "id": "…", "name": "…", "description": "…", "deviceType": 1, "isEnabled": true,
              "reconnectPeriod": 5000, "authentication": 0, "credentialId": null, "settings": "{…}" },
  "tags": [ { "id": "…", "deviceId": "…", "name": "…", "tagType": 0, "dataType": 3, "isEnabled": true, "…": "…" } ] }
```

Default values of a new `Device` (`src/Scada.Domain/Devices/Device.cs`):
- `Name`: empty string. `Description`: empty string. `DeviceType`: no initialiser, so the default of the enum type.
- `IsEnabled`: true. `ReconnectPeriod`: 5000. `Authentication`: `DeviceAuthentication.None`.
- `CredentialId`: null (nullable, no initialiser). `Settings`: `"{}"`.

Default values of a new `Tag` (`src/Scada.Domain/Tags/Tag.cs`):
- `Name`: empty string. `Description`: empty string. `TagType`: no initialiser, so the default of the enum type.
- `DataAccess`: `DataAccess.ReadWrite`. `DataType`: no initialiser, so the default of the enum type.
- `DeviceId`: `Guid?`, no initialiser, so null (was `Guid.Empty`, see Q-09). `Address`: empty string. `EngineeringUnit`: empty string.
- `RawMin`, `RawMax`, `ScaledMin`, `ScaledMax`: null (nullable, no initialiser).
- `DecimalPlaces`: 2. `ScanRate`: 1000. `Deadband`: 0.0. `IsEnabled`: true.

`Id`, `CreatedAt`, `UpdatedAt`, and `ArchivedAt` come from `Entity` (`src/Scada.Domain/Data/Entity.cs`) and are not configuration items.

Test projects [PROPOSED]: `tests/Scada.ManagementService.Tests` (unit, validators and mapper) and `tests/Scada.ManagementService.IntegrationTests` (`WebApplicationFactory`, `Testcontainers.PostgreSql`, one `PostgresFixture` as in `BrokerFixture`).

## Open questions
- Resolved 2026-12-16 by @ivu in FDS 0.4.0: Q-01 (01.5), Q-02 (05.13), Q-03 (05.8, 05.9), Q-04 (05.11, undefined value is an error), Q-05 (02.14), Q-06 (02.15, tags can move), Q-07 (05.12).
- ~~**Q-08**~~ Superseded by Q-09: `deviceId` default is now null, not `Guid.Empty`.
- ~~**Q-09**~~ Resolved 2026-12-20: only an explicit null removes the device, a missing `deviceId` is a configuration error (FDS-CFG-02.22, SDS-CFG-65).

## Changelog
- 0.10.0 2026-12-22 @ivu — Owner decision 2026-12-22 (tag name parts): 05.16 re-pointed to 05.21 in SDS-CFG-24, 45, 70, 72, 73, new SDS-CFG-77, 78 (empty part error and log).
- 0.9.0 2026-12-21 @ivu — Owner decision (UI check): FDS 05.18 in new SDS-CFG-75, 76, SDS-CFG-65 names the message "A value is required.", SDS-CFG-74 leaves optional items to 75.
- 0.8.0 2026-12-21 @ivu — Owner decision (UI check): FDS 05.5, 05.10 replaced by 05.16, 05.17 in SDS-CFG-24, 45, 70, new SDS-CFG-72 to 74 (empty name, required value).
- 0.7.0 2026-12-21 @ivu — Owner decision 2026-12-21, architecture review: new SDS-CFG-70, 71 (shared checks and results), SDS-CFG-45 states `deviceId` on update only, `[PROPOSED]` dropped on 50 to 57 and 64.
- 0.6.0 2026-12-21 @ivu — Owner decision: device and tag updates return `200` with the stored DTO, as the UI expects (new 68, 69).
- 0.5.0 2026-12-21 @ivu — Owner decision: `tags` created with nullable `DeviceId` (34 and 59 struck, new 66), 10 struck (new 67, `InitialCreate` creates `devices` only).
- 0.4.0 2026-12-20 @ivu — Owner decision Q-09: missing `deviceId` on update is an error, explicit null removes the device (new 65).
- 0.3.0 2026-12-20 @ivu — Owner decision: tag without device, new SDS-CFG-58 to 64 for FDS-CFG-02.17 to 02.21, SDS-CFG-49 amended, Q-08 superseded by Q-09.
- 0.2.0 2026-12-17 @ivu — Follow FDS 0.4.0: Q-01 to Q-07 resolved, new SDS-CFG-28, 48, 49, defaults in Notes, SDS-CFG-24, 27, 36, 43, 55, 56 reworded to one shall in place.
- 0.1.0 2026-12-16 @ivu — Initial draft: SDS-CFG-01 to 57 in three groups, Q-01 to Q-07.
