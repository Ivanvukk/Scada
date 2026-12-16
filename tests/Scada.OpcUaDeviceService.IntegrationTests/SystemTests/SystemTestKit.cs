using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Steps and checks shared by the System tests.
/// </summary>
internal static class SystemTestKit
{
    /// <summary>Reconnect period of the standard device settings.</summary>
    public static readonly TimeSpan ReconnectPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>Returns tags on OPC PLC's fast nodes <c>FastUInt1</c> … <c>FastUInt{count}</c>, which change every 1 s.</summary>
    public static TestTag[] FastTags(OpcUaTestClient client, int count, string prefix = "Fast")
    {
        var tags = new TestTag[count];
        for (var i = 0; i < count; i++)
        {
            var node = $"FastUInt{i + 1}";
            tags[i] = new TestTag($"{prefix}{i + 1}", client.TestAddress(node), DataType.Double);
        }

        return tags;
    }

    /// <summary>Waits until every tag of <paramref name="tags"/> has published a Good value.</summary>
    public static Task WaitForValuesAsync(BrokerConsumer consumer, IEnumerable<TestTag> tags)
    {
        var ids = tags.Select(t => t.Id).ToArray();
        return Eventually.HoldsAsync(() => ids.All(id => consumer.Values.Any(v => v.TagId == id && v.Quality == Quality.Good)),
            Eventually.DefaultDeadline, "every tag publishes a Good value");
    }

    /// <summary>Waits until the broker shows <paramref name="state"/> for the device, from message <paramref name="skip"/> on.</summary>
    public static Task WaitForStateAsync(BrokerConsumer consumer, DeviceState state, TimeSpan? deadline = null, int skip = 0)
        => Eventually.HoldsAsync(() => consumer.States.Skip(skip).Any(s => s.State == state), deadline ?? Eventually.DefaultDeadline,
            () => $"a device state message reports {state}; got [{string.Join(", ", consumer.StateChangesSince(skip))}]");

    /// <summary>Waits until OPC PLC lists the session of the device, and returns its diagnostics.</summary>
    public static async Task<Opc.Ua.SessionDiagnosticsDataType> WaitForSessionAsync(OpcUaTestClient client, TestDeviceConfiguration device)
    {
        Opc.Ua.SessionDiagnosticsDataType? session = null;
        await Eventually.HoldsAsync(async ct => (session = await client.SessionNamedAsync($"Scada.{device.DeviceName}", ct)) is not null,
            Eventually.DefaultDeadline, $"OPC PLC lists a session named Scada.{device.DeviceName}");
        return session!;
    }

    /// <summary>Whether OPC PLC lists a session of the device.</summary>
    public static async Task<bool> HasSessionAsync(OpcUaTestClient client, TestDeviceConfiguration device, CancellationToken cancellationToken)
        => await client.CountSessionsNamedAsync($"Scada.{device.DeviceName}", cancellationToken) > 0;

    /// <summary>Whether any captured log text (message, properties, exception) contains <paramref name="secret"/>.</summary>
    public static bool LogContains(ServiceUnderTest service, string secret)
    {
        foreach (var entry in service.Logs.Entries)
        {
            if (entry.Message.Contains(secret, StringComparison.Ordinal)
                || entry.Exception?.ToString().Contains(secret, StringComparison.Ordinal) == true
                || entry.Properties.Values.Any(v => v?.ToString()?.Contains(secret, StringComparison.Ordinal) == true))
            {
                return true;
            }
        }

        return false;
    }
}
