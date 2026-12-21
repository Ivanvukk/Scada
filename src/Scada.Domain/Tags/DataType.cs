namespace Scada.Domain.Tags;

/// <summary>
/// Defines the data type of a tag value.
/// </summary>
public enum DataType
{
    /// <summary>
    /// Boolean value (true/false).
    /// </summary>
    Boolean,

    /// <summary>
    /// 8-bit unsigned (<c>System.Byte</c>, 0 to 255).
    /// </summary>
    // SDS-OPC-269 — Byte documented as unsigned System.Byte
    Byte,

    /// <summary>
    /// 16-bit signed integer.
    /// </summary>
    Int16,

    /// <summary>
    /// 32-bit signed integer.
    /// </summary>
    Int32,

    /// <summary>
    /// 64-bit signed integer.
    /// </summary>
    Int64,

    /// <summary>
    /// Single-precision floating point.
    /// </summary>
    Float,

    /// <summary>
    /// Double-precision floating point.
    /// </summary>
    Double,

    /// <summary>
    /// String value.
    /// </summary>
    String,

    /// <summary>
    /// Array or structure value published as JSON.
    /// </summary>
    // SDS-OPC-324 — Json appended after String
    Json,

    /// <summary>
    /// 16-bit unsigned integer.
    /// </summary>
    // SDS-OPC-380 — Unsigned types appended after Json
    UInt16,

    /// <summary>
    /// 32-bit unsigned integer.
    /// </summary>
    // SDS-OPC-380 — Unsigned types appended after Json
    UInt32,

    /// <summary>
    /// 64-bit unsigned integer.
    /// </summary>
    // SDS-OPC-380 — Unsigned types appended after Json
    UInt64
}
