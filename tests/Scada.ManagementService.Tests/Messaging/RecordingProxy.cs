using System.Reflection;

namespace Scada.ManagementService.Tests.Messaging;

/// <summary>
/// A fake for a broker interface (<c>IChannel</c>, <c>IConnection</c>) that records every call and returns defaults.
/// </summary>
public class RecordingProxy : DispatchProxy
{
    private readonly List<(string Name, object?[] Args)> _calls = [];

    /// <summary>Name of the method that fails, with <see cref="Failure"/>.</summary>
    public string? FailingMethod { get; set; }

    /// <summary>The exception that <see cref="FailingMethod"/> returns as a faulted task.</summary>
    public Exception Failure { get; set; } = new InvalidOperationException("Fake broker call failed");

    /// <summary>The calls made so far.</summary>
    public IReadOnlyList<(string Name, object?[] Args)> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>Creates a recording fake for <typeparamref name="T"/>.</summary>
    public static (T Fake, RecordingProxy Recorder) Create<T>() where T : class
    {
        var fake = Create<T, RecordingProxy>();
        return (fake, (RecordingProxy)(object)fake);
    }

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        lock (_calls)
        {
            _calls.Add((targetMethod.Name, args ?? []));
        }

        var fails = targetMethod.Name == FailingMethod;
        var returnType = targetMethod.ReturnType;
        if (returnType == typeof(ValueTask))
        {
            return fails ? ValueTask.FromException(Failure) : ValueTask.CompletedTask;
        }

        if (returnType == typeof(Task))
        {
            return fails ? Task.FromException(Failure) : Task.CompletedTask;
        }

        if (fails)
        {
            throw Failure;
        }

        return returnType.IsValueType && returnType != typeof(void) ? Activator.CreateInstance(returnType) : null;
    }
}
