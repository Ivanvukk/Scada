using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Configuration;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// Second OPC UA client in the test process. It connects to OPC PLC directly (not through the proxy),
/// sets node values, reads values back, and reads the server diagnostics.
/// </summary>
internal sealed class OpcUaTestClient : IAsyncDisposable
{
    /// <summary>Namespace URI under which OPC PLC creates the nodes of the nodes file.</summary>
    public const string TestNamespaceUri = "http://microsoft.com/Opc/OpcPlc/";

    private readonly ManagedSession _session;
    private readonly TempDirectory _pki;
    private readonly ITelemetryContext _telemetry;

    private OpcUaTestClient(ManagedSession session, TempDirectory pki, ITelemetryContext telemetry, ushort testNamespaceIndex)
    {
        _session = session;
        _pki = pki;
        _telemetry = telemetry;
        TestNamespaceIndex = testNamespaceIndex;
    }

    /// <summary>Namespace index of the test address space, resolved at connect.</summary>
    public ushort TestNamespaceIndex { get; }

    /// <summary>Connects anonymously with security mode None, or with a user name when <paramref name="userName"/> is set.</summary>
    /// <param name="endpointUrl">Direct endpoint URL of OPC PLC.</param>
    /// <param name="userName">Optional user name, for example OPC PLC's admin user to read the diagnostics of other sessions.</param>
    /// <param name="password">Password of <paramref name="userName"/>.</param>
    /// <param name="cancellationToken">Cancels the connect.</param>
    /// <param name="sdkLogs">Optional capture of the SDK log of the test client.</param>
    public static async Task<OpcUaTestClient> ConnectAsync(string endpointUrl, string? userName = null, string? password = null,
        CancellationToken cancellationToken = default, LogCapture? sdkLogs = null)
    {
        var telemetry = DefaultTelemetry.Create(logging =>
        {
            if (sdkLogs is not null)
            {
                logging.AddProvider(sdkLogs).SetMinimumLevel(LogLevel.Debug);
            }
        });
        var pki = new TempDirectory();
        try
        {
            var application = new ApplicationInstance(telemetry)
            {
                ApplicationName = "Scada.IntegrationTestClient",
                ApplicationType = ApplicationType.Client
            };
            // The test client trusts OPC PLC without checks: trust is not under test on this side.
            var configuration = await application
                .Build($"urn:{Utils.GetHostName()}:Scada.IntegrationTestClient", "urn:scada:IntegrationTestClient")
                .AsClient()
                .AddSecurityConfiguration(ClientCertificates(pki.Path), pki.Path)
                .SetAutoAcceptUntrustedCertificates(true)
                .CreateAsync(cancellationToken);
            await application.CheckApplicationInstanceCertificatesAsync(silent: true, lifeTimeInMonths: 1, cancellationToken);

            // SignAndEncrypt: a user name password is never sent in clear text, and the SDK server shows
            // the diagnostics of other sessions only to an admin user on an encrypted channel.
            var builder = new ManagedSessionBuilder(configuration, telemetry)
                .UseEndpoint(endpointUrl, MessageSecurityMode.SignAndEncrypt, null!)
                .WithSessionName("Scada.IntegrationTestClient")
                .WithSessionTimeout(TimeSpan.FromSeconds(60));
            if (userName is not null)
            {
                builder = builder.WithUserIdentity(new UserIdentity(userName, System.Text.Encoding.UTF8.GetBytes(password ?? string.Empty)));
            }

            var session = await builder.ConnectAsync(cancellationToken);
            var index = session.NamespaceUris.GetIndex(TestNamespaceUri);
            if (index < 0)
            {
                throw new InvalidOperationException($"OPC PLC has no namespace {TestNamespaceUri}.");
            }

            return new OpcUaTestClient(session, pki, telemetry, (ushort)index);
        }
        catch
        {
            pki.Dispose();
            throw;
        }
    }

    private static CertificateIdentifier[] ClientCertificates(string pkiRoot) =>
    [
        new CertificateIdentifier
        {
            StoreType = CertificateStoreType.Directory,
            StorePath = Path.Combine(pkiRoot, "own"),
            SubjectName = "CN=Scada.IntegrationTestClient",
            CertificateType = ObjectTypeIds.RsaSha256ApplicationCertificateType
        }
    ];

    /// <summary>Returns the NodeId of a node of the nodes file, for example <c>Scalar.Double</c>.</summary>
    public NodeId TestNode(string name) => new(name, TestNamespaceIndex);

    /// <summary>Returns the tag address of a node of the nodes file, as the service expects it.</summary>
    public string TestAddress(string name) => TestNode(name).ToString();

    /// <summary>
    /// Finds the first node named <paramref name="browseName"/> at most <paramref name="depth"/> levels below the Objects folder,
    /// for nodes OPC PLC creates itself, such as Boiler #1's <c>BoilerStatus</c>. Returns null when there is none.
    /// </summary>
    public async Task<NodeId?> FindNodeAsync(string browseName, int depth = 3, CancellationToken cancellationToken = default)
    {
        var level = new List<NodeId> { ObjectIds.ObjectsFolder };
        for (var i = 0; i < depth && level.Count > 0; i++)
        {
            var next = new List<NodeId>();
            foreach (var parent in level)
            {
                var (_, _, references) = await _session.BrowseAsync(null, null, parent, 0, BrowseDirection.Forward,
                    ReferenceTypeIds.HierarchicalReferences, true, 0, cancellationToken);
                foreach (var reference in references)
                {
                    var node = ExpandedNodeId.ToNodeId(reference.NodeId, _session.NamespaceUris);
                    if (reference.BrowseName.Name == browseName)
                    {
                        return node;
                    }

                    next.Add(node);
                }
            }

            level = next;
        }

        return null;
    }

    /// <summary>Writes the value of a node. Fails the test when the server rejects the write.</summary>
    public async Task WriteAsync(NodeId nodeId, Variant value, CancellationToken cancellationToken = default)
    {
        var status = await TryWriteAsync(nodeId, new DataValue(value), cancellationToken);
        Assert.True(StatusCode.IsGood(status), $"Write to {nodeId} returned {status}.");
    }

    /// <summary>
    /// Subscribes to one node with sampling interval 0 and queue size 100, so every value the server takes is seen, in order.
    /// </summary>
    public NodeValueRecorder Subscribe(NodeId nodeId)
    {
        var recorder = new NodeValueRecorder();
        var subscription = _session.AddSubscription(recorder, options => options with
        {
            PublishingInterval = TimeSpan.FromMilliseconds(50),
            PublishingEnabled = true
        });
        Assert.True(subscription.TryAddMonitoredItem("watched", nodeId, options => options with
        {
            AttributeId = Attributes.Value,
            SamplingInterval = TimeSpan.Zero,
            QueueSize = 100,
            DiscardOldest = false
        }, out _), $"Monitoring {nodeId}");
        return recorder;
    }

    /// <summary>Writes several nodes in one Write call. Fails the test when the server rejects one of them.</summary>
    public async Task WriteManyAsync(IReadOnlyList<(NodeId Node, DataValue Value)> writes, CancellationToken cancellationToken = default)
    {
        var requests = writes.Select(w => new WriteValue { NodeId = w.Node, AttributeId = Attributes.Value, Value = w.Value }).ToArray();
        var response = await _session.WriteAsync(null!, requests, cancellationToken);
        for (var i = 0; i < requests.Length; i++)
        {
            Assert.True(StatusCode.IsGood(response.Results[i]), $"Write to {requests[i].NodeId} returned {response.Results[i]}.");
        }
    }

    /// <summary>Writes a full data value (value, status code, timestamps) and returns the server's result.</summary>
    public async Task<StatusCode> TryWriteAsync(NodeId nodeId, DataValue value, CancellationToken cancellationToken = default)
    {
        var request = new WriteValue { NodeId = nodeId, AttributeId = Attributes.Value, Value = value };
        var response = await _session.WriteAsync(null!, new[] { request }, cancellationToken);
        return response.Results[0];
    }

    /// <summary>Reads the value attribute of a node.</summary>
    public Task<DataValue> ReadAsync(NodeId nodeId, CancellationToken cancellationToken = default)
        => _session.ReadValueAsync(nodeId, cancellationToken);

    /// <summary>Reads <c>ServerDiagnosticsSummary.CurrentSessionCount</c>.</summary>
    public async Task<uint> CurrentSessionCountAsync(CancellationToken cancellationToken = default)
    {
        var value = await ReadAsync(VariableIds.Server_ServerDiagnostics_ServerDiagnosticsSummary_CurrentSessionCount, cancellationToken);
        return value.WrappedValue.GetUInt32(0);
    }

    /// <summary>Reads <c>SessionDiagnosticsArray</c>. Empty when the server does not expose it to this client.</summary>
    public Task<IReadOnlyList<SessionDiagnosticsDataType>> SessionDiagnosticsAsync(CancellationToken cancellationToken = default)
        => ReadStructuresAsync<SessionDiagnosticsDataType>(
            VariableIds.Server_ServerDiagnostics_SessionsDiagnosticsSummary_SessionDiagnosticsArray, cancellationToken);

    /// <summary>Reads <c>SessionSecurityDiagnosticsArray</c>. Empty when the server does not expose it to this client.</summary>
    public Task<IReadOnlyList<SessionSecurityDiagnosticsDataType>> SessionSecurityDiagnosticsAsync(CancellationToken cancellationToken = default)
        => ReadStructuresAsync<SessionSecurityDiagnosticsDataType>(
            VariableIds.Server_ServerDiagnostics_SessionsDiagnosticsSummary_SessionSecurityDiagnosticsArray, cancellationToken);

    /// <summary>Reads <c>SubscriptionDiagnosticsArray</c>. Empty when the server does not expose it to this client.</summary>
    public Task<IReadOnlyList<SubscriptionDiagnosticsDataType>> SubscriptionDiagnosticsAsync(CancellationToken cancellationToken = default)
        => ReadStructuresAsync<SubscriptionDiagnosticsDataType>(
            VariableIds.Server_ServerDiagnostics_SubscriptionDiagnosticsArray, cancellationToken);

    /// <summary>Returns the diagnostics of the session named <paramref name="sessionName"/>, or null when there is none.</summary>
    public async Task<SessionDiagnosticsDataType?> SessionNamedAsync(string sessionName, CancellationToken cancellationToken = default)
    {
        foreach (var session in await SessionDiagnosticsAsync(cancellationToken))
        {
            if (session.SessionName == sessionName)
            {
                return session;
            }
        }

        return null;
    }

    /// <summary>Returns the number of sessions named <paramref name="sessionName"/>.</summary>
    public async Task<int> CountSessionsNamedAsync(string sessionName, CancellationToken cancellationToken = default)
    {
        var count = 0;
        foreach (var session in await SessionDiagnosticsAsync(cancellationToken))
        {
            if (session.SessionName == sessionName)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Returns the subscriptions of the session <paramref name="sessionId"/>.</summary>
    public async Task<IReadOnlyList<SubscriptionDiagnosticsDataType>> SubscriptionsOfAsync(NodeId sessionId, CancellationToken cancellationToken = default)
    {
        var result = new List<SubscriptionDiagnosticsDataType>();
        foreach (var subscription in await SubscriptionDiagnosticsAsync(cancellationToken))
        {
            if (subscription.SessionId == sessionId)
            {
                result.Add(subscription);
            }
        }

        return result;
    }

    /// <summary>Writes a full data value (value, status code, timestamps). Fails the test when the server rejects the write.</summary>
    public async Task WriteAsync(NodeId nodeId, DataValue value, CancellationToken cancellationToken = default)
    {
        var status = await TryWriteAsync(nodeId, value, cancellationToken);
        Assert.True(StatusCode.IsGood(status), $"Write to {nodeId} returned {status}.");
    }

    private async Task<IReadOnlyList<T>> ReadStructuresAsync<T>(NodeId nodeId, CancellationToken cancellationToken)
        where T : class, IEncodeable
    {
        DataValue value;
        try
        {
            value = await ReadAsync(nodeId, cancellationToken);
        }
        catch (ServiceResultException ex) when (ex.StatusCode == StatusCodes.BadUserAccessDenied)
        {
            return [];
        }

        var result = new List<T>();
        var items = value.WrappedValue.GetExtensionObjectArray(default);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].TryGetValue(out T? item, _session.MessageContext) && item is not null)
            {
                result.Add(item);
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _session.CloseAsync(CancellationToken.None);
        }
        catch (ServiceResultException)
        {
            // The server may already be gone.
        }

        await _session.DisposeAsync();
        (_telemetry as IDisposable)?.Dispose();
        _pki.Dispose();
    }
}

/// <summary>
/// Records every value notification of a test client subscription, in arrival order.
/// </summary>
internal sealed class NodeValueRecorder : ISubscriptionNotificationHandler
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<Variant> _values = new();

    /// <summary>Every value seen so far.</summary>
    public IReadOnlyList<Variant> Values => _values.ToArray();

    /// <inheritdoc />
    public ValueTask OnDataChangeNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<DataValueChange> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
    {
        foreach (var change in notification.Span)
        {
            _values.Enqueue(change.Value.WrappedValue);
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask OnEventDataNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<EventNotification> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask OnKeepAliveNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime, PublishState publishStateMask)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask OnSubscriptionStateChangedAsync(ISubscription subscription, Opc.Ua.Client.Subscriptions.SubscriptionState newState,
        PublishState publishStateMask, CancellationToken ct)
        => ValueTask.CompletedTask;
}
