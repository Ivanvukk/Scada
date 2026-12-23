using System.Diagnostics;

namespace Scada.AlarmService.IntegrationTests.Rig;

/// <summary>
/// Polls a condition until it holds or a deadline passes. Tests wait with this helper, never with a bare delay.
/// </summary>
internal static class Eventually
{
    /// <summary>Default deadline where the FDS states no limit.</summary>
    public static readonly TimeSpan DefaultDeadline = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>Waits until the asynchronous <paramref name="condition"/> is true, and fails the test when the deadline passes first.</summary>
    /// <param name="condition">Condition to poll.</param>
    /// <param name="because">Builds the failure message.</param>
    public static async Task HoldsAsync(Func<Task<bool>> condition, Func<string> because)
    {
        var watch = Stopwatch.StartNew();
        while (!await condition())
        {
            if (watch.Elapsed >= DefaultDeadline)
            {
                Assert.Fail($"Not true within {DefaultDeadline.TotalSeconds} s: {because()}");
            }

            await Task.Delay(PollInterval);
        }
    }
}
