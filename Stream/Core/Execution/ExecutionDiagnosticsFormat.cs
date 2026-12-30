using System.Globalization;
using Stream.Core.Dynamo;
using Stream.Core.Models;

namespace Stream.Core.Execution;

/// <summary>
/// Pure formatting/matching helpers used by the execution diagnostics
/// (kept free of AutoCAD dependencies so they can be unit-tested).
/// </summary>
public static class ExecutionDiagnosticsFormat
{
    /// <summary>
    /// Command event names can carry prefixes/aliases (for example "_.AECCRUNDYNAMOSCRIPT" or a
    /// localized variant), so matching is a case-insensitive contains against the global name.
    /// </summary>
    public static bool MatchesCommandName(string? eventCommandName, string expectedCommandName)
    {
        if (string.IsNullOrWhiteSpace(eventCommandName) || string.IsNullOrWhiteSpace(expectedCommandName))
            return false;

        return eventCommandName.Trim().Contains(expectedCommandName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Renders applied Dynamo input overrides as "Name=value; Name2=value2" for the log.</summary>
    public static string FormatOverrides(DynamoGraphInfo graphInfo, IReadOnlyDictionary<string, string> overrides)
    {
        ArgumentNullException.ThrowIfNull(graphInfo);
        ArgumentNullException.ThrowIfNull(overrides);

        if (overrides.Count == 0)
            return "(none)";

        var specs = graphInfo.Inputs.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);
        var parts = new List<string>(overrides.Count);
        foreach ((string id, string value) in overrides)
        {
            string label = specs.TryGetValue(id, out DynamoInputSpec? spec) && !string.IsNullOrWhiteSpace(spec.Name)
                ? spec.Name
                : id;
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1}", label, Truncate(value, 80)));
        }

        return string.Join("; ", parts);
    }

    /// <summary>Escapes newlines so a command string can be written on a single log line.</summary>
    public static string EscapeForLog(string? text)
        => (text ?? string.Empty).Replace("\r", "\\r").Replace("\n", "\\n");

    /// <summary>Friendly, user-facing label for a Dynamo button execution mode (used in the ribbon tooltip).</summary>
    public static string FormatDynamoExecutionMode(DynamoExecutionMode mode) => mode switch
    {
        DynamoExecutionMode.AutoDetectInputs => "Auto-detect inputs (prompt when the graph has inputs)",
        DynamoExecutionMode.SilentRun => "Silent run (inputs ignored, no prompt)",
        DynamoExecutionMode.OpenInPlayer => "Open in Dynamo Player",
        DynamoExecutionMode.OpenInDynamo => "Open in Dynamo editor",
        _ => mode.ToString(),
    };

    public static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || maxLength <= 0)
            return string.Empty;

        return value.Length <= maxLength ? value : value[..maxLength] + "…";
    }
}
