namespace Scada.ManagementService.Requests;

/// <summary>
/// Source-generated log entries of the tag request validation.
/// </summary>
internal static partial class TagRequestLog
{
    // SDS-CFG-78 — Error for a tag name with an empty dot part
    [LoggerMessage(Level = LogLevel.Error, Message = "Tag name {TagName} has an empty part between dots, the request is rejected")]
    public static partial void NameEmptyPart(ILogger logger, string tagName);
}
