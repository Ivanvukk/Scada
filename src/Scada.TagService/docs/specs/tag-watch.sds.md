---
title: Tag watch
level: SDS
area: TWT
project: Scada.TagService
parents: [tag-watch.fds.md]
status: Draft
owner: "@ivu"
version: 0.2.0
last_updated: 2026-12-25
---

# Tag watch — Software Design

The FDS is built as a new ASP.NET Core minimal API `Scada.TagService` [PROPOSED] ([ADR-0008](../../../../docs/adr/0008-production-ui-and-job-service.md) decision 7) and a Tag watch view in `src/Scada.ProductionUi/src`.

## Design

### Hosting
- **SDS-TWT-01** (FDS-TWT-02.1, 02.2) [PROPOSED] Project `Scada.TagService` shall be a `Microsoft.NET.Sdk.Web` project on `net10.0` in `src/Scada.sln`, with a reference to `Scada.Messaging`.
- **SDS-TWT-02** (FDS-TWT-02.1, 02.2) [PROPOSED] `appsettings.Development.json` shall set one Kestrel endpoint, https://localhost:5104, configured as in SDS-CFG-02, with no HTTP endpoint.
- **SDS-TWT-03** (FDS-TWT-02.1, 02.2) [PROPOSED] `Program.cs` shall call `UseCors` with a policy that allows the origins of `Cors:AllowedOrigins` and any header and method, with http://localhost:5174 as development value.

### Current values
- **SDS-TWT-04** (FDS-TWT-01.1) [PROPOSED] `Program.cs` shall bind `RabbitMqOptions` of `Scada.Messaging` to the section `RabbitMq`, so the broker address comes from `RabbitMq:Uri`, as in the JobService.
- **SDS-TWT-05** (FDS-TWT-01.1) [PROPOSED] Hosted service `TagValueConsumer` shall connect with `BrokerConnection.CreateFactory` and `RabbitMQ.Client` 7.3.0.
- **SDS-TWT-06** (FDS-TWT-01.1) [PROPOSED] `TagValueConsumer` shall declare `scada.tag-values` as a durable topic exchange, as ADR-0002 states, so the start order of publisher and reader does not matter.
- **SDS-TWT-07** (FDS-TWT-01.1, 01.2) [PROPOSED] `TagValueConsumer` shall declare its own classic, exclusive, auto-delete, non-durable queue with a server-given name and bind it with routing key `tag.#`.
- **SDS-TWT-08** (FDS-TWT-01.1) [PROPOSED] `TagValueConsumer` shall consume with `autoAck: true` and deserialize each body into `TagValueMessage` with `JsonSerializerOptions.Web`.
- **SDS-TWT-09** (FDS-TWT-01.1) [PROPOSED] If a body cannot be deserialized, then `TagValueConsumer` shall log it at `Warning` and drop it.
- **SDS-TWT-10** (FDS-TWT-01.1, 01.2) [PROPOSED] Singleton `CurrentValueStore` shall hold in a `ConcurrentDictionary<Guid, TagValueMessage>` keyed by `tagId` the value, quality, and timestamp, with no other storage.
- **SDS-TWT-11** (FDS-TWT-01.1) [PROPOSED] `CurrentValueStore` shall overwrite the entry of a tag with each newly received message of that tag.
- **SDS-TWT-48** (FDS-TWT-07.1) [PROPOSED] `TagValueConsumer` shall run its connect and consume attempt in `BrokerConnection.RetryUntilSucceededAsync` (5000 ms, `LogError`, `TimeProvider.System`), as `ManagementService/Messaging/DiscoveryResultConsumer.cs` does.

### Configured tags
- **SDS-TWT-12** (FDS-TWT-02.1) [PROPOSED] `ManagementClient` shall be a typed `HttpClient` copy, registered with `AddHttpClient`, with its base address from `ManagementService:BaseUrl`, as in SDS-JOB-114.
- **SDS-TWT-13** (FDS-TWT-02.1) [PROPOSED] `ManagementClient` shall read `GET /api/tags` of SDS-CFG-39, which answers every tag without paging, and return `Id` and `Name` of each.
- **SDS-TWT-14** (FDS-TWT-02.1) [PROPOSED] If the ManagementService cannot be reached or answers another status than 200, then `ManagementClient` shall throw `HttpRequestException`, so the endpoint answers 500.

### HTTP endpoints
- **SDS-TWT-15** (FDS-TWT-02.1) [PROPOSED] `GET /api/tags` shall return 200 with `id` and `name` of each tag of `ManagementClient`, ordered by `name` with `StringComparer.Ordinal`.
- **SDS-TWT-16** (FDS-TWT-02.2) [PROPOSED] `GET /api/tag-values` with repeated `tagId` parameters shall return 200 with `tagId`, `value`, `quality`, and `timestamp` of each requested tag held in `CurrentValueStore`.
- **SDS-TWT-17** (FDS-TWT-02.2) [PROPOSED] If a `tagId` parameter is not a GUID, then `GET /api/tag-values` shall return 400 problem details, parsing the parameters as strings with `Guid.TryParse`.
- **SDS-TWT-18** (FDS-TWT-06.2) [PROPOSED] `Program.cs` shall register `AddProblemDetails` and call `UseExceptionHandler` before `UseCors`, so a 500 answer keeps its CORS headers and the browser can read it.

### UI configuration and API client
- **SDS-TWT-19** (FDS-TWT-02.1, 02.2) [PROPOSED] `public/config.json` shall set `tagServiceUrl` to `https://localhost:5104`, next to `jobServiceUrl`.
- **SDS-TWT-20** (FDS-TWT-02.1, 02.2) [PROPOSED] `config.ts` shall read `tagServiceUrl` in `loadConfig` and export `tagServiceRequest`, which calls `request` of `@scada/ui-shared` with that prefix.
- **SDS-TWT-21** (FDS-TWT-02.1, 02.2) [PROPOSED] Module `api/tagsApi.ts` shall export `getTags` and `getTagValues(tagIds)`, which call the endpoints of SDS-TWT-15 and 16 through `tagServiceRequest`.

### Watch list
- **SDS-TWT-22** (FDS-TWT-04.4, 04.5) [PROPOSED] `TagWatchView` shall keep the watch list as a JSON array of tag ids in the `localStorage` key `scada.tagWatch`, written on each change.
- **SDS-TWT-23** (FDS-TWT-04.5) [PROPOSED] `TagWatchView` shall initialize its watch list state from `scada.tagWatch`, or as empty when the key is absent.
- **SDS-TWT-24** (FDS-TWT-04.1, 04.7) [PROPOSED] `TagWatchView` shall load `getTags` with `useApiLoad` when it mounts and offer the answered tags by name in a Fluent `Combobox`.
- **SDS-TWT-25** (FDS-TWT-04.2, 04.6, 04.8) [PROPOSED] Selecting an option shall append its tag id only if the watch list does not hold it and holds fewer than 100 ids.
- **SDS-TWT-26** (FDS-TWT-04.3) [PROPOSED] Each row shall have a remove button that deletes its tag id from the watch list.
- **SDS-TWT-46** (FDS-TWT-04.8) [PROPOSED] If a selected tag id is not in a watch list of 100 ids, then `TagWatchView` shall show `texts.watchListFull` in a `MessageBar` until the list changes.
- **SDS-TWT-47** (FDS-TWT-04.9) [PROPOSED] The `freeform` `Combobox` shall offer only tags whose `name` passes `includes` with the typed text, which is cleared on each selection.

### Table
- **SDS-TWT-27** (FDS-TWT-03.1, 03.2) [PROPOSED] `TagWatchView` shall show a Fluent `DataGrid` with one row per watched tag in watch list order and columns tag name, current value, and time of last update.
- **SDS-TWT-28** (FDS-TWT-03.5) [PROPOSED] The name cell shall show `texts.tagNotFound` only if the `getTags` answer is ok and holds no such id, and stay empty without an ok answer.
- **SDS-TWT-29** (FDS-TWT-03.3) [PROPOSED] The value cell shall show `texts.badQuality` for a current value with `quality` 1 (Bad).
- **SDS-TWT-30** (FDS-TWT-03.4) [PROPOSED] The value cell shall show `texts.noValue` if the latest ok `getTagValues` answer for the tag's request holds no entry for it.
- **SDS-TWT-31** (FDS-TWT-03.4) [PROPOSED] The value and time cells of a tag shall stay empty until a `getTagValues` request that includes it has answered ok.
- **SDS-TWT-32** (FDS-TWT-03.7) [PROPOSED] The value cell shall show an object or array value with `JSON.stringify` without indentation, and any other value with `String`.
- **SDS-TWT-33** (FDS-TWT-03.6, 03.8) [PROPOSED] The time cell shall show the entry's `timestamp` with `formatLocalTime` of `@scada/ui-shared`, as the Jobs view does.
- **SDS-TWT-34** (FDS-TWT-03.9) [PROPOSED] `TagWatchView` shall show `texts.noWatchedTags` instead of the table while the watch list is empty.
- **SDS-TWT-35** (FDS-TWT-03.3, 03.4, 03.5, 03.9, 04.8) [PROPOSED] `texts.ts` shall hold "Bad quality", "No value", "Tag not found", "No watched tags", and "At most 100 watched tags" with the other Tag watch texts.

### Refresh and errors
- **SDS-TWT-36** (FDS-TWT-05.1) [PROPOSED] `TagWatchView` shall call `getTagValues` for the watched ids when it mounts or the list changes, and then every 1000 ms with `setInterval`.
- **SDS-TWT-37** (FDS-TWT-05.1) [PROPOSED] `TagWatchView` shall clear the interval with `clearInterval` on unmount and on a watch list change, and send no request while the list is empty.
- **SDS-TWT-38** (FDS-TWT-06.1, 06.2, 06.4) [PROPOSED] `TagWatchView` shall hold one failure state, set by each `unreachable` or `serverError` result of `getTags` or `getTagValues` and cleared by the next `ok` result.
- **SDS-TWT-39** (FDS-TWT-06.1, 06.3, 06.4) [PROPOSED] While the failure state is `unreachable`, `TagWatchView` shall show `UnreachableBanner` with `texts.tagServiceUnreachable` and hide the table, as `JobListPage.tsx` does.
- **SDS-TWT-45** (FDS-TWT-06.2, 06.4) [PROPOSED] While the failure state is `serverError`, `TagWatchView` shall show `texts.requestFailed` in an inline `UnreachableBanner` of `@scada/ui-shared`, not the toast of `useResultFeedback`.

### Tests
- **SDS-TWT-40** (FDS-TWT-01.1, 02.1, 02.2) [PROPOSED] Project `tests/Scada.TagService.IntegrationTests` shall run the TagService against a Testcontainers RabbitMQ, as `Scada.JobService.IntegrationTests` does.
- **SDS-TWT-41** (FDS-TWT-02.1) [PROPOSED] `FakeManagementService` in `Rig/` shall answer `GET /api/tags` for the integration tests.
- **SDS-TWT-42** (FDS-TWT-01.1, 01.2, 02.1, 02.2) [PROPOSED] Integration tests shall assert the current value after a published message, its loss after a restart, both endpoints, and the CORS header.
- **SDS-TWT-43** (FDS-TWT-03.1, 03.2, 03.3, 03.4, 03.5, 03.6, 03.7, 03.8, 03.9) [PROPOSED] Vitest tests in `TagWatchView.test.tsx` shall assert the columns, cell texts, local time, and empty list text.
- **SDS-TWT-44** (FDS-TWT-04.1, 04.2, 04.3, 04.4, 04.5, 04.6, 04.7, 05.1, 06.1, 06.2, 06.3) [PROPOSED] Vitest tests in `TagWatchView.test.tsx` shall assert the watch list actions and persistence, the 1 s refresh, and both error messages.
- **SDS-TWT-49** (FDS-TWT-04.8, 04.9, 06.4) [PROPOSED] Vitest tests in `TagWatchView.test.tsx` shall assert the refused 101st tag, the picker filter, and one message after repeated failed polls.
- **SDS-TWT-50** (FDS-TWT-07.1) [PROPOSED] An integration test shall start the TagService before its broker is reachable and assert that a value published afterwards is served.

## Open questions
- ~~**Q-01**~~ Decided 2026-12-25: default accepted (FDS-TWT-04.7).
- ~~**Q-02**~~ Decided 2026-12-25: default accepted (FDS-TWT-06.3).

## Changelog
- 0.2.0 2026-12-25 @ivu — For FDS 0.3.0: added SDS-TWT-45 to 50, edited 24, 25, 35, 38, 39, 44, struck Q-01, Q-02.
- 0.1.0 2026-12-25 @ivu — Initial draft from tag-watch.fds.md 0.2.0: SDS-TWT-01 to 44, Q-01, Q-02.
