namespace Scada.ManagementService.Contracts;

/// <summary>
/// JSON item names of a tag configuration request, the camelCase names of the <see cref="TagDto"/> properties.
/// </summary>
// SDS-CFG-03, SDS-CFG-30 — camelCase item names of TagDto
internal static class TagItems
{
    /// <summary>Device reference.</summary>
    public const string DeviceId = "deviceId";

    /// <summary>Tag name.</summary>
    public const string Name = "name";

    /// <summary>Tag description.</summary>
    public const string Description = "description";

    /// <summary>Tag type, an integer enum value.</summary>
    public const string TagType = "tagType";

    /// <summary>Data access, an integer enum value.</summary>
    public const string DataAccess = "dataAccess";

    /// <summary>Data type, an integer enum value.</summary>
    public const string DataType = "dataType";

    /// <summary>Tag address.</summary>
    public const string Address = "address";

    /// <summary>Engineering unit.</summary>
    public const string EngineeringUnit = "engineeringUnit";

    /// <summary>Raw range minimum.</summary>
    public const string RawMin = "rawMin";

    /// <summary>Raw range maximum.</summary>
    public const string RawMax = "rawMax";

    /// <summary>Scaled range minimum.</summary>
    public const string ScaledMin = "scaledMin";

    /// <summary>Scaled range maximum.</summary>
    public const string ScaledMax = "scaledMax";

    /// <summary>Decimal places.</summary>
    public const string DecimalPlaces = "decimalPlaces";

    /// <summary>Scan rate in milliseconds.</summary>
    public const string ScanRate = "scanRate";

    /// <summary>Deadband.</summary>
    public const string Deadband = "deadband";

    /// <summary>Enabled flag.</summary>
    public const string IsEnabled = "isEnabled";
}
