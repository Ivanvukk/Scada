using Scada.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Euromap;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// The companion profile of each interface profile.
/// </summary>
internal static class CompanionProfiles
{
    /// <summary>
    /// Returns the companion profile of an interface profile.
    /// </summary>
    /// <param name="profile">Interface profile other than <see cref="InterfaceProfile.None"/>.</param>
    /// <returns>The companion profile.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> has no companion profile.</exception>
    // SDS-CMP-04, SDS-EMAP-140 — Companion profile of each interface profile
    internal static CompanionProfile For(InterfaceProfile profile) => profile switch
    {
        InterfaceProfile.Euromap77 => Euromap77Profile.Instance,
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "The interface profile has no companion profile.")
    };
}
