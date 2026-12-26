---
title: Moulding machine faceplate
level: SDS
area: MLD
project: Scada.TagService
parents: [moulding.fds.md]
status: Draft
owner: "@ivu"
version: 0.2.1
last_updated: 2026-12-26
---

# Moulding machine faceplate — Software Design

The FDS is built as new endpoints of the `Scada.TagService` of [tag-watch.sds.md](tag-watch.sds.md) and as a Moulding view and faceplate under `src/Scada.ProductionUi/src/moulding` [PROPOSED].

## Design

### Device data
- **SDS-MLD-01** (FDS-MLD-02.1) `Tags/ManagementClient.cs` shall get a method [PROPOSED] that reads `GET /api/devices` and returns a `DeviceDto` copy [PROPOSED] with `Id`, `Name`, and `Settings`.
- **SDS-MLD-02** (FDS-MLD-02.2, 07.2, 07.3, 07.4, 07.5, 07.6) `ManagementClient` shall get `GetMachineDescriptionAsync` [PROPOSED], a copy of SDS-JOB-116 that returns the `content` of the Machine description, or null for the answer 404.
- **SDS-MLD-03** (FDS-MLD-02.1, 02.2, 09.2) If the ManagementService cannot be reached or answers an unexpected status, then these methods shall throw `HttpRequestException`, so the endpoint answers 500 as SDS-TWT-14.

### HTTP endpoints
- **SDS-MLD-04** (FDS-MLD-02.1) `DeviceEndpoints.MapDeviceEndpoints` [PROPOSED] in `Endpoints/DeviceEndpoints.cs` shall map `GET /api/devices` to return 200 with `[{ id, name }]`, ordered by `name` with `StringComparer.Ordinal`.
- **SDS-MLD-05** (FDS-MLD-02.1) `GET /api/devices` shall return only devices whose `Settings` is a JSON object with `interfaceProfile` equal to `Euromap77` ignoring case, as SDS-JOB-36 and 37.
- **SDS-MLD-06** (FDS-MLD-02.2, 03.2) `GET /api/devices/{deviceId:guid}/machine-description` [PROPOSED] shall return 200 with the content of SDS-MLD-02, or 404 when it is null.

### Field tags
- **SDS-MLD-07** (FDS-MLD-05.1, 05.8) The `TagDto` copy of the TagService shall also hold `DeviceId` and `Address` [PROPOSED] of the ManagementService tag.
- **SDS-MLD-08** (FDS-MLD-05.1, 05.8) `GET /api/tags` of SDS-TWT-15 shall also answer `deviceId` and `address` [PROPOSED] of each tag, keeping its order.
- **SDS-MLD-09** (FDS-MLD-05.1, 05.8, 05.9) `Faceplate` shall take as field tag the first tag of `getTags` whose `deviceId` is the faceplate's device and whose `address` equals the variable's `address` ordinally.

### Action call
- **SDS-MLD-10** (FDS-MLD-07.8) `Messaging/MethodCallContract.cs` [PROPOSED] in the TagService shall be its own copy of the contract and call queue name of SDS-JOB-46 and 47.
- **SDS-MLD-11** (FDS-MLD-07.8, 07.9) Singleton `ActionCallClient` [PROPOSED] in `Messaging/ActionCallClient.cs` shall copy the connection, reply queue, publishing, correlation, and disposal of SDS-JOB-48 to 50, 52, and 54.
- **SDS-MLD-12** (FDS-MLD-07.9, 08.4) `ActionCallClient` shall wait for the reply with `Task.WaitAsync` for 10 s on the injected `TimeProvider`, registered as `TimeProvider.System`, then return no reply.
- **SDS-MLD-13** (FDS-MLD-09.2) If the broker connection or the publish throws, then `ActionCallClient` shall not catch the exception, so the endpoint answers 500, as SDS-JOB-53.
- **SDS-MLD-14** (FDS-MLD-07.2, 07.3, 07.4, 07.5, 07.6) `POST /api/devices/{deviceId:guid}/actions/{action}` [PROPOSED] shall accept the actions `StartJob`, `InterruptJob`, `FinishJob`, `StopAtCycleEnd`, and `ResetJobCounters`, and answer 400 otherwise.
- **SDS-MLD-15** (FDS-MLD-03.3, 07.2, 07.3, 07.4, 07.5, 07.6) The action endpoint shall send a `MethodCallRequest` with `interfaces[0].name`, `objectPath` "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#Jobs/http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#ActiveJobValues", `methodName` equal to `{action}`, and empty `inputs`.
- **SDS-MLD-16** (FDS-MLD-08.3) If the Machine description holds no `interfaces[0].name`, then the action endpoint shall make no call and reject with the reason "No Machine description with an Interface".

### Action result
- **SDS-MLD-17** (FDS-MLD-08.1, 08.2, 08.3, 08.4) The action endpoint shall return 200 with `{ accepted, reason }` [PROPOSED] for every reply, missing reply, or rejection of SDS-MLD-16.
- **SDS-MLD-18** (FDS-MLD-08.1) When the reply is `ServerStatus` with `statusCode` 0, then the endpoint shall return `accepted` true and `reason` null.
- **SDS-MLD-19** (FDS-MLD-08.2) When the reply is `ServerStatus` with another `statusCode`, then the endpoint shall return `accepted` false with "Bad status 0x" and 8 hex digits, as SDS-JOB-56.
- **SDS-MLD-20** (FDS-MLD-08.3) When the reply is `Rejected`, then the endpoint shall return `accepted` false with "Rejected: " and the `MethodCallRejectReason` name, as SDS-JOB-57.
- **SDS-MLD-21** (FDS-MLD-08.4) When no reply arrives, then the endpoint shall return `accepted` false with the reason "no reply in time".
- **SDS-MLD-22** (FDS-MLD-08.2, 08.6) When the reply is `OutcomeUnknown`, then the endpoint shall return `accepted` false with the reason "Outcome unknown", as SDS-JOB-58.
- **SDS-MLD-23** (FDS-MLD-09.2) If a reply holds an undefined `result` or `reason`, then the endpoint shall throw `InvalidOperationException`, as SDS-JOB-62.

### UI API client and Moulding view
- **SDS-MLD-24** (FDS-MLD-02.1, 02.2, 07.2, 07.3, 07.4, 07.5, 07.6) Module `api/mouldingApi.ts` [PROPOSED] shall export `getE77Devices`, `getMachineDescription`, and `callAction`, which use `tagServiceRequest` of SDS-TWT-20.
- **SDS-MLD-25** (FDS-MLD-05.1, 05.8) `TagDto` in `api/tagsApi.ts` shall add `deviceId` and `address` [PROPOSED].
- **SDS-MLD-26** (FDS-MLD-01.1) `MouldingView` [PROPOSED] in `moulding/MouldingView.tsx` shall load `getE77Devices` with `useApiLoad` and list each device by name.
- **SDS-MLD-27** (FDS-MLD-01.2) Each device name in `MouldingView` shall be a link to `/moulding/{id}`.
- **SDS-MLD-28** (FDS-MLD-01.2, 01.3, 08.5) `routes.tsx` shall map `/moulding/:deviceId` to `Faceplate` [PROPOSED] in `moulding/Faceplate.tsx` inside the `AppShell` layout route, with `deviceId` as its `key`.

### Faceplate content
- **SDS-MLD-29** (FDS-MLD-06.2) `Faceplate` shall load `getMachineDescription` and `getTags` with `useApiLoad` once per mount.
- **SDS-MLD-30** (FDS-MLD-03.2, 03.4) If `getMachineDescription` answers `notFound` or holds no `interfaces[0]`, then `Faceplate` shall show `texts.noMachineDescription` and no buttons.
- **SDS-MLD-56** (FDS-MLD-01.4) `Faceplate` shall load `getE77Devices` with `useApiLoad` and show as its heading the `name` of the device whose `id` equals `deviceId`.
- **SDS-MLD-31** (FDS-MLD-03.3) `Faceplate` shall read identification and variables from `interfaces[0]` of the content only.
- **SDS-MLD-32** (FDS-MLD-03.1) `Faceplate` shall show each member of `identification` as a list row of member name and value, formatted as SDS-TWT-32.
- **SDS-MLD-33** (FDS-MLD-04.1, 04.2, 04.3) `Faceplate` shall show sections MachineStatus, ActiveJob, and ActiveJobValues from variables whose `component` is the Interface name.
- **SDS-MLD-34** (FDS-MLD-04.1, 04.2, 04.3) Each section shall take the variables whose `name` starts with "MachineStatus/", "Jobs/ActiveJob/", or "Jobs/ActiveJobValues/", and label each field with the remainder.

### Field values and refresh
- **SDS-MLD-35** (FDS-MLD-05.1, 05.7) Each field shall show only its label and the value of its field tag, without a timestamp.
- **SDS-MLD-36** (FDS-MLD-05.2) A field without a field tag shall show `texts.noTag`, only after `getTags` has answered ok, and stay empty before.
- **SDS-MLD-37** (FDS-MLD-05.3, 05.4, 05.5) A field with a field tag shall show its value by the rules of SDS-TWT-29 to 32.
- **SDS-MLD-38** (FDS-MLD-05.6) A Good value of a variable with `dataType` "DateTime" shall be shown with `formatLocalTime` of `@scada/ui-shared`.
- **SDS-MLD-39** (FDS-MLD-06.1) `Faceplate` shall poll `getTagValues` for the distinct field tag ids every 1000 ms, starting and clearing the interval as SDS-TWT-36 and 37.

### Buttons
- **SDS-MLD-40** (FDS-MLD-07.1) `Faceplate` shall show Fluent `Button`s labelled Start job, Interrupt job, Finish job, Stop at cycle end, and Reset job counters, from `texts.ts`.
- **SDS-MLD-41** (FDS-MLD-07.2, 07.3, 07.4, 07.5, 07.6, 07.7) A button click shall call `callAction` with the matching action of SDS-MLD-14 at once, without a dialog.
- **SDS-MLD-42** (FDS-MLD-07.10) `Faceplate` shall disable a button from its click until its `callAction` result is shown.
- **SDS-MLD-43** (FDS-MLD-08.1, 08.2, 08.3, 08.4) `Faceplate` shall show an ok `callAction` answer in a `MessageBar` with intent `success` for accepted, else `error`.
- **SDS-MLD-57** (FDS-MLD-08.7) That `MessageBar` shall take its text from `texts.ts` functions of the clicked button's label and `reason`, such as "Start job accepted" or "Start job failed: Outcome unknown".
- **SDS-MLD-44** (FDS-MLD-08.5) `Faceplate` shall hold the action result in component state, cleared on the next button click and lost on unmount.

### TagService failures
- **SDS-MLD-45** (FDS-MLD-09.1, 09.2) `MouldingView` shall show an `unreachable` or `serverError` result of `getE77Devices` in `UnreachableBanner` with the texts of SDS-TWT-39 and 45.
- **SDS-MLD-46** (FDS-MLD-09.1, 09.2, 09.3) `Faceplate` shall hold one poll failure state for `getTagValues`, set and cleared as SDS-TWT-38.
- **SDS-MLD-47** (FDS-MLD-09.1, 09.2, 09.3) `Faceplate` shall show one `UnreachableBanner` for a failed `getE77Devices`, `getMachineDescription`, or `getTags` load, otherwise for the poll failure state.
- **SDS-MLD-48** (FDS-MLD-08.5, 09.1, 09.2, 09.3) An `unreachable` or `serverError` result of `callAction` shall be the action result, shown with the same texts only while no banner of SDS-MLD-47 shows.

### Tests
- **SDS-MLD-49** (FDS-MLD-02.1, 02.2) Integration tests in `tests/Scada.TagService.IntegrationTests` shall extend `FakeManagementService` with devices and Machine descriptions, and assert both endpoints and the tag fields.
- **SDS-MLD-50** (FDS-MLD-07.2, 07.3, 07.4, 07.5, 07.6, 07.8, 07.9) `FakeDeviceService` [PROPOSED] in `Rig/`, copied from the JobService tests, shall let integration tests assert each action's request and the 10 s wait.
- **SDS-MLD-51** (FDS-MLD-03.3, 08.1, 08.2, 08.3, 08.4, 08.6) Integration tests shall assert the first Interface name in the request and the `{ accepted, reason }` of each reply case.
- **SDS-MLD-52** (FDS-MLD-01.1, 01.2, 01.3, 09.1, 09.2) Vitest tests in `MouldingView.test.tsx` shall assert the device list, navigation to each faceplate, and both failure messages.
- **SDS-MLD-53** (FDS-MLD-01.4, 03.1, 03.2, 03.3, 03.4, 04.1, 04.2, 04.3, 06.2) Vitest tests in `Faceplate.test.tsx` shall assert the title, identification, both "No Machine description" cases, the first Interface, the sections, and the single loads.
- **SDS-MLD-54** (FDS-MLD-05.1, 05.2, 05.3, 05.4, 05.5, 05.6, 05.7, 05.8, 05.9, 06.1) Vitest tests in `Faceplate.test.tsx` shall assert field tag choice, every field text, local time, and the 1 s refresh.
- **SDS-MLD-55** (FDS-MLD-07.1, 07.7, 07.10, 08.5, 08.6, 08.7, 09.1, 09.2, 09.3) Vitest tests in `Faceplate.test.tsx` shall assert the buttons, their disabled state, result texts naming the action, result lifetime, and one failure message.

## Open questions
- ~~**Q-01**~~ Decided 2026-12-25: default accepted (FDS-MLD-08.6).
- ~~**Q-02**~~ Decided 2026-12-25: default accepted (FDS-MLD-03.4).
- **Q-03** [RAISE TO FDS] @ivu — Does a TagService failure answering an action click also name the action (FDS-MLD-08.7)? Default: no, only the FDS-MLD-09 text (SDS-MLD-48).

## Changelog
- 0.2.1 2026-12-26 @ivu — Owner decision 2026-12-26: object path with its EUROMAP namespaces (15 edited).
- 0.2.0 2026-12-25 @ivu — Per moulding.fds.md 0.3.0: new SDS-MLD-56, 57; edited 09, 22, 30, 43, 47, 51, 53, 54, 55; Q-01, Q-02 decided; new Q-03.
- 0.1.0 2026-12-25 @ivu — Initial draft from moulding.fds.md 0.2.0: SDS-MLD-01 to 55, Q-01, Q-02.
