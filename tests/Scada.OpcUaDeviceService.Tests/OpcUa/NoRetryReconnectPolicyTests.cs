using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class NoRetryReconnectPolicyTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    [Trait("Requirement", "FDS-OPC-06.4")]
    [Trait("Requirement", "FDS-OPC-06.5")]
    [Trait("Requirement", "SDS-OPC-309")]
    public void Every_next_delay_is_null_so_the_SDK_never_retries(int attempt)
    {
        var policy = NoRetryReconnectPolicy.Instance;

        Assert.Null(policy.GetNextDelay(attempt));
        Assert.True(policy.TryGetNextDelay(attempt, StatusCodes.BadServerTooBusy, TimeSpan.FromSeconds(1), out var delay));
        Assert.Null(delay);
    }
}
