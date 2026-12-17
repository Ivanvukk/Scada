using System.Collections.Concurrent;
using System.Reflection;
using System.Threading.Channels;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Broker connection fake for the write request consumer: queue declares fail or succeed as the test sets them up,
/// and the test raises the connection's recovery and shutdown events.
/// </summary>
internal sealed class FakeBrokerConnection
{
    private readonly Channel<string> _calls = Channel.CreateUnbounded<string>();
    private AsyncEventHandler<AsyncEventArgs>? _recoverySucceeded;
    private AsyncEventHandler<ShutdownEventArgs>? _shutdown;
    private int _declares;
    private int _consumes;

    public FakeBrokerConnection()
    {
        Connection = InterfaceProxy.Create<IConnection>(OnConnectionCall);
    }

    /// <summary>The connection handed to the consumer.</summary>
    public IConnection Connection { get; }

    /// <summary>Whether the connection reports itself open.</summary>
    public bool IsOpen { get; set; } = true;

    /// <summary>Number of connections the consumer opened.</summary>
    public int Connects { get; private set; }

    /// <summary>Outcomes of the next queue declares: an exception fails one declare. Declares beyond the list succeed.</summary>
    public ConcurrentQueue<Exception> DeclareFailures { get; } = new();

    public int Declares => Volatile.Read(ref _declares);

    public int Consumes => Volatile.Read(ref _consumes);

    /// <summary>Opens the connection, as the consumer's connect delegate.</summary>
    public Task<IConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        Connects++;
        return Task.FromResult(Connection);
    }

    /// <summary>The broker's RESOURCE_LOCKED (405) reply to a declare of an exclusive queue held by another connection.</summary>
    public static OperationInterruptedException ResourceLocked()
        => new(new ShutdownEventArgs(ShutdownInitiator.Peer, Constants.ResourceLocked, "RESOURCE_LOCKED - cannot obtain exclusive access to locked queue"));

    /// <summary>Waits for the next call named <paramref name="name"/>: <c>declare</c> or <c>consume</c>.</summary>
    public async Task NextAsync(string name)
    {
        while (await _calls.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)) != name)
        {
        }
    }

    public Task RaiseRecoverySucceededAsync() => _recoverySucceeded!.Invoke(Connection, AsyncEventArgs.Empty);

    public Task RaiseShutdownAsync()
        => _shutdown!.Invoke(Connection, new ShutdownEventArgs(ShutdownInitiator.Library, Constants.ConnectionForced, "connection lost"));

    private object? OnConnectionCall(MethodInfo method, object?[] args)
    {
        switch (method.Name)
        {
            case "get_IsOpen":
                return IsOpen;
            case "add_RecoverySucceededAsync":
                _recoverySucceeded += (AsyncEventHandler<AsyncEventArgs>)args[0]!;
                return null;
            case "add_ConnectionShutdownAsync":
                _shutdown += (AsyncEventHandler<ShutdownEventArgs>)args[0]!;
                return null;
            case nameof(IConnection.CreateChannelAsync):
                return Task.FromResult(new FakeChannel(this).Channel);
            default:
                return null;
        }
    }

    private sealed class FakeChannel
    {
        private readonly FakeBrokerConnection _connection;
        private bool _open = true;

        public FakeChannel(FakeBrokerConnection connection)
        {
            _connection = connection;
            Channel = InterfaceProxy.Create<IChannel>(OnChannelCall);
        }

        public IChannel Channel { get; }

        private object? OnChannelCall(MethodInfo method, object?[] args)
        {
            switch (method.Name)
            {
                case "get_IsOpen":
                    return _open;
                case nameof(IChannel.QueueDeclareAsync):
                    Interlocked.Increment(ref _connection._declares);
                    if (_connection.DeclareFailures.TryDequeue(out var failure))
                    {
                        // The broker closes the channel on a channel error such as 405.
                        _open = false;
                        _connection._calls.Writer.TryWrite("declare");
                        return Task.FromException<QueueDeclareOk>(failure);
                    }

                    _connection._calls.Writer.TryWrite("declare");
                    return Task.FromResult(new QueueDeclareOk((string)args[0]!, 0, 0));
                case nameof(IChannel.BasicConsumeAsync):
                    Interlocked.Increment(ref _connection._consumes);
                    _connection._calls.Writer.TryWrite("consume");
                    return Task.FromResult("consumer-tag");
                case nameof(IChannel.CloseAsync):
                    _open = false;
                    return null;
                default:
                    return null;
            }
        }
    }
}

/// <summary>
/// Implements an interface by passing every call to a handler. A <c>null</c> result becomes the default of the return type,
/// a completed task for a task type.
/// </summary>
#pragma warning disable CA1852 // DispatchProxy needs an unsealed type.
internal class InterfaceProxy : DispatchProxy
#pragma warning restore CA1852
{
    private Func<MethodInfo, object?[], object?> _handler = (_, _) => null;

    public static T Create<T>(Func<MethodInfo, object?[], object?> handler) where T : class
    {
        var proxy = Create<T, InterfaceProxy>();
        ((InterfaceProxy)(object)proxy)._handler = handler;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        => _handler(targetMethod!, args ?? []) ?? DefaultOf(targetMethod!.ReturnType);

    private static object? DefaultOf(Type type)
    {
        if (type == typeof(void))
        {
            return null;
        }

        if (type == typeof(Task))
        {
            return Task.CompletedTask;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var result = type.GetGenericArguments()[0];
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result)
                .Invoke(null, [result.IsValueType ? Activator.CreateInstance(result) : null]);
        }

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }
}
