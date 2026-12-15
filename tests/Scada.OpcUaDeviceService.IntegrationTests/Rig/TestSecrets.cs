using System.Security.Cryptography;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// Generates test passwords at runtime, so no secret is ever stored in the repository.
/// </summary>
internal static class TestSecrets
{
    /// <summary>Returns a new random password of 32 hex characters.</summary>
    public static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}
