using Opc.Ua;

namespace ImmSim.OpcUaServer.Configuration;

/// <summary>Binds one PLC symbol to one variable of the machine.</summary>
/// <param name="PlcSymbol">Instance path of the PLC symbol.</param>
/// <param name="PlcType">.NET type that matches the PLC type (ULINT = ulong, UDINT = uint, DINT = int, LREAL = double, BOOL = bool,
/// STRING = string, ARRAY of one STRING = string[]).</param>
/// <param name="BrowsePath">Path of BrowseNames below the machine object, separated by '/'.</param>
/// <param name="Writable">True when OPC UA clients may write the variable to the PLC.</param>
internal sealed record NodeMapping(string PlcSymbol, Type PlcType, string BrowsePath, bool Writable = false);

/// <summary>Binds one method of a PLC function block to one method of the machine.</summary>
/// <param name="PlcInstance">Instance path of the function block.</param>
/// <param name="PlcMethod">Name of the method, which needs the attribute TcRpcEnable.</param>
/// <param name="BrowsePath">Path of BrowseNames below the machine object, separated by '/'.</param>
/// <param name="MissingOnPlc">True when the PLC program does not have the method yet, so its name is a proposal. The server does not call it.
/// Remove the mark when the PLC has it.</param>
internal sealed record MethodMapping(string PlcInstance, string PlcMethod, string BrowsePath, bool MissingOnPlc = false);

/// <summary>An object created below one of the empty containers of IMM_MES_InterfaceType.</summary>
/// <param name="ContainerPath">Path of the container.</param>
/// <param name="Name">Name of the new object.</param>
/// <param name="GeneralTypesId">Numeric NodeId of its type in the GeneralTypes namespace.</param>
internal sealed record ContainerItem(string ContainerPath, string Name, uint GeneralTypesId);

/// <summary>The one place that lists what the machine contains and how it is bound to the PLC.</summary>
internal static class NodeMappingConfig
{
    /// <summary>BrowseName of the machine object.</summary>
    public const string MachineName = "IMM_ImmSimulation_0000001";

    private const string Information = "MachineInformation/";
    private const string Status = "MachineStatus/";
    private const string User = "MachineStatus/Users/User_1/";
    private const string Job = "Jobs/ActiveJob/";
    private const string Prepared = "Jobs/JobInPreparation/";
    private const string Values = "Jobs/ActiveJobValues/";
    private const string MachineConfiguration = "MachineConfiguration/";
    private const string MesConfiguration = "MachineMESConfiguration/";
    private const string MesStatus = "MachineMESStatus/";
    private const string Production = MesStatus + "ProductionControl/";
    private const string MesMessage = MesStatus + "MESMessage/";
    private const string Standstill = MesStatus + "StandstillMessage/";
    private const string MesGateway = "MAIN.fbMesGateway";

    /// <summary>PLC symbol to OPC UA variable bindings.</summary>
    public static readonly NodeMapping[] Mappings =
    [
        new("GVL_Imm.ActiveJobValues.JobCycleCounter", typeof(ulong), Values + "JobCycleCounter"),
        new("GVL_Imm.ActiveJobValues.LastCycleTime", typeof(double), Values + "LastCycleTime"),
        new("GVL_Imm.ActiveJobValues.JobPartsCounter", typeof(ulong), Values + "JobPartsCounter"),
        new("GVL_Imm.ActiveJobValues.JobGoodPartsCounter", typeof(ulong), Values + "JobGoodPartsCounter"),
        new("GVL_Imm.ActiveJobValues.JobBadPartsCounter", typeof(ulong), Values + "JobBadPartsCounter"),
        new("GVL_Imm.ActiveJobValues.JobTestSamplesCounter", typeof(ulong), Values + "JobTestSamplesCounter"),
        // JobStatusEnumeration, for example 6 JOB_IN_PRODUCTION, 7 INTERRUPTED, 8 FINISHED
        new("GVL_Imm.ActiveJobValues.JobStatus", typeof(int), Values + "JobStatus"),
        new("GVL_Imm.ActiveJobValues.CurrentLotName", typeof(string), Values + "CurrentLotName"),

        new("GVL_Imm.ActiveJob.JobName", typeof(string), Job + "JobName"),
        new("GVL_Imm.ActiveJob.ProductName", typeof(string[]), Job + "ProductName"),
        new("GVL_Imm.ActiveJob.Material", typeof(string[]), Job + "Material"),
        new("GVL_Imm.ActiveJob.NominalParts", typeof(ulong), Job + "NominalParts"),
        new("GVL_Imm.ActiveJob.MouldId", typeof(string), Job + "MouldId"),
        new("GVL_Imm.ActiveJob.NumCavities", typeof(uint), Job + "NumCavities"),
        new("GVL_Imm.ActiveJob.JobDescription", typeof(string), Job + "JobDescription"),
        new("GVL_Imm.ActiveJob.CustomerName", typeof(string), Job + "CustomerName"),
        new("GVL_Imm.ActiveJob.ProductionDatasetName", typeof(string), Job + "ProductionDatasetName"),
        new("GVL_Imm.ActiveJob.ProductionDatasetDescription", typeof(string), Job + "ProductionDatasetDescription"),
        new("GVL_Imm.ActiveJob.ProductDescription", typeof(string[]), Job + "ProductDescription"),
        new("GVL_Imm.ActiveJob.ContinueAtJobEnd", typeof(bool), Job + "ContinueAtJobEnd"),

        // MachineModeEnumeration: 0 OTHER, 1 AUTOMATIC, 2 SEMI_AUTOMATIC, 3 MANUAL, 4 SETUP, 5 SLEEP
        new("GVL_Imm.MachineMode", typeof(int), Status + "MachineMode"),
        new("GVL_Imm.MachineIsPresent", typeof(bool), Status + "IsPresent"),
        new("GVL_Imm.UsersNodeVersion", typeof(string), Status + "Users/NodeVersion"),

        new("GVL_Imm.User_1.Id", typeof(string), User + "Id"),
        new("GVL_Imm.User_1.Name", typeof(string), User + "Name"),
        new("GVL_Imm.User_1.IsPresent", typeof(bool), User + "IsPresent"),

        new("GVL_Imm.MachineInformation.DeviceClass", typeof(string), Information + "DeviceClass"),
        new("GVL_Imm.MachineInformation.SerialNumber", typeof(string), Information + "SerialNumber"),
        new("GVL_Imm.MachineInformation.ControllerName", typeof(string), Information + "ControllerName"),

        // Job that the MES has prepared
        new("GVL_Imm.JobInPreparation.JobName", typeof(string), Prepared + "JobName"),
        new("GVL_Imm.JobInPreparation.JobDescription", typeof(string), Prepared + "JobDescription"),
        new("GVL_Imm.JobInPreparation.CustomerName", typeof(string), Prepared + "CustomerName"),
        new("GVL_Imm.JobInPreparation.ProductionDatasetName", typeof(string), Prepared + "ProductionDatasetName"),
        new("GVL_Imm.JobInPreparation.ProductionDatasetDescription", typeof(string), Prepared + "ProductionDatasetDescription"),
        new("GVL_Imm.JobInPreparation.Material", typeof(string[]), Prepared + "Material"),
        new("GVL_Imm.JobInPreparation.ProductName", typeof(string[]), Prepared + "ProductName"),
        new("GVL_Imm.JobInPreparation.ProductDescription", typeof(string[]), Prepared + "ProductDescription"),
        new("GVL_Imm.JobInPreparation.ContinueAtJobEnd", typeof(bool), Prepared + "ContinueAtJobEnd"),
        new("GVL_Imm.JobInPreparation.NominalParts", typeof(ulong), Prepared + "NominalParts"),
        new("GVL_Imm.JobInPreparation.NominalBoxParts", typeof(ulong), Prepared + "NominalBoxParts"),
        new("GVL_Imm.JobInPreparation.ExpectedCycleTime", typeof(double), Prepared + "ExpectedCycleTime"),
        new("GVL_Imm.JobInPreparation.MouldId", typeof(string), Prepared + "MouldId"),
        new("GVL_Imm.JobInPreparation.NumCavities", typeof(uint), Prepared + "NumCavities"),

        // Message from the MES for the operator
        new("GVL_Imm.MesMessage.Id", typeof(string), MesMessage + "Id"),
        new("GVL_Imm.MesMessage.Message", typeof(string), MesMessage + "Message"),
        new("GVL_Imm.MesMessage.Severity", typeof(ushort), MesMessage + "Severity"),

        new("GVL_Imm.ProductionControl.AutomaticRunEnabled", typeof(bool), Production + "AutomaticRunEnabled"),
        new("GVL_Imm.ProductionControl.ProductionReleasedByMES", typeof(bool), Production + "ProductionReleasedByMES", Writable: true),
        // ProductionStatusEnumeration: 0 OTHER, 1 NO_PRODUCTION, 2 START_UP, 3 READY_FOR_PRODUCTION, 4 PRODUCTION, 5 DRY_RUN
        new("GVL_Imm.ProductionControl.ProductionStatus", typeof(int), Production + "ProductionStatus"),
        new("GVL_Imm.StandstillReasonId", typeof(string), MesStatus + "StandstillReasonId"),
        new("GVL_Imm.StandstillMessage.Id", typeof(string), Standstill + "Id"),
        new("GVL_Imm.StandstillMessage.Message", typeof(string), Standstill + "Message"),
        new("GVL_Imm.StandstillMessage.Classification", typeof(int), Standstill + "Classification"),
        new("GVL_Imm.StandstillMessage.Severity", typeof(ushort), Standstill + "Severity")
    ];

    /// <summary>PLC method to OPC UA method bindings.</summary>
    public static readonly MethodMapping[] Methods =
    [
        new(MesGateway, "StartJob", Values + "StartJob"),
        new(MesGateway, "InterruptJob", Values + "InterruptJob"),
        new(MesGateway, "FinishJob", Values + "FinishJob"),
        new(MesGateway, "StopAtCycleEnd", Values + "StopAtCycleEnd"),
        new(MesGateway, "ResetJobCounters", Values + "ResetJobCounters"),
        new(MesGateway, "SetCyclicJobData", Job + "SetCyclicJobData"),

        new(MesGateway, "SetPreparedJobData", Prepared + "SetCyclicJobData"),
        new(MesGateway, "SetMesMessage", MesStatus + "SetMESMessage"),
        new(MesGateway, "ClearMesMessage", MesStatus + "ClearMESMessage"),
        new(MesGateway, "EnableAutomaticRun", Production + "EnableAutomaticRun"),
        new(MesGateway, "DisableAutomaticRun", Production + "DisableAutomaticRun"),

        // Missing on the PLC. AdsVariableBridge cannot pass their structures to the PLC yet.
        // The server accepts the job list itself, see ServerMethods. SetMachineTime returns an error.
        new(MesGateway, "SendCyclicJobList", "Jobs/SendCyclicJobList", MissingOnPlc: true),
        new(MesGateway, "SetMachineTime", MachineConfiguration + "SetMachineTime", MissingOnPlc: true)
    ];

    /// <summary>Optional nodes of the NodeSet to create. Mandatory nodes are always created.</summary>
    public static readonly HashSet<string> OptionalNodes =
    [
        "Jobs",
        Job + "MouldId",
        Job + "NumCavities",
        "Jobs/SendCyclicJobList",
        "Jobs/JobInPreparation",
        Prepared + "NominalBoxParts",
        Prepared + "ExpectedCycleTime",
        Prepared + "MouldId",
        Prepared + "NumCavities"
    ];

    /// <summary>Objects created in the containers, parents first.</summary>
    public static readonly ContainerItem[] ContainerItems =
    [
        new("MachineStatus/Users", "User_1", 1045) // UserType
    ];

    /// <summary>Fixed values of nodes the PLC does not supply.</summary>
    public static readonly Dictionary<string, Variant> StaticValues = new()
    {
        [Information + "Manufacturer"] = new LocalizedText("ImmSimulation"),
        [Information + "Model"] = new LocalizedText("PoC"),
        // Empty: no logbook events are sent
        [Information + "SupportedLogbookEvents"] = Variant.From(Array.Empty<int>()),
        [MachineConfiguration + "UserMachineName"] = "ImmSimulation",
        [MachineConfiguration + "LocationName"] = "TwinCAT VM",
        [MachineConfiguration + "TimeZoneOffset"] = LocalTimeZone(),
        // Empty: the simulation has no standstill reasons to select from
        [MesConfiguration + "StandstillReasons"] = Variant.From(Array.Empty<ExtensionObject>()),
        [MesConfiguration + "StandstillReasonsLockedByMES"] = false,
        ["InjectionUnits/NodeVersion"] = "1",
        ["PowerUnits/NodeVersion"] = "1",
        ["Moulds/NodeVersion"] = "1"
    };

    /// <summary>Time zone of this computer at the start of the server. TwinCAT runs on the same one.</summary>
    private static Variant LocalTimeZone()
    {
        var now = DateTimeOffset.Now;
        return new Variant(new ExtensionObject(new TimeZoneDataType
        {
            Offset = (short)now.Offset.TotalMinutes,
            DaylightSavingInOffset = TimeZoneInfo.Local.IsDaylightSavingTime(now)
        }));
    }
}
