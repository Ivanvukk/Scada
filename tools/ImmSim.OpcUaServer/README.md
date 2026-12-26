# ImmSim.OpcUaServer

EUROMAP 77 (OPC 40077) OPC UA server for the TwinCAT 3 injection moulding machine simulation.
It replaces TF6100: PLC variables arrive over ADS, and cycle events arrive from the TwinCAT EventLogger.

Proof of concept only. It accepts every client certificate, anonymous users, and unencrypted sessions,
and clients can call PLC methods. Keep it on a test network.

## Run without TwinCAT

```bash
dotnet run -- --simulate-event
```

This sends a sample `ImmSimCycleParametersEventType` event every 5 s. It also works on Linux.

## Run on the TwinCAT VM

1. Publish on the development machine and copy the `publish` folder to the VM. The VM needs no .NET installation.
2. On the VM, stop TF6100, because it uses port 4840 too.
3. Allow inbound TCP port 4840 in the Windows firewall.
4. Start the server in a terminal. It logs to that window. Ctrl+C stops it.

```bash
dotnet publish -c Release -r win-x64 --self-contained -o publish
```

```bat
ImmSim.OpcUaServer.exe --endpoint opc.tcp://<VM name>:4840
```

It connects to the TwinCAT on the same machine, and sends the PLC message with the ImmSim event class and ID 1 as an OPC UA event.
Other EventLogger messages are logged with their class, ID, and JSON, and not sent. Use `--event-class` and `--event-id` for another message.
All options are at the top of `Configuration/ServerOptions.cs`.

## Adapt to the PLC

- **Variables and methods:** `Configuration/NodeMappingConfig.cs` lists every PLC symbol, its type, and its node, and every PLC method. Strings are `STRING(80)`, string arrays are `ARRAY[0..0] OF STRING(80)`.
- **Missing on the PLC:** the server does not call methods with `MissingOnPlc: true`. See below.
- **Event fields:** `NodeSets/ImmSim.NodeSet2.xml` defines the ImmSim event type. New properties there need no code.
- **Namespace:** the URI `urn:immsimulation:imm` stands in `ImmSim.NodeSet2.xml` and in `ImmSimNamespace` of `Server/ImmSimNodeManager.cs`.

## Missing on the PLC

Two methods are marked `MissingOnPlc: true`, because the bridge cannot pass their structures to the PLC yet:

- `SendCyclicJobList`: the server accepts the list and only logs the number of jobs.
- `SetMachineTime`: returns `BadNotImplemented`.

`StartJob` in the PLC does not use the prepared job.

## Cycle event JSON

The JSON attribute of the PLC message has the TF6100 layout:

```json
{"baseEventData": {"eventType": "nsu=urn:immsimulation:imm;i=1100", "sourceNode": "nsu=urn:immsimulation:imm;i=1000",
                   "severity": 100, "message": "Cycle finished"},
 "customEventData": {"JobName": {"uaType": 12, "value": "JOB-0001"}}}
```

`customEventData` holds the event properties by their case-sensitive names. The server takes the data types from the NodeSets and ignores `uaType`.
An event with a missing mandatory property, an unknown name, or a wrong type is logged and not sent.

- **Mandatory, OPC 40083:** `CurrentLotName`, `CycleQuality`, `CycleTime`, `JobBadPartsCounter`, `JobCycleCounter`, `JobGoodPartsCounter`, `JobName`, `JobPartsCounter`, `JobStatus`, `JobTestSamplesCounter`
- **Optional, ImmSim, not sent by the PLC today:** `InjectionTime` (ms), `PeakPressure` (bar), `Cushion` (mm)
- **Optional, OPC 40083:** `AverageCycleTime`, `BoxBadPartsCounter`, `BoxCycleCounter`, `BoxGoodPartsCounter`, `BoxId`, `BoxPartsCounter`, `BoxTestSamplesCounter`, `CavityCycleQuality` (array), `MachineCycleCounter`, `PartId` (array)

Times are in ms and enumerations are numbers. `Program.cs` holds a complete sample.

## Value status

- **Good:** from the PLC, or a fixed value from `NodeMappingConfig.cs`.
  The time zone is read once, when the server starts.
- **UncertainInitialValue:** the node exists because the standard requires it, but nothing supplies it yet.
- **BadNoCommunication:** the PLC is not connected.
- **BadConfigurationError:** the PLC has no such symbol.

## Writable variable

Clients can write `MachineMESStatus/ProductionControl/ProductionReleasedByMES`. The value goes to the PLC.

## Methods

These methods call `MAIN.fbMesGateway` in the PLC. The PLC methods need the attribute `TcRpcEnable`.

- `Jobs/ActiveJobValues`: `StartJob`, `InterruptJob`, `FinishJob`, `StopAtCycleEnd`, `ResetJobCounters`
- `Jobs/ActiveJob`: `SetCyclicJobData`
- `Jobs/JobInPreparation`: `SetCyclicJobData`, which calls `SetPreparedJobData` in the PLC
- `MachineMESStatus`: `SetMESMessage`, `ClearMESMessage`
- `MachineMESStatus/ProductionControl`: `EnableAutomaticRun`, `DisableAutomaticRun`

The client gets `Good` when the PLC ran the method. The return value of the PLC method is only logged.
Both `SetCyclicJobData` methods take strings of up to 80 characters, and arrays of exactly one string.
