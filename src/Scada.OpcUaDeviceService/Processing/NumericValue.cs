using System.Globalization;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Recognizes the CLR numeric types and reads them as <see cref="double"/>.
/// </summary>
// SDS-OPC-365 — One numeric type check for deadband and scaling
internal static class NumericValue
{
    /// <summary>
    /// Reads a value of a CLR numeric type from <see cref="sbyte"/> to <see cref="decimal"/> as <see cref="double"/>.
    /// </summary>
    /// <param name="value">Value to read.</param>
    /// <param name="result">The value as <see cref="double"/>, or 0 when it is not numeric.</param>
    /// <returns><c>true</c> if the value is of a CLR numeric type.</returns>
    // SDS-OPC-85, SDS-OPC-365 — Only CLR numeric types count as numeric
    internal static bool TryToDouble(object? value, out double result)
    {
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal:
                result = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return true;
            default:
                result = 0;
                return false;
        }
    }
}
