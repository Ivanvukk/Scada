using Opc.Ua;
using Opc.Ua.Server;

namespace ImmSim.OpcUaServer.Server;

/// <summary>OPC UA server that hosts the EUROMAP 77 machine.</summary>
internal sealed class ImmSimServer : StandardServer, IAsyncNodeManagerFactory
{
    private ImmSimNodeManager? _nodeManager;

    public ImmSimServer(ITelemetryContext telemetry) : base(telemetry) => AddNodeManager(this);

    /// <summary>The node manager of the machine. Available after the server has started.</summary>
    public ImmSimNodeManager NodeManager => _nodeManager ?? throw new InvalidOperationException("The server has not started.");

    /// <inheritdoc/>
    public ArrayOf<string> NamespacesUris => ImmSimNodeManager.NamespacesInOrder;

    /// <inheritdoc/>
    public ValueTask<IAsyncNodeManager> CreateAsync(IServerInternal server, ApplicationConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        _nodeManager = new ImmSimNodeManager(server, configuration);
        return new ValueTask<IAsyncNodeManager>(_nodeManager);
    }
}
