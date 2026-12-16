using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Client;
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

    /// <summary>Writes the value of a node. Fails the test when the server rejects the write.</summary>
    public async Task WriteAsync(NodeId nodeId, Variant value, CancellationToken cancellationToken = default)
    {
        var status = await TryWriteAsync(nodeId, new DataValue(value), cancellationToken);
        Assert.True(StatusCode.IsGood(status), $"Write to {nodeId} returned {status}.");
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
