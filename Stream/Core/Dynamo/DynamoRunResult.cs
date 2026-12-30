using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Stream.Core.Dynamo;

public sealed record DynamoEvaluatedOutput(string Id, string Name, string Value);

public sealed record DynamoWarningGroup(string Message, int Count);

/// <summary>
/// Structured outcome of a Dynamo graph execution, including captured Watch/Output values,
/// deduplicated warning groups, elapsed duration, and any preflight issues.
/// </summary>
public sealed partial class DynamoRunResult
{
    public DynamoRunResult(
        bool succeeded,
        string displayName,
        TimeSpan elapsed,
        IReadOnlyList<DynamoEvaluatedOutput> outputs,
        IReadOnlyList<DynamoWarningGroup> warningGroups,
        string? errorMessage = null,
        IReadOnlyList<DynamoPreflightIssue>? preflightIssues = null)
    {
        Succeeded = succeeded;
        DisplayName = displayName;
        Elapsed = elapsed;
        Outputs = outputs ?? [];
        WarningGroups = warningGroups ?? [];
        ErrorMessage = errorMessage;
        PreflightIssues = preflightIssues ?? [];
    }

    public bool Succeeded { get; }
    public string DisplayName { get; }
    public TimeSpan Elapsed { get; }
    public IReadOnlyList<DynamoEvaluatedOutput> Outputs { get; }
    public IReadOnlyList<DynamoWarningGroup> WarningGroups { get; }
    public string? ErrorMessage { get; }
    public IReadOnlyList<DynamoPreflightIssue> PreflightIssues { get; }

    public int TotalWarningCount => WarningGroups.Sum(w => w.Count);
    public bool HasOutputs => Outputs.Count > 0;
    public bool HasWarnings => WarningGroups.Count > 0;
    public bool HasPreflightIssues => PreflightIssues.Count > 0;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool ShouldShowSummaryDialog => !Succeeded || HasOutputs || HasWarnings;

    public string StatusLabel => !Succeeded
        ? "Failed"
        : HasWarnings
            ? $"Completed with {TotalWarningCount} warning(s)"
            : "Completed";

    public string ElapsedLabel =>
        string.Format(CultureInfo.InvariantCulture, "{0:0.00}s", Elapsed.TotalSeconds);

    public string ToEditorMessage()
    {
        string elapsed = ElapsedLabel;
        if (!Succeeded)
        {
            return string.IsNullOrWhiteSpace(ErrorMessage)
                ? $"Dynamo '{DisplayName}' failed ({elapsed})."
                : ErrorMessage;
        }

        if (HasWarnings)
        {
            string last = WarningGroups[^1].Message;
            return $"Dynamo '{DisplayName}' finished in {elapsed} with {TotalWarningCount} warning(s). Last: {last}";
        }

        return $"Dynamo '{DisplayName}' finished in {elapsed}.";
    }

    public string BuildClipboardReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Stream Dynamo Run Report: {DisplayName}");
        sb.AppendLine($"Status : {StatusLabel}");
        sb.AppendLine($"Elapsed: {ElapsedLabel}");

        if (HasError)
        {
            sb.AppendLine();
            sb.AppendLine("Error:");
            sb.AppendLine($"  {ErrorMessage}");
        }

        if (HasOutputs)
        {
            sb.AppendLine();
            sb.AppendLine("Outputs:");
            foreach (DynamoEvaluatedOutput output in Outputs)
                sb.AppendLine($"  {output.Name}: {output.Value}");
        }

        if (HasPreflightIssues)
        {
            sb.AppendLine();
            sb.AppendLine("Environment Checks:");
            foreach (DynamoPreflightIssue issue in PreflightIssues)
                sb.AppendLine($"  - {issue.Title}: {issue.Detail}");
        }

        if (HasWarnings)
        {
            sb.AppendLine();
            sb.AppendLine($"Warnings ({TotalWarningCount} total, {WarningGroups.Count} unique):");
            foreach (DynamoWarningGroup group in WarningGroups)
            {
                string prefix = group.Count > 1 ? $"[x{group.Count}] " : string.Empty;
                sb.AppendLine($"  {prefix}{group.Message}");
            }
        }

        return sb.ToString().TrimEnd();
    }

    public static IReadOnlyList<DynamoWarningGroup> GroupWarnings(IEnumerable<string>? rawWarnings)
    {
        if (rawWarnings == null)
            return [];

        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (string? raw in rawWarnings)
        {
            string cleaned = NormalizeWarningText(raw);
            if (string.IsNullOrEmpty(cleaned))
                continue;

            if (counts.TryGetValue(cleaned, out int count))
            {
                counts[cleaned] = count + 1;
            }
            else
            {
                counts[cleaned] = 1;
                order.Add(cleaned);
            }
        }

        return order.Select(msg => new DynamoWarningGroup(msg, counts[msg])).ToList();
    }

    public static string NormalizeWarningText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string text = HrefSuffixRegex().Replace(raw, string.Empty);
        text = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        text = MultiSpaceRegex().Replace(text, " ").Trim();
        return text;
    }

    [GeneratedRegex(@"\s*href=[^\s]+\.html\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HrefSuffixRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex MultiSpaceRegex();
}
