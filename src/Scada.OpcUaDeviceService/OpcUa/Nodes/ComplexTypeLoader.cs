using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.ComplexTypes;
using Scada.OpcUaDeviceService.Diagnostics;

namespace Scada.OpcUaDeviceService.OpcUa.Nodes;

/// <summary>
/// Loads the custom data types of a session and logs the structure types it could not load.
/// </summary>
// SDS-OPC-367 — ComplexTypeLoader holds custom type loading
internal static class ComplexTypeLoader
{
    /// <summary>
    /// Loads the custom data types of a session.
    /// </summary>
    /// <param name="session">Session that was just opened.</param>
    /// <param name="telemetry">Telemetry context of the SDK.</param>
    /// <param name="logger">Logger of the connection.</param>
    /// <param name="deviceName">Name of the device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-321, SDS-OPC-322, SDS-CMP-44 — Custom types of each session loaded
    internal static async Task LoadComplexTypesAsync(ManagedSession session, ITelemetryContext telemetry, ILogger logger, string deviceName,
        CancellationToken cancellationToken)
    {
        using var typeSystem = new ComplexTypeSystemFactory(telemetry).Create(session);
        if (await typeSystem.LoadAsync(onlyEnumTypes: false, throwOnError: false, cancellationToken))
        {
            return;
        }

        // SDS-OPC-141, SDS-OPC-329 — Finding the unloaded types never fails the attempt
        try
        {
            var structureTypes = await ServerStructureTypesAsync(session, cancellationToken);
            ReportUnloadedStructureTypes(structureTypes, id => session.Factory.TryGetEncodeableType(id, out _), logger, deviceName);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Finding the structure data types that device {DeviceName} could not load failed", deviceName);
        }
    }

    /// <summary>
    /// Returns the concrete structure data types the server defines outside namespace 0, from the session's type tree.
    /// </summary>
    /// <param name="session">Session whose type tree the type loading filled.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Data type id and browse name of each concrete server-defined structure type.</returns>
    // SDS-OPC-329 — Server structure types to check after a partial load
    private static async Task<List<(ExpandedNodeId Id, string Name)>> ServerStructureTypesAsync(ManagedSession session, CancellationToken cancellationToken)
    {
        var found = new List<(ExpandedNodeId Id, string Name)>();
        if (session.NodeCache.TypeTree is not { } typeTree)
        {
            return found;
        }

        var visited = new HashSet<NodeId>();
        var pending = new Queue<NodeId>();
        pending.Enqueue(DataTypeIds.Structure);
        while (pending.TryDequeue(out var typeId))
        {
            var subTypes = await typeTree.FindSubTypesAsync(typeId, cancellationToken);
            for (var i = 0; i < subTypes.Count; i++)
            {
                var subType = subTypes[i];
                if (!visited.Add(subType))
                {
                    continue;
                }

                pending.Enqueue(subType);
                if (subType.NamespaceIndex != 0
                    && await session.NodeCache.FindAsync(subType, cancellationToken) is DataTypeNode { IsAbstract: false } node)
                {
                    found.Add((subType, node.BrowseName.Name ?? subType.ToString()));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Logs one Error per structure data type that the type loading left without a decodable type.
    /// </summary>
    /// <param name="structureTypes">Concrete server-defined structure types.</param>
    /// <param name="isLoaded">Whether the session can decode a data type.</param>
    /// <param name="logger">Logger of the connection.</param>
    /// <param name="deviceName">Name of the device.</param>
    // SDS-OPC-329 — Error per unloadable structure data type
    internal static void ReportUnloadedStructureTypes(IEnumerable<(ExpandedNodeId Id, string Name)> structureTypes, Func<ExpandedNodeId, bool> isLoaded,
        ILogger logger, string deviceName)
    {
        foreach (var (id, name) in structureTypes)
        {
            if (!isLoaded(id))
            {
                OpcUaLog.StructureTypeLoadFailed(logger, deviceName, name);
            }
        }
    }
}
