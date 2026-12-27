---
title: Production jobs
level: SDS
area: JOB
project: Scada.JobService
parents: [jobs.fds.md]
status: Draft
owner: "@ivu"
version: 0.5.0
last_updated: 2026-12-27
---

# Production jobs — Software Design

Jobs are stored by EF Core in the own database of the JobService, served by minimal API endpoints under `/api/jobs`, sent as a method call on the RabbitMQ call queue of [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md), and shown in the Jobs tab of the Production UI of [production-ui.sds.md](../../../Scada.ProductionUi/docs/specs/production-ui.sds.md) ([ADR-0008](../../../../docs/adr/0008-production-ui-and-job-service.md)). C# names are in namespace `Scada.JobService`, UI names are relative to `src/Scada.ProductionUi/src`.

## Design

### Hosting
- **SDS-JOB-111** (FDS-JOB-05.5) Project `Scada.JobService` [PROPOSED] shall be a `Microsoft.NET.Sdk.Web` project on `net10.0` in `src/Scada.sln`, with a reference to `Scada.Messaging` and a Kestrel HTTPS endpoint configured as in SDS-CFG-02.
- **SDS-JOB-112** (FDS-JOB-02.4, 02.5, 02.6, 02.7) The JobService shall hold own copies [PROPOSED] of `ConfigurationErrors`, `JsonItemChecks`, `ConfigurationResults`, and `ConfigurationRequestReader` in `Requests`, with the behavior they have in the ManagementService.

### Persistence
- **SDS-JOB-01** (FDS-JOB-01.1, 01.2, 01.3, 01.4, 01.5, 01.9) Class `Job` [PROPOSED] in `Persistence/Job.cs` shall hold `Id`, `DeviceId`, `PlannedDay` as `DateOnly`, `JobName`, the optional texts, `ContinueAtJobEnd` as `bool`, and `MouldId`.
- **SDS-JOB-02** (FDS-JOB-01.6, 01.7, 01.8, 01.10) `Job` shall hold `NominalParts` and `NominalBoxParts` as `long`, `ExpectedCycleTime` as `double` seconds, and `NumCavities` as `int`.
- **SDS-JOB-03** (FDS-JOB-02.2, 08.3, 08.8) `Job` shall hold `SendState` as enum `JobSendState` [PROPOSED] with `NotSent` 0, `Sent` 1, `SendFailed` 2, plus `SentAt` as nullable UTC `DateTime` and `SendFailureReason` as nullable `string`.
- **SDS-JOB-04** (FDS-JOB-02.3, 05.5) `JobConfiguration` [PROPOSED] in `Persistence/JobConfiguration.cs` shall map `Job` to table `jobs` with key `Id`, `PlannedDay` as `date`, `SentAt` as `timestamp with time zone`, and `SendState` as `int`.
- **SDS-JOB-05** (FDS-JOB-05.2) `JobConfiguration` shall add the non-unique index `IX_jobs_PlannedDay` [PROPOSED] on `PlannedDay`.
- **SDS-JOB-06** (FDS-JOB-02.8) `JobConfiguration` shall declare no foreign key to a device table, as the JobDb holds none, so the device check of SDS-JOB-17 is the only link.
- **SDS-JOB-07** (FDS-JOB-05.5) `JobDbContext` [PROPOSED] in `Persistence/JobDbContext.cs` shall expose `DbSet<Job> Jobs`, apply `JobConfiguration` in `OnModelCreating`, and use the Npgsql provider.
- **SDS-JOB-08** (FDS-JOB-05.5) One EF Core migration `InitialCreate` [PROPOSED] in `Persistence/Migrations` shall create table `jobs` and its index, with `Program.cs` calling `Database.MigrateAsync` once at start, as SDS-CFG-11.
- **SDS-JOB-125** (FDS-JOB-01.13) `Job` shall hold `PlannedStart` [PROPOSED] as `TimeOnly`, the local time of day on `PlannedDay` in minutes with seconds 0.
- **SDS-JOB-126** (FDS-JOB-01.13) `JobConfiguration` shall map `PlannedStart` to the required column `planned_start` [PROPOSED] of type `time`.
- **SDS-JOB-127** (FDS-JOB-01.13, 05.5) One EF Core migration `AddPlannedStart` [PROPOSED] shall add the column `planned_start`, with 00:00 for existing rows.
- **SDS-JOB-113** (FDS-JOB-05.5) The connection string of `JobDbContext` shall come from the key `ConnectionStrings:JobDb` [PROPOSED] for the database `scada_jobs` [PROPOSED], with its secret part kept out of committed files.

### Device data from the ManagementService
- **SDS-JOB-114** (FDS-JOB-02.8, 07.1, 07.2, 07.5) `ManagementClient` [PROPOSED] in `Devices/ManagementClient.cs` shall be a typed `HttpClient` whose base address comes from the key `ManagementService:BaseUrl`, as in SDS-OPC-02.
- **SDS-JOB-115** (FDS-JOB-02.8, 05.6, 07.1) `ManagementClient` shall call `GET /api/devices` and `GET /api/devices/{deviceId}` of SDS-CFG-16 and SDS-CFG-15 and return a `DeviceDto` copy [PROPOSED] with `Id`, `Name`, and `Settings`.
- **SDS-JOB-116** (FDS-JOB-07.2, 07.5) `ManagementClient` shall call `GET /api/devices/{deviceId}/machine-description` of SDS-MD-21 and return its `Content`, or null for the answer 404.
- **SDS-JOB-117** (FDS-JOB-02.8, 07.4) `ManagementClient` shall return null for the answer 404 of `GET /api/devices/{deviceId}`, which hides archived devices.
- **SDS-JOB-118** (FDS-JOB-07.1) If the ManagementService cannot be reached or answers another status, then `ManagementClient` shall throw `HttpRequestException`, so the endpoint answers 500 (see Q-08).

### Request mapping and validation
- **SDS-JOB-09** (FDS-JOB-02.1, 03.1) `JobItems` [PROPOSED] in `Contracts/JobItems.cs` shall name the request items `deviceId`, `plannedDay`, `plannedStart`, `jobName`, `jobDescription`, `customerName`, `productionDatasetName`, `productionDatasetDescription`, `material`, `productName`, `productDescription`, `continueAtJobEnd`, `nominalParts`, `nominalBoxParts`, `expectedCycleTime`, `mouldId`, and `numCavities`.
- **SDS-JOB-10** (FDS-JOB-02.1, 03.1) `JobRequestValidator` [PROPOSED] in `Requests/JobRequestValidator.cs` shall be a scoped class that returns `ConfigurationErrors` for a `JsonObject` body, read by `ConfigurationRequestReader` of SDS-JOB-112.
- **SDS-JOB-11** (FDS-JOB-02.4) `JobRequestValidator` shall add the error `JsonItemChecks.Required` or `JsonItemChecks.NameEmpty` to `jobName` if it is missing, null, or the empty string.
- **SDS-JOB-12** (FDS-JOB-02.5) `JobRequestValidator` shall add the error `JsonItemChecks.Required` to `nominalParts` if it is missing or null.
- **SDS-JOB-13** (FDS-JOB-02.6) `JobRequestValidator` shall add an error to `nominalParts`, `nominalBoxParts`, or `numCavities` if its value is not a JSON integer of 0 or more that fits `long`, or `int` for `numCavities`.
- **SDS-JOB-14** (FDS-JOB-02.6) `JobRequestValidator` shall add an error to `expectedCycleTime` if its value is not a JSON number of 0 or more.
- **SDS-JOB-15** (FDS-JOB-01.3, 01.4, 01.5, 01.9) `JobRequestValidator` shall check the optional texts with `JsonItemChecks.CheckString` and `continueAtJobEnd` with `JsonItemChecks.CheckBoolean`.
- **SDS-JOB-16** (FDS-JOB-02.7) `JobRequestValidator` shall add `JsonItemChecks.Required` to `deviceId` or `plannedDay` if it is missing or null, and an error if `plannedDay` is not a `yyyy-MM-dd` date.
- **SDS-JOB-17** (FDS-JOB-02.8, 03.4) `JobRequestValidator` shall add the error "The device is unknown." to `deviceId` if `ManagementClient.GetDeviceAsync` returns null for that GUID.
- **SDS-JOB-128** (FDS-JOB-02.9) `JobRequestValidator` shall add `JsonItemChecks.Required` to `plannedStart` if it is missing or null.
- **SDS-JOB-129** (FDS-JOB-02.10, 03.4) `JobRequestValidator` shall add an error to `plannedStart` if its value is not a JSON string of the form `HH:mm` that `TimeOnly.TryParseExact` accepts.
- **SDS-JOB-18** (FDS-JOB-02.4, 02.5, 02.6, 02.7, 02.8, 02.9, 02.10) `JobRequestValidator` shall collect the errors of all items before it returns, so one rejection names every faulty item.
- **SDS-JOB-19** (FDS-JOB-01.11, 01.12) `JobMapper` [PROPOSED] in `Contracts/JobMapper.cs` shall store a missing or null optional text as the empty string and a missing or null optional number as 0.
- **SDS-JOB-20** (FDS-JOB-01.5) `JobMapper` shall store a missing or null `continueAtJobEnd` as false.
- **SDS-JOB-21** (FDS-JOB-05.1, 05.3) `JobDto` [PROPOSED] in `Contracts/JobDto.cs` shall carry `id`, every item of SDS-JOB-09, `sendState` as its integer, `sentAt`, and `sendFailureReason`, with `plannedDay` as `yyyy-MM-dd` and `plannedStart` as `HH:mm`.

### HTTP endpoints
- **SDS-JOB-22** (FDS-JOB-02.1, 03.1, 04.1, 05.1, 05.2, 06.1) `JobEndpoints.MapJobEndpoints` [PROPOSED] in `Endpoints/JobEndpoints.cs` shall map the group `/api/jobs`, called from `Program.cs`.
- **SDS-JOB-23** (FDS-JOB-05.2, 05.3, 05.7) `GET /api/jobs?day=yyyy-MM-dd` shall return 200 with the `JobDto` of every job of that `PlannedDay`, for all devices, read with `AsNoTracking` and ordered by `PlannedStart`, then `JobName` ordinally.
- **SDS-JOB-24** (FDS-JOB-05.2) If `day` is missing or not a `yyyy-MM-dd` date, then `GET /api/jobs` shall return 422 with the error on item `day`, as `ConfigurationResults.Unprocessable`.
- **SDS-JOB-25** (FDS-JOB-05.1, 05.4) `GET /api/jobs/{jobId:guid}` shall return 200 with the `JobDto`, or 404 as SDS-JOB-31.
- **SDS-JOB-26** (FDS-JOB-02.1, 02.2, 02.3) `POST /api/jobs` shall validate, store the job with `SendState` `NotSent`, and return 201 with `Location` `/api/jobs/{id}` and the `JobDto`.
- **SDS-JOB-27** (FDS-JOB-02.4, 02.5, 02.6, 02.7, 02.8, 02.9, 02.10) If the validator returns errors, then `POST /api/jobs` shall return 422 through `ConfigurationResults.Unprocessable` before any entity changes.
- **SDS-JOB-28** (FDS-JOB-03.1, 03.2, 03.3) `PUT /api/jobs/{jobId:guid}` shall copy the validated items to the stored job, leave `SendState`, `SentAt`, and `SendFailureReason` unchanged, and return 200 with the `JobDto`.
- **SDS-JOB-29** (FDS-JOB-03.4) If the validator returns errors, then `PUT /api/jobs/{jobId:guid}` shall return 422 through `ConfigurationResults.Unprocessable` and store nothing.
- **SDS-JOB-30** (FDS-JOB-04.1, 04.2) `DELETE /api/jobs/{jobId:guid}` shall remove the job row with one `SaveChangesAsync` and return 204.
- **SDS-JOB-31** (FDS-JOB-03.5, 04.3, 05.4, 07.6) If the job does not exist, then `PUT`, `DELETE`, `GET` by id, and `POST /api/jobs/{jobId}/send` shall return 404 `ProblemDetails` titled "Job not found".
- **SDS-JOB-32** (FDS-JOB-03.5) `PUT /api/jobs/{jobId:guid}` shall look up the job before it reads the body, as `TagEndpoints.UpdateAsync` of the ManagementService does.
- **SDS-JOB-33** (FDS-JOB-06.1, 08.9) `POST /api/jobs/{jobId:guid}/send` shall return 200 with the `JobDto` that `JobSender` of SDS-JOB-34 returns, whatever the new send state.
- **SDS-JOB-34** (FDS-JOB-02.1, 06.1) `Program.cs` shall register `JobRequestValidator` and `JobSender` as scoped, `JobCallClient` as singleton, and the typed `ManagementClient` of SDS-JOB-114 with `AddHttpClient`.
- **SDS-JOB-119** (FDS-JOB-05.6) `GET /api/devices` [PROPOSED] shall return 200 with `id` and `name` of each device that `ManagementClient` of SDS-JOB-115 returns.
- **SDS-JOB-130** (FDS-JOB-11.2, 11.3) `POST /api/jobs/send-day?day=yyyy-MM-dd` [PROPOSED] shall call `JobSender.SendDayAsync` of SDS-JOB-132 and return 200 with no body.
- **SDS-JOB-131** (FDS-JOB-12.1, 12.3, 12.7) `GET /api/devices/{deviceId}/recipes` [PROPOSED] shall return 200 with `[{ name, description }]` from `RecipeReader` of SDS-JOB-145, or 502 if `RecipeReader` returns null.
- **SDS-JOB-120** (FDS-JOB-09.2, 10.16) `Program.cs` shall call `UseCors` with a policy that allows the origins of the string array key `Cors:AllowedOrigins` [PROPOSED] and any header and method, with http://localhost:5174 as development value.
- **SDS-JOB-124** (FDS-JOB-05.5) [PROPOSED] `appsettings.Development.json` shall set the Kestrel HTTPS endpoint to https://localhost:5103, so it runs beside the ManagementService.

### Sending
- **SDS-JOB-35** (FDS-JOB-06.1, 06.6, 06.10) `JobSender` [PROPOSED] in `Jobs/JobSender.cs` shall read the tracked job once at the start of a send and send those values, so a later change does not alter the call.
- **SDS-JOB-36** (FDS-JOB-07.1, 07.4) Unless the `interfaceProfile` of `Settings` from `ManagementClient` equals `Euromap77` ignoring case, `JobSender` shall set `SendFailed` with the reason "Device is not a EUROMAP 77 device" and make no call.
- **SDS-JOB-37** (FDS-JOB-07.1, 07.4) If `Settings` is not a JSON object or `ManagementClient.GetDeviceAsync` returns null, then `JobSender` shall set `SendFailed` with the reason of SDS-JOB-36.
- **SDS-JOB-38** (FDS-JOB-07.2, 07.3, 07.5) `JobSender` shall take `interfaces[0].name` from the machine description of `ManagementClient`, or set `SendFailed` with the reason "No Machine description with an Interface" and make no call.
- **SDS-JOB-39** (FDS-JOB-06.1) `JobCallBuilder` [PROPOSED] in `Jobs/JobCallBuilder.cs` shall build a `MethodCallRequest` with the first Interface name, `objectPath` "`{Imm2Mes}`Jobs/`{GeneralTypes}`JobInPreparation", `methodName` "SetCyclicJobData", and `requestTimestamp` from the `TimeProvider`.
- **SDS-JOB-168** (FDS-JOB-06.1, 11.3, 12.1) `EuromapNamespaces` in `Jobs/EuromapNamespaces.cs` shall hold `Imm2Mes` "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#" and `GeneralTypes` "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#", written `{Imm2Mes}` and `{GeneralTypes}` in object paths and method names.
- **SDS-JOB-40** (FDS-JOB-06.2) `JobCallBuilder` shall list `inputs` in the order JobName, JobDescription, CustomerName, ProductionDatasetName, ProductionDatasetDescription, Material, ProductName, ProductDescription, ContinueAtJobEnd, NominalParts, NominalBoxParts, ExpectedCycleTime, MouldId, NumCavities.
- **SDS-JOB-41** (FDS-JOB-06.3) `JobCallBuilder` shall write Material, ProductName, and ProductDescription each as a JSON array of one string.
- **SDS-JOB-42** (FDS-JOB-06.4) `JobCallBuilder` shall write ContinueAtJobEnd as a JSON boolean, and NominalParts, NominalBoxParts, and NumCavities as JSON integers, which `ArgumentConverter` of SDS-CMP-74 converts to UInt64 and UInt32.
- **SDS-JOB-43** (FDS-JOB-06.5) `JobCallBuilder` shall write ExpectedCycleTime as the JSON number `ExpectedCycleTime * 1000`, the milliseconds of the Duration shape of SDS-CMP-52.
- **SDS-JOB-44** (FDS-JOB-06.7) `JobSender` shall make exactly one `JobCallClient.CallAsync` per send, with the method SetCyclicJobData, and call no other method.
- **SDS-JOB-45** (FDS-JOB-06.8, 06.9) `JobSender` shall not read `SendState` before it sends.

### Sending a day
- **SDS-JOB-132** (FDS-JOB-11.3, 11.13) `JobSender.SendDayAsync(DateOnly day, CancellationToken)` [PROPOSED] shall read the tracked jobs of the day, group them by `DeviceId`, and run one send per device with `Task.WhenAll`.
- **SDS-JOB-133** (FDS-JOB-11.4) For each device, `JobSender` shall order its jobs by `PlannedStart`, then `JobName` ordinally, and pass them as one list to `JobListCallBuilder`.
- **SDS-JOB-134** (FDS-JOB-11.11, 11.12, 11.13) For each device, `JobSender` shall apply the checks of SDS-JOB-36 to 38, and on a failure set `SendFailed` with that reason on all its jobs and send nothing for it.
- **SDS-JOB-135** (FDS-JOB-11.3) `JobListCallBuilder` [PROPOSED] in `Jobs/JobListCallBuilder.cs` shall build a `MethodCallRequest` with `objectPath` "`{Imm2Mes}`Jobs", `methodName` "`{GeneralTypes}`SendCyclicJobList", and one input, the job array.
- **SDS-JOB-164** (FDS-JOB-11.16) When `JobSender` sends a day, it shall make no call other than SendCyclicJobList.
- **SDS-JOB-136** (FDS-JOB-11.4, 11.5) `JobListCallBuilder` shall write the input as a JSON array of objects, one per job in order, with the List element fields as member names in their order.
- **SDS-JOB-137** (FDS-JOB-11.6) `JobListCallBuilder` shall write Material, ProductName, ProductDescription, ExpectedCycleTime, and the numbers of each element as SDS-JOB-41 to 43 state.
- **SDS-JOB-138** (FDS-JOB-11.7) `JobListCallBuilder` shall write PlannedStart as ISO 8601 UTC string of `PlannedDay` plus `PlannedStart`, in `TimeZoneInfo.Local` converted by `TimeZoneInfo.ConvertTimeToUtc` (see Q-13).
- **SDS-JOB-139** (FDS-JOB-11.8) `JobListCallBuilder` shall write JobClassification and JobPriority of each element as the empty string.
- **SDS-JOB-140** (FDS-JOB-11.9) `JobListCallBuilder` shall write PlannedProductionTime of each element as the JSON number 0.
- **SDS-JOB-141** (FDS-JOB-11.10) `JobListCallBuilder` shall write LatestEnd of each element as the ISO 8601 string "0001-01-01T00:00:00Z" (see Q-14).
- **SDS-JOB-142** (FDS-JOB-11.14) `JobSender` shall make one `JobCallClient.CallAsync` per device and set the send state of every job of the list by the rules of SDS-JOB-55 to 59.
- **SDS-JOB-143** (FDS-JOB-11.15) When the reply is `Rejected` with reason `UnknownMethod` for `SendCyclicJobList`, then `JobSender` shall set `SendFailed` with "Machine does not support job lists" on all jobs of the list.
- **SDS-JOB-144** (FDS-JOB-11.12, 11.14) `JobSender` shall save the jobs of all devices with one `SaveChangesAsync` after every device is done.

### Call client
- **SDS-JOB-46** (FDS-JOB-06.6) `MethodCallContract` [PROPOSED] in `Messaging/MethodCallContract.cs` shall hold the records `MethodCallRequest` and `MethodCallResponse` and the enums `MethodCallResult` and `MethodCallRejectReason`, as the own copy of ADR-0002 section 3 and 4.
- **SDS-JOB-47** (FDS-JOB-06.6) `MethodCallContract` shall name the queue as `BrokerContracts.DeviceQueue(deviceId)` followed by `.call`, and serialize with camelCase names and enums as integers.
- **SDS-JOB-48** (FDS-JOB-06.6, 08.1) `JobCallClient` [PROPOSED] in `Messaging/JobCallClient.cs` shall open one connection from `BrokerConnection.CreateFactory(RabbitMqOptions)` on the first call and keep it for later calls.
- **SDS-JOB-49** (FDS-JOB-06.6) `JobCallClient` shall declare one reply queue named by the broker, non-durable, exclusive, and auto-delete, and consume it with a consumer that completes a pending call by `CorrelationId`.
- **SDS-JOB-50** (FDS-JOB-06.6) `JobCallClient` shall publish the request through the default exchange with routing key the call queue of the device and set `ReplyTo`, a new `CorrelationId`, and `ContentType` `application/json`.
- **SDS-JOB-51** (FDS-JOB-08.1, 08.7) `JobCallClient` shall wait for the reply with `Task.WaitAsync` for 10 s on the injected `TimeProvider`, then return the outcome `NoReply` [PROPOSED].
- **SDS-JOB-52** (FDS-JOB-06.6) `JobCallClient` shall ignore a reply whose `CorrelationId` has no pending call and remove each pending call when its wait ends.
- **SDS-JOB-53** (FDS-JOB-08.6) If the broker connection or the publish throws, then `JobCallClient` shall not catch the exception, so the send endpoint answers 500 and the send state stays as it was (see Q-02).
- **SDS-JOB-54** (FDS-JOB-06.6) `JobCallClient` shall implement `IAsyncDisposable` and close its channel and connection when the host stops.

### Send result
- **SDS-JOB-55** (FDS-JOB-08.2, 08.3, 08.10) When the reply is `ServerStatus` with `statusCode` 0, then `JobSender` shall set `SendState` `Sent`, `SentAt` from `TimeProvider.GetUtcNow()`, and `SendFailureReason` null.
- **SDS-JOB-56** (FDS-JOB-08.5, 08.8, 08.11) When the reply is `ServerStatus` with another `statusCode`, then `JobSender` shall set `SendFailed` with the reason "Bad status 0x" and the code as 8 hex digits, and `SentAt` null.
- **SDS-JOB-57** (FDS-JOB-08.4, 08.8, 08.11) When the reply is `Rejected`, then `JobSender` shall set `SendFailed` with the reason "Rejected: " and the name of the `MethodCallRejectReason`, and `SentAt` null.
- **SDS-JOB-58** (FDS-JOB-08.6, 08.8, 08.11) When the reply is `OutcomeUnknown`, then `JobSender` shall set `SendFailed` with the reason "Outcome unknown", and `SentAt` null.
- **SDS-JOB-59** (FDS-JOB-08.7, 08.8, 08.11) When the outcome is `NoReply`, then `JobSender` shall set `SendFailed` with the reason "no reply in time", and `SentAt` null.
- **SDS-JOB-60** (FDS-JOB-07.4, 07.5, 08.11) When `JobSender` sets `SendFailed` before a call, it shall also set `SentAt` null and keep the job data unchanged.
- **SDS-JOB-61** (FDS-JOB-08.9) `JobSender` shall save the job with one `SaveChangesAsync` after the send state is set and return its `JobDto`.
- **SDS-JOB-62** (FDS-JOB-08.4, 08.5) If a reply holds a `result` or a `reason` that `MethodCallContract` does not define, then `JobSender` shall throw `InvalidOperationException`.

### Recipes
- **SDS-JOB-145** (FDS-JOB-12.1, 12.2) `RecipeReader` [PROPOSED] in `Jobs/RecipeReader.cs` shall call `JobCallClient` with `objectPath` "`{Imm2Mes}`ProductionDatasetManagement/`{GeneralTypes}`ProductionDatasetLists", `methodName` "GetProductionDatasetList", and the inputs "" and "".
- **SDS-JOB-146** (FDS-JOB-12.1, 12.7) `RecipeReader` shall take the Interface by the checks of SDS-JOB-36 to 38 and return null if a check fails or the reply is not `ServerStatus` 0 with outputs.
- **SDS-JOB-147** (FDS-JOB-12.3) `RecipeReader` shall read the first output as a JSON array and return the members `Name` and `Description` of each element as `RecipeDto` [PROPOSED] `name` and `description`.
- **SDS-JOB-148** (FDS-JOB-12.7) `RecipeReader` shall return null for the outcome `NoReply`, `Rejected`, `OutcomeUnknown`, or a missing output.

### Tabs and routes
- **SDS-JOB-63** (FDS-JOB-09.1) The `TabList` of `AppShell` (SDS-PUI-07) shall show the tab "Jobs" with `texts.tabs.jobs`.
- **SDS-JOB-64** (FDS-JOB-09.1) `AppShell` shall select the tab "Jobs" for the path `/`.
- **SDS-JOB-65** (FDS-JOB-09.1) `routes.tsx` shall map the path `/` to `JobListPage` inside the layout route, as SDS-PUI-08 states.

### API client
- **SDS-JOB-66** (FDS-JOB-09.2, 10.4, 10.7, 10.10, 10.12) Module `api/jobsApi.ts` [PROPOSED] shall export `getJobs(day)`, `createJob`, `updateJob`, `deleteJob`, and `sendJob`, which call the paths of SDS-JOB-23 to 33 through `request` with the `jobServiceUrl` of SDS-PUI-04.
- **SDS-JOB-67** (FDS-JOB-09.3, 10.5) `api/types.ts` shall declare `JobDto` with the camelCase members of SDS-JOB-21 and `JobInput` as `JobDto` without `id` and the send members.
- **SDS-JOB-68** (FDS-JOB-09.17) `api/enums.ts` shall map the `sendState` values 0, 1, and 2 to `jobSendStateNames` as "Not sent", "Sent", and "Send failed".
- **SDS-JOB-121** (FDS-JOB-09.13, 10.3) Module `api/devicesApi.ts` [PROPOSED] shall export `getDevices`, which calls `GET /api/devices` of SDS-JOB-119 through `request`, with `DeviceDto` as `id` and `name` in `api/types.ts`.

### Job table
- **SDS-JOB-69** (FDS-JOB-09.2) `jobs/JobListPage` [PROPOSED] shall start with the chosen day set to the local calendar date of the browser and load `getJobs` with `useApiLoad` and the chosen day as dependency.
- **SDS-JOB-70** (FDS-JOB-09.3, 09.19) `JobListPage` shall show the jobs in answer order in a Fluent `DataGrid` with no sorting and no pager, and the columns job name, device, nominal parts, and send state.
- **SDS-JOB-149** (FDS-JOB-09.18) `JobListPage` shall show a column "Start" with `plannedStart` of the row, placed before the job name.
- **SDS-JOB-165** (FDS-JOB-09.18) `JobDto` in `api/types.ts` shall carry `plannedStart`.
- **SDS-JOB-71** (FDS-JOB-09.4, 09.5, 09.6, 09.7) `JobListPage` shall show above the table the chosen day in a `Input type="date"` with "Previous day" and "Next day" `Button`s that set the day one calendar day earlier or later.
- **SDS-JOB-72** (FDS-JOB-09.8) `JobListPage` shall give `PageHeader` a "Refresh" action that calls `reload` of the table load and of the device load of SDS-JOB-75.
- ~~**SDS-JOB-73** (FDS-JOB-09.9) `JobListPage` shall start a load only on mount, on a change of the chosen day, on Refresh, and after a save, a delete, or a failed lookup, with no timer.~~ Replaced by SDS-JOB-204 (FDS 0.5.0).
- **SDS-JOB-74** (FDS-JOB-09.10, 09.11) `JobListPage` shall show "No jobs" for an empty answer and "Loading…" while `loading` of `useApiLoad` is true, in both cases instead of the table.
- **SDS-JOB-75** (FDS-JOB-09.13, 09.14) `JobListPage` shall load `getDevices` of SDS-JOB-121 and show the device name of the row's `deviceId`, or the `deviceId` if the answer holds no such device.
- **SDS-JOB-76** (FDS-JOB-09.12, 10.16) On an `unreachable` result of any request, `JobListPage` shall show the `UnreachableBanner` of SDS-PUI-18 instead of the table.
- **SDS-JOB-77** (FDS-JOB-09.12) On a `serverError` result of the table load, `JobListPage` shall show the toast of SDS-PUI-19 instead of the table.
- **SDS-JOB-78** (FDS-JOB-09.15) For `sendState` 1, `JobListPage` shall show "Sent" and `formatLocalTime(sentAt)` of `time.ts` in `@scada/ui-shared`.
- **SDS-JOB-79** (FDS-JOB-09.16) The header of the send state column shall be its text followed by the browser zone in parentheses.
- **SDS-JOB-80** (FDS-JOB-09.17) For `sendState` 2, `JobListPage` shall show "Send failed" and `sendFailureReason`.
- **SDS-JOB-81** (FDS-JOB-09.2, 09.3) `texts.ts` of SDS-PUI-09 shall hold the tab name, page title, column headers, action names, dialog texts, state texts, and the unreachable message of the Jobs tab.

### Job actions
- **SDS-JOB-82** (FDS-JOB-10.1, 10.2) `JobListPage` shall give `PageHeader` the primary action "New job", which opens `jobs/JobFormDialog` [PROPOSED], a Fluent `Dialog`, with the chosen day as `plannedDay`.
- **SDS-JOB-83** (FDS-JOB-10.2, 01.13) `JobFormDialog` shall offer a `Field` per item of SDS-JOB-09: `Input` for texts, `type="date"` for the day, `type="time"` for `plannedStart`, `type="number"` for numbers, `Switch` for `continueAtJobEnd`.
- **SDS-JOB-84** (FDS-JOB-10.3) `JobFormDialog` shall offer the device as a Fluent `Dropdown` of the names of `getDevices`, and send the chosen `id`.
- **SDS-JOB-85** (FDS-JOB-10.4, 10.7) After the interface accepts a save, `JobListPage` shall close the dialog, set the chosen day to `plannedDay` of the returned job, and reload the table.
- **SDS-JOB-86** (FDS-JOB-10.15) On `configurationErrors`, `JobFormDialog` shall show `ErrorSummary` and `FieldError` of `@scada/ui-shared` with the labels of `texts.jobItems`, keep every entered value, and stay open.
- **SDS-JOB-87** (FDS-JOB-10.2) `JobFormDialog` shall send an empty or unreadable number input as `null` for the interface to report.
- **SDS-JOB-88** (FDS-JOB-10.5) When the user selects the job name, `JobListPage` shall open `jobs/JobDetailsDialog` [PROPOSED], which shows every item and the send state in a grid of label and value rows from the loaded row.
- **SDS-JOB-89** (FDS-JOB-10.6, 10.7) Each row shall offer an "Edit" `Button` that opens `JobFormDialog` filled from the row and sends `PUT /api/jobs/{id}` on save.
- **SDS-JOB-90** (FDS-JOB-10.8, 10.9, 10.10) Each row shall offer a "Delete" `Button` that opens `ConfirmDialog` of `@scada/ui-shared` naming the job and, after confirmation, sends `DELETE /api/jobs/{id}` and reloads the table.
- **SDS-JOB-91** (FDS-JOB-10.11, 10.12) Each row shall offer a "Send" `Button` that sends `POST /api/jobs/{id}/send`.
- **SDS-JOB-92** (FDS-JOB-10.13) While the send of a job runs, `JobListPage` shall show "Sending…" in its send state cell and disable its "Send" `Button`.
- **SDS-JOB-93** (FDS-JOB-10.14) When a send returns `ok`, `JobListPage` shall replace the row by the returned `JobDto`, without reloading the table.
- **SDS-JOB-94** (FDS-JOB-03.5, 04.3, 07.6) On `notFound` of an edit, delete, or send, `JobListPage` shall reload the table.
- **SDS-JOB-150** (FDS-JOB-11.2) `api/jobsApi.ts` shall export `sendDay(day)` for `POST /api/jobs/send-day`.
- **SDS-JOB-166** (FDS-JOB-11.1, 11.2) `JobListPage` shall give `PageHeader` a "Send day" action beside Refresh that calls `sendDay` with the chosen day.
- **SDS-JOB-151** (FDS-JOB-11.17) While `sendDay` runs, `JobListPage` shall disable "Send day" and show "Sending…" in its place.
- **SDS-JOB-152** (FDS-JOB-11.18) When `sendDay` ends, `JobListPage` shall reload the table.
- **SDS-JOB-153** (FDS-JOB-12.4) `api/jobsApi.ts` shall export `getRecipes(deviceId)` for `GET /api/devices/{deviceId}/recipes`.
- **SDS-JOB-167** (FDS-JOB-12.4) `JobFormDialog` shall call `getRecipes` when a device is chosen.
- **SDS-JOB-154** (FDS-JOB-12.4, 12.5, 12.8) `JobFormDialog` shall show the production dataset name in a Fluent `Combobox` with `freeform`, whose options are the recipe names.
- **SDS-JOB-155** (FDS-JOB-12.6) When the user picks a recipe, `JobFormDialog` shall set the production dataset name and description fields to its `name` and `description`.
- **SDS-JOB-156** (FDS-JOB-12.7, 12.8) If `getRecipes` does not return `ok`, then `JobFormDialog` shall show "Recipes not available" at the field and keep it accepting free text.

### Job progress
- **SDS-JOB-176** (FDS-JOB-13.1, 13.4) Hook `useJobProgress` in `jobs/jobProgress.ts` shall load `getTags` once per set of devices with a Sent job, and poll `getTagValues` with `usePoll` of SDS-MLD-80.
- **SDS-JOB-177** (FDS-JOB-13.2) `progressTags` shall take the first tag by name on Jobs/ActiveJob/JobName of the device, and JobStatus, JobGoodPartsCounter, and JobBadPartsCounter below the same Interface.
- **SDS-JOB-178** (FDS-JOB-13.1, 13.2, 13.3) The Progress column shall show the texts of the Good values, joined by a comma, only when the JobName value equals `jobName`.
- **SDS-JOB-179** (FDS-JOB-13.5) When `getTags` or the latest poll fails, the column shall show `texts.progressNotAvailable` for each Sent job.

### Job list requests
- **SDS-JOB-169** (FDS-JOB-14.1) Typed `HttpClient` `EventClient` on `EventService:BaseUrl` shall read `GET /api/events/latest` of SDS-EVT-66 with `eventTypeName`, and return `DeviceId` and `EventId` of each record.
- **SDS-JOB-170** (FDS-JOB-14.1, 14.2) Hosted service `JobListRequestWatcher` in `Jobs/` shall read the records of RequestCyclicJobListEventType at start and then every 1000 ms.
- **SDS-JOB-171** (FDS-JOB-14.3, 14.5) The watcher shall treat a record as new when the previous ok answer did not hold its device and event id, and none as new in the first ok answer.
- **SDS-JOB-172** (FDS-JOB-14.1, 14.3) The watcher shall call `JobSender.SendDeviceDayAsync` once per device with new records, with the local date of `TimeProvider`, and log the answer at Information.
- **SDS-JOB-173** (FDS-JOB-14.6) The watcher shall log a failed read at Error once until the next ok read, and keep polling.
- ~~**SDS-JOB-174** (FDS-JOB-14.1, 14.4) `JobSender.SendDeviceDayAsync` shall send the jobs of one device and day by SDS-JOB-133 to 143 and save them, and do nothing without jobs.~~ Replaced by SDS-JOB-182 (FDS 0.5.0).
- **SDS-JOB-175** (FDS-JOB-14.7) The watcher shall log an exception of an answer at Error and continue.
- **SDS-JOB-182** (FDS-JOB-14.1, 14.8) `JobSender.SendDeviceDayAsync` shall send the jobs of one device and day by SDS-JOB-133 to 143, also when there are none, save them, and return their number and the failure reason.

### Job queue
- **SDS-JOB-183** (FDS-JOB-15.4, 15.5) `Job` shall hold `RunState` of enum `JobRunState` with NotRun 0, Starting 1, Running 2, Finished 3, and Stopped 4, which `JobDto` carries as last member.
- **SDS-JOB-184** (FDS-JOB-15.4) Table `job_queues` shall hold one `JobQueue` per device with `DeviceId` as key, `Day`, `State`, `Reason`, `CurrentJobId`, `NextJobId`, `Confirmed`, `StartedAt`, and `ChangedAt`.
- **SDS-JOB-185** (FDS-JOB-15.1, 15.3) Enum `JobQueueState` shall hold Off 0, On 1, and Waiting 2, stored as integer.
- **SDS-JOB-186** (FDS-JOB-15.1, 15.3, 15.6) `PUT /api/job-queues/{deviceId}` with `{ enabled }` shall switch the queue on for the local date of `TimeProvider` or off, change nothing if it already is, and return its `JobQueueDto`.
- **SDS-JOB-187** (FDS-JOB-16.4) `POST /api/job-queues/{deviceId}/confirm` shall set `Confirmed` on a waiting queue, and answer 409 when the queue does not wait.
- **SDS-JOB-188** (FDS-JOB-18.2) `GET /api/job-queues` shall return `deviceId`, `day`, `state`, `reason`, `currentJobId`, and `changedAt` of each queue.
- **SDS-JOB-189** (FDS-JOB-16.1, 17.9) Typed `HttpClient` `TagClient` on `TagService:BaseUrl` shall read `GET /api/tags` and `GET /api/tag-values` of SDS-TWT-15 and SDS-TWT-16.
- **SDS-JOB-190** (FDS-JOB-16.1, 16.3, 16.9, 17.10) `MachineJobReader` shall read JobName, MouldId, and ProductionDatasetName of ActiveJob and JobStatus of ActiveJobValues, by the first tag by name with the address on the Interface of SDS-JOB-38.
- **SDS-JOB-191** (FDS-JOB-17.9) `MachineJobReader` shall return no machine status when a request fails or a value is missing or not Good, and then read the tag list again next time.
- **SDS-JOB-192** (FDS-JOB-16.1) Hosted service `JobQueueRunner` shall run one step of `JobQueueStepper` for each queue that is not Off, at start and then every 1000 ms.
- **SDS-JOB-193** (FDS-JOB-15.3, 16.2) `JobQueueMemory` shall hold one lock per device, which a step and the endpoints of SDS-JOB-186 and 187 hold while they work on its queue.
- **SDS-JOB-194** (FDS-JOB-16.1, 16.5, 16.6, 16.7) Without a current job, a step shall take over the first NotRun or Stopped job with the active job name in status 6, and start the next job in status 8.
- **SDS-JOB-195** (FDS-JOB-15.1, 15.5, 16.3, 17.7, 17.8) The next job shall be the first NotRun job of the device and day in the order of SDS-JOB-133, compared ordinally by `MouldId` and `ProductionDatasetName`.
- **SDS-JOB-196** (FDS-JOB-16.2, 17.2) A start shall save the job as Starting with `StartedAt` before its first call, so that a restart never starts it twice.
- **SDS-JOB-197** (FDS-JOB-16.2) `JobCallBuilder` shall build SetCyclicJobData on the ActiveJob object, and ResetJobCounters and StartJob without inputs on the ActiveJobValues object.
- **SDS-JOB-198** (FDS-JOB-16.8, 17.1) `JobSender.FailureReason` shall give the reason of a call outcome by SDS-JOB-55 to 62, or null for a Good reply, for the send and for each call of a start.
- **SDS-JOB-199** (FDS-JOB-17.1, 17.2, 17.3, 17.4, 17.5, 17.6, 17.11) Switching off shall clear the current and next job, store the reason, and set the run state to Stopped for a running job and NotRun for a starting job.
- **SDS-JOB-200** (FDS-JOB-17.12) The runner shall log an exception of a step at Error and switch the queue off with its message.
- **SDS-JOB-201** (FDS-JOB-17.9) The runner shall log a failed read at Error once per device until the next successful one.

### Job queue in the UI
- **SDS-JOB-202** (FDS-JOB-18.1, 18.2, 18.3) `jobs/JobQueuePanel.tsx` shall show for each device a Fluent `Switch`, its text from `queueText`, and the confirm button, above the table when the chosen day is today.
- **SDS-JOB-203** (FDS-JOB-18.4) Hook `useJobQueues` shall load the queues with the page, on Refresh, and after each action, and poll them with `usePoll` while one is not Off.
- **SDS-JOB-204** (FDS-JOB-09.20, 18.4) `JobListPage` shall load the jobs of the chosen day again without the loading text when a `changedAt` differs from the last one, and use no timer of its own.
- **SDS-JOB-205** (FDS-JOB-18.5, 18.6) The Progress column shall show the run state text for Starting and Finished, and for Stopped when the text of SDS-JOB-178 is empty.

### Tests
- **SDS-JOB-95** (FDS-JOB-02.1, 02.2, 02.3, 05.1, 05.2, 05.3, 05.5) Integration tests in `tests/Scada.JobService.IntegrationTests/SystemTests/JobOperationTests.cs` [PROPOSED] on `PostgresFixture` shall create, read, list by day, and read again after a service restart.
- **SDS-JOB-96** (FDS-JOB-01.11, 01.12, 02.4, 02.5, 02.6, 02.7, 02.8, 02.9, 02.10, 03.4) Integration tests shall post a job for each rejection and for omitted optional items, and assert the 422 item names and the stored defaults.
- **SDS-JOB-97** (FDS-JOB-03.1, 03.2, 03.3, 03.4, 03.5) Integration tests shall change a job in each send state and assert the kept send state, the rejection that keeps the job, and 404.
- **SDS-JOB-98** (FDS-JOB-04.1, 04.2, 04.3) Integration tests shall delete a job in each send state and assert 404 on a second delete.
- **SDS-JOB-99** (FDS-JOB-06.1, 06.2, 06.3, 06.4, 06.5, 06.6, 06.7, 06.8, 06.9, 06.10) Integration tests in `SystemTests/JobSendTests.cs` [PROPOSED] on `MessagingFixture` shall send to a fake device and assert the request, with one call, all 14 inputs, and a repeat send.
- **SDS-JOB-100** (FDS-JOB-08.2, 08.3, 08.4, 08.5, 08.6, 08.8, 08.9, 08.10, 08.11) Integration tests shall let the fake device reply Good, Bad status, Rejected, and OutcomeUnknown, and assert the returned and stored send state, time, and reason.
- **SDS-JOB-101** (FDS-JOB-08.1, 08.7) An integration test shall let the fake device not reply and assert, after the real 10 s, `SendFailed` with "no reply in time".
- **SDS-JOB-102** (FDS-JOB-07.1, 07.2, 07.3, 07.4, 07.5, 07.6) Integration tests shall send for a device without `Euromap77`, without a Machine description, with two Interfaces, and for a missing job, and assert no call arrives.
- **SDS-JOB-103** (FDS-JOB-06.6) `FakeDeviceService` [PROPOSED] in `Rig/` shall declare the call queue of one device non-durable and exclusive on `MessagingFixture.ConnectAsync`, record each request, and reply as its test sets.
- **SDS-JOB-104** (FDS-JOB-06.6) A test in `tests/Scada.JobService.Tests/Messaging/MethodCallContractTests.cs` [PROPOSED] shall assert the queue name, the member names, and the enum numbers of `MethodCallContract` against the examples of ADR-0002 section 3.
- **SDS-JOB-105** (FDS-JOB-09.2, 09.4, 09.5, 09.6, 09.7, 09.8, 09.20, 09.10, 09.11) Vitest tests in `jobs/JobListPage.test.tsx` shall assert today as the first day, the day navigation, Refresh, no request without it, "No jobs", and "Loading…".
- **SDS-JOB-106** (FDS-JOB-09.3, 09.12, 09.13, 09.14, 09.15, 09.16, 09.17, 10.16) Vitest tests shall assert the columns, device name and id, the local time and zone header, the failure reason, and the 502 and 500 displays.
- **SDS-JOB-107** (FDS-JOB-10.1, 10.2, 10.3, 10.4, 10.5, 10.6, 10.7, 10.15) Vitest tests in `jobs/JobFormDialog.test.tsx` shall assert the new and edit forms, the device choice, the chosen day, the shown job, and the kept values on rejection.
- **SDS-JOB-108** (FDS-JOB-10.8, 10.9, 10.10, 10.11, 10.12, 10.13, 10.14) Vitest tests shall assert the delete confirmation, the removed row, and the send with "Sending…" and the returned send state.
- **SDS-JOB-109** (FDS-JOB-09.1) Vitest tests in `AppShell.test.tsx` shall assert the Jobs tab and its selection on the path `/`.
- **SDS-JOB-110** (FDS-JOB-10.4, 10.7) Vitest tests in `api/jobsApi.test.ts` shall assert method, URL, and body of each function of SDS-JOB-66.
- **SDS-JOB-157** (FDS-JOB-01.13, 05.7) Integration tests shall create jobs with unordered `plannedStart` and equal starts and assert the order of `GET /api/jobs` and the stored `plannedStart`.
- **SDS-JOB-158** (FDS-JOB-11.3, 11.4, 11.5, 11.6, 11.7, 11.8, 11.9, 11.10, 11.16) Integration tests in `SystemTests/JobSendDayTests.cs` [PROPOSED] shall send a day and assert the one call per device, method, object path, list order, and element values.
- **SDS-JOB-159** (FDS-JOB-11.11, 11.12, 11.13, 11.14, 11.15) Integration tests shall send a day with one failing device, a Bad reply, and the reply `UnknownMethod`, and assert the send state of each job and the other device's call.
- **SDS-JOB-160** (FDS-JOB-12.1, 12.2, 12.3, 12.7) Integration tests shall read recipes from the fake device and assert the call, the 200 body, and 502 for a rejection, no reply, and a failed check.
- **SDS-JOB-161** (FDS-JOB-09.18, 09.19) Vitest tests shall assert the Start column and the table in answer order.
- **SDS-JOB-162** (FDS-JOB-10.2, 11.1, 11.2, 11.17, 11.18) Vitest tests shall assert the time field, the Send day request, "Sending…", and the reload after it.
- **SDS-JOB-163** (FDS-JOB-12.4, 12.5, 12.6, 12.7, 12.8) Vitest tests shall assert the recipe options, free text, the picked name and description, and "Recipes not available".
- **SDS-JOB-122** (FDS-JOB-02.8, 05.6, 07.1, 07.2, 07.5) `FakeManagementService` [PROPOSED] in `Rig/` shall answer the paths of SDS-JOB-115 and 116 for the integration tests.
- **SDS-JOB-123** (FDS-JOB-02.8, 05.6) Integration tests shall assert `GET /api/devices`, a request for an unknown device, and the CORS header for an allowed origin.
- **SDS-JOB-180** (FDS-JOB-14.1, 14.2, 14.3, 14.8, 14.5, 14.6, 14.7) Integration tests in `JobListRequestTests.cs` shall use `FakeEventService` and assert the list call and send states for each case.
- **SDS-JOB-181** (FDS-JOB-13.1, 13.2, 13.3, 13.4, 13.5) Vitest tests shall assert the progress texts, their refresh, the failure text, and no TagService request without a Sent job.
- **SDS-JOB-206** (FDS-JOB-14.8, 15.1, 15.2, 15.3, 15.4, 15.5, 15.6, 16.1, 16.2, 16.3, 16.4, 16.5, 16.6, 16.7, 16.8, 16.9) Integration tests in `JobQueueTests.cs` shall run queues against `FakeTagService` and `FakeDeviceService` and assert the calls and states.
- **SDS-JOB-207** (FDS-JOB-17.1, 17.2, 17.3, 17.4, 17.5, 17.6, 17.7, 17.8, 17.9, 17.10, 17.11, 17.12) Integration tests shall assert for each end of a queue its reason, the run state, and that no further call follows.
- **SDS-JOB-208** (FDS-JOB-09.20, 18.1, 18.2, 18.3, 18.4, 18.5, 18.6) Vitest tests shall assert the switch, the texts, the confirm button, the refresh, and the run states in the Progress column.

## Notes
- **Test lines:** SDS-JOB-95 to 104 and 122 carry xUnit `Requirement` traits. SDS-JOB-105 to 110 are Vitest tests whose titles begin with the FDS ID, as in configuration-ui.sds.md.
- **Test projects [PROPOSED]:** `tests/Scada.JobService.IntegrationTests` and `tests/Scada.JobService.Tests`.
- **ManagementService:** it keeps no jobs table. The jobs migration is removed from it before the branch merges (never deployed), and the JobService has its own `InitialCreate`.
- **Shared UI code:** SDS-JOB-74, 76, 77, 78, 86, and 90 use `@scada/ui-shared` of production-ui.sds.md. `useApiLoad` gets `loading` there if it lacks it.

```csharp
// Messaging/MethodCallContract.cs [PROPOSED]
record MethodCallRequest(string InterfaceName, string? ObjectPath, string MethodName, IReadOnlyList<JsonNode?> Inputs, DateTime RequestTimestamp);
record MethodCallResponse(MethodCallResult Result, uint? StatusCode, MethodCallRejectReason? Reason, IReadOnlyList<JsonNode?>? Outputs);
// Messaging/JobCallClient.cs [PROPOSED]
Task<JobCallOutcome> CallAsync(Guid deviceId, MethodCallRequest request, CancellationToken cancellationToken);
// Devices/ManagementClient.cs [PROPOSED]
Task<DeviceDto?> GetDeviceAsync(Guid deviceId, CancellationToken ct);
Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken ct);
Task<JsonElement?> GetMachineDescriptionAsync(Guid deviceId, CancellationToken ct);
```

## Open questions
- **Q-01** @ivu — Is there a foreign key from `jobs` to devices? Default: no, the JobDb holds no devices, the device is checked on create and change (SDS-JOB-06, 17), and a send for a deleted device fails (SDS-JOB-37).
- **Q-02** [RAISE TO FDS] @ivu — What state does a send get if the broker is unreachable and nothing was published? Default: HTTP 500 and the send state stays as it was (SDS-JOB-53), fail fast.
- **Q-03** [RAISE TO FDS] @ivu — Does a job of a deleted or archived device get Send failed with the EUROMAP 77 reason when sent? Default: yes (SDS-JOB-37).
- **Q-04** @ivu — What are the limits and defaults of the job data? Default: parts as `long`, cavities as `int`, an empty job name counts as missing, a missing Continue at job end is false (SDS-JOB-11, 13, 20).
- **Q-05** @ivu — What does the UI do on `notFound` of an edit, delete, or send? Default: reload the table (SDS-JOB-94). The list is ordered by job name (SDS-JOB-23), and a bad `day` gives 422 (SDS-JOB-24).
- ~~**Q-06**~~ Resolved 2026-12-24: the shared package of production-ui.sds.md holds `useApiLoad`, `time.ts`, and `UnreachableBanner`.
- **Q-07** @ivu — Is the Duration input a JSON number in milliseconds, as the device-service tag read path publishes it (SDS-CMP-52)? Default: yes (SDS-JOB-43), to be confirmed against a real server.
- **Q-08** [RAISE TO FDS] @ivu — What does the JobService answer when the ManagementService cannot be reached? Default: HTTP 500 (SDS-JOB-118), as FDS Q-09.
- **Q-09** @ivu — The JobService keeps own copies of the request helpers of the ManagementService (SDS-JOB-112). Default: copy now, a shared library later.
- **Q-10** @ivu — Day and start time become UTC in the JobService host time zone (SDS-JOB-138), as FDS Q-10.
- **Q-11** @ivu — `planned_start` is a required `time` column with 00:00 for existing rows, JSON `HH:mm` (SDS-JOB-125 to 129). [PROPOSED]
- **Q-12** @ivu — `POST /api/jobs/send-day` answers 200 with no body and the UI reloads, and recipes answer 502 when unreadable (SDS-JOB-130, 131). [PROPOSED]
- ~~**Q-13** @ivu — Is a DateTime input an ISO 8601 UTC string? SDS-CMP-45 to 53 define no DateTime shape (SDS-JOB-138). To be confirmed against `ArgumentConverter`.~~ Confirmed 2026-12-24 in `ArgumentConverter` (ISO 8601 parsed as UTC, `0001-01-01T00:00:00Z` is the null DateTime).
- ~~**Q-14** @ivu — The null DateTime is written as "0001-01-01T00:00:00Z" (SDS-JOB-141). To be confirmed against `ArgumentConverter`.~~ Confirmed 2026-12-24 in `ArgumentConverter` (ISO 8601 parsed as UTC, `0001-01-01T00:00:00Z` is the null DateTime).
- **Q-15** [RAISE TO FDS] @ivu — What does `POST /api/jobs/send-day` answer for a missing or invalid `day`? Default: 422 as SDS-JOB-24.

## Changelog
- 0.1.0 2026-12-24 @ivu — Initial draft from jobs.fds.md 0.1.0, ADR-0002 amendments 13 and 16.
- 0.2.0 2026-12-24 @ivu — Moved to the JobService and the Production UI (ADR-0008).
- 0.3.0 2026-12-24 @ivu — Planned start, Send day, and Recipes from jobs.fds.md 0.3.0 (SDS-JOB-125 to 163).
- 0.3.1 2026-12-26 @ivu — Owner decision 2026-12-26: object paths and list method with their EUROMAP namespaces (new 168; 39, 135, 145 edited).
- 0.4.0 2026-12-26 @ivu — FDS 0.4.0: job list requests (169 to 175), job progress (176 to 179), tests (180, 181).
- 0.5.0 2026-12-27 @ivu — FDS 0.5.0: empty list answer (182 replaces 174), job queue (183 to 201), job queue in the UI (202 to 205, 204 replaces 73), tests (206 to 208).
