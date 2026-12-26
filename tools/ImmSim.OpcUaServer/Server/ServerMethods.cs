using ImmSim.OpcUaServer.Configuration;
using Microsoft.Extensions.Logging;
using Opc.Ua;

namespace ImmSim.OpcUaServer.Server;

/// <summary>Handles in the server the job list, as long as it is marked MissingOnPlc.</summary>
internal static class ServerMethods
{
    private const string JobList = "Jobs/SendCyclicJobList";

    /// <summary>Sets the handler. Without the mark, the method goes to the PLC instead.</summary>
    public static void Register(ImmSimNodeManager nodes, ILogger logger)
    {
        if (NodeMappingConfig.Methods.Single(m => m.BrowsePath == JobList).MissingOnPlc)
        {
            // The standard has no node that shows the list, so the server only logs it
            nodes.SetServerMethodHandler(JobList, inputs => logger.LogWarning("Job list with {Count} jobs received and not stored",
                inputs["JobList"].TryGetValue(out ArrayOf<ExtensionObject> jobs) ? jobs.Count : 0));
        }
    }
}
