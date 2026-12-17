namespace Scada.ManagementService.Requests;

/// <summary>
/// Configuration errors found in one create or update request, keyed by the configuration item that contains them.
/// </summary>
// SDS-CFG-23 — Collects every error as item name and message
internal sealed class ConfigurationErrors
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    /// <summary>True when no error was added.</summary>
    public bool IsEmpty => _errors.Count == 0;

    /// <summary>Adds one error on <paramref name="item"/>.</summary>
    public void Add(string item, string message)
    {
        if (!_errors.TryGetValue(item, out var messages))
        {
            messages = [];
            _errors.Add(item, messages);
        }

        messages.Add(message);
    }

    /// <summary>Errors in the shape of the <c>errors</c> member of <c>ValidationProblemDetails</c>.</summary>
    public Dictionary<string, string[]> ToDictionary()
    {
        var result = new Dictionary<string, string[]>(_errors.Count, StringComparer.Ordinal);
        foreach (var (item, messages) in _errors)
        {
            result.Add(item, [.. messages]);
        }

        return result;
    }
}
