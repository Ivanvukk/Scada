using System.Collections.Concurrent;
using System.Reflection;
using Opc.Ua;
using Opc.Ua.Client;
using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Session boundary fake for method calls: an address space with the Interface IMM_1 under the DeviceSet, its object Jobs,
/// and the methods IMM_1/Reset and IMM_1/Jobs/StartJob. Call answers come from <see cref="OnCall"/>.
/// </summary>
internal sealed class FakeMethodSession : IMethodServiceSetClientMethods
{
    public const string ServerNamespace = "urn:test:imm";

    public FakeMethodSession()
    {
        NamespaceUris.GetIndexOrAppend(DiIds.DiNamespace);
        NamespaceUris.GetIndexOrAppend(ServerNamespace);
        var deviceSet = ExpandedNodeId.ToNodeId(DiIds.DeviceSet, NamespaceUris);
        Views.ChildrenOf[deviceSet] = [FakeViewServices.Child("IMM_1", 2, Interface)];
        Views.ChildrenOf[Interface] = [FakeViewServices.Child("Jobs", 2, Jobs), FakeViewServices.Child("Reset", 2, Reset)];
        Views.ChildrenOf[Jobs] = [FakeViewServices.Child("StartJob", 2, StartJob)];
        Views.ChildrenOf[StartJob] = [FakeViewServices.Child(BrowseNames.InputArguments, 0, StartJobInputArguments)];
        Views.ChildrenOf[Reset] = [];
        TypeTree.AddSubtype(DataTypeIds.BaseDataType, NodeId.Null);
        TypeTree.AddSubtype(DataTypeIds.Enumeration, DataTypeIds.BaseDataType);
        TypeTree.AddSubtype(DataTypeIds.Structure, DataTypeIds.BaseDataType);
        ComplexTypeFixtures.Register(Factory, TypeTree);
        Session = InterfaceProxy.Create<ISession>(OnSessionCall);
    }

    public static NodeId Interface { get; } = NodeId.Parse("ns=2;s=IMM_1");

    public static NodeId Jobs { get; } = NodeId.Parse("ns=2;s=IMM_1.Jobs");

    public static NodeId Reset { get; } = NodeId.Parse("ns=2;s=IMM_1.Reset");

    public static NodeId StartJob { get; } = NodeId.Parse("ns=2;s=IMM_1.Jobs.StartJob");

    public static NodeId StartJobInputArguments { get; } = NodeId.Parse("ns=2;s=IMM_1.Jobs.StartJob.InputArguments");

    public NamespaceTable NamespaceUris { get; } = new();

    public FakeViewServices Views { get; } = new();

    public FakeAttributeServices Attributes { get; } = new();

    /// <summary>Encodeable types of the session, with the structure types of <see cref="ComplexTypeFixtures"/>.</summary>
    public IEncodeableFactory Factory { get; } = ((EncodeableFactory)ServiceMessageContext.CreateEmpty(DefaultTelemetry.Create(_ => { })).Factory).Fork();

    /// <summary>Type tree of the session, with the data types of <see cref="ComplexTypeFixtures"/>.</summary>
    public TypeTable TypeTree { get; } = new(new NamespaceTable());

    /// <summary>Input argument converter over <see cref="Factory"/> and <see cref="TypeTree"/>.</summary>
    public Scada.OpcUaDeviceService.Calling.ArgumentConverter Converter => new(Factory, TypeTree, NamespaceUris);

    /// <summary>The fake as an <see cref="ISession"/>, for the connection fake.</summary>
    public ISession Session { get; }

    /// <summary>Every Call service request, in call order.</summary>
    public ConcurrentQueue<CallMethodRequest[]> Calls { get; } = new();

    /// <summary>Answers one method call. Null answers Good without outputs.</summary>
    public Func<CallMethodRequest, CallMethodResult>? OnCall { get; set; }

    /// <summary>Delays the answer of each Call service request until the returned task completes. Null answers at once.</summary>
    public Func<Task>? BeforeAnswer { get; set; }

    /// <summary>Sets the InputArguments property of StartJob.</summary>
    public void SetStartJobArguments(params Argument[] arguments)
        => Attributes.Values[StartJobInputArguments] = new DataValue(
            Variant.From((ArrayOf<ExtensionObject>)arguments.Select(a => new ExtensionObject(a, false)).ToArray()));

    public async ValueTask<CallResponse> CallAsync(RequestHeader? requestHeader, ArrayOf<CallMethodRequest> methodsToCall, CancellationToken ct)
    {
        var requests = methodsToCall.Span.ToArray();
        Calls.Enqueue(requests);
        if (BeforeAnswer is { } beforeAnswer)
        {
            await beforeAnswer();
        }

        var results = requests.Select(r => OnCall?.Invoke(r) ?? new CallMethodResult { StatusCode = StatusCodes.Good }).ToArray();
        return new CallResponse { Results = results };
    }

    private object? OnSessionCall(MethodInfo method, object?[] args)
    {
        switch (method.Name)
        {
            case "get_NamespaceUris":
                return NamespaceUris;
            case "get_Factory":
                return Factory;
            case "get_TypeTree":
                return TypeTree;
        }

        object? target = method.DeclaringType switch
        {
            { } type when type.IsInstanceOfType(Views) => Views,
            { } type when type.IsInstanceOfType(Attributes) => Attributes,
            { } type when type.IsInstanceOfType(this) => this,
            _ => throw new NotSupportedException(method.Name)
        };

        try
        {
            return method.Invoke(target, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(ex.InnerException);
            throw;
        }
    }
}
