using System.Collections;
using System.Globalization;
using System.Reflection;
using Stream.Core.Diagnostics;

namespace Stream.Core.Dynamo;

/// <summary>
/// Shared reflection helpers for reading evaluated output values and node warnings
/// from a live DynamoModel workspace (compatible with Civil 3D and Revit Dynamo runtimes).
/// </summary>
public static class DynamoOutputFormatter
{
    public static IReadOnlyList<DynamoEvaluatedOutput> CaptureEvaluatedOutputs(
        object? dynamoModel,
        IReadOnlyList<DynamoOutputSpec>? declaredOutputs,
        string runId)
    {
        if (dynamoModel == null)
            return [];

        try
        {
            object? workspace = dynamoModel.GetType()
                .GetProperty("CurrentWorkspace", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(dynamoModel);
            if (workspace == null)
                return [];

            if (workspace.GetType()
                .GetProperty("Nodes", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(workspace) is not IEnumerable nodes)
            {
                return [];
            }

            var declaredById = new Dictionary<string, DynamoOutputSpec>(StringComparer.OrdinalIgnoreCase);
            if (declaredOutputs != null)
            {
                foreach (DynamoOutputSpec spec in declaredOutputs)
                    declaredById[NormalizeGuid(spec.Id)] = spec;
            }

            var results = new List<DynamoEvaluatedOutput>();
            foreach (object? node in nodes)
            {
                if (node == null)
                    continue;

                Type nodeType = node.GetType();
                bool isSetAsOutput = nodeType
                    .GetProperty("IsSetAsOutput", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node) is true;

                object? guidObj = nodeType
                    .GetProperty("GUID", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node);
                string normalizedId = guidObj is Guid g
                    ? g.ToString("N")
                    : NormalizeGuid(guidObj?.ToString());

                DynamoOutputSpec? declared = null;
                bool matchesDeclared = !string.IsNullOrEmpty(normalizedId) &&
                                       declaredById.TryGetValue(normalizedId, out declared);

                if (!isSetAsOutput && !matchesDeclared)
                    continue;

                string name = !string.IsNullOrWhiteSpace(declared?.Name)
                    ? declared!.Name
                    : (nodeType.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(node) as string)
                      ?? "Output";

                object? cachedValue = nodeType
                    .GetProperty("CachedValue", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node);

                string formatted = FormatMirrorData(cachedValue, depth: 0);
                results.Add(new DynamoEvaluatedOutput(normalizedId, name, formatted));
            }

            return results;
        }
        catch (Exception ex)
        {
            StreamLog.Warn("Dynamo", "Could not capture evaluated Dynamo outputs.", ex, runId);
            return [];
        }
    }

    public static IReadOnlyList<string> CaptureNodeWarnings(object? dynamoModel)
    {
        if (dynamoModel == null)
            return [];

        var warnings = new List<string>();
        try
        {
            object? workspace = dynamoModel.GetType()
                .GetProperty("CurrentWorkspace", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(dynamoModel);
            if (workspace == null)
                return warnings;

            if (workspace.GetType()
                .GetProperty("Nodes", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(workspace) is not IEnumerable nodes)
            {
                return warnings;
            }

            foreach (object? node in nodes)
            {
                if (node == null)
                    continue;

                Type nodeType = node.GetType();
                string? tooltip = nodeType
                    .GetProperty("ToolTipText", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node) as string;

                string stateName = nodeType
                    .GetProperty("State", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node)?.ToString() ?? string.Empty;

                if (string.Equals(stateName, "Warning", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(stateName, "PersistentWarning", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(stateName, "Error", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrWhiteSpace(tooltip))
                        warnings.Add(tooltip.Trim());
                }
            }
        }
        catch
        {
            // Best-effort warning extraction.
        }

        return warnings;
    }

    public static string FormatMirrorData(object? mirrorData, int depth)
    {
        if (mirrorData == null)
            return "null";

        try
        {
            Type type = mirrorData.GetType();
            bool isNull = type.GetProperty("IsNull", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData) is true;
            if (isNull)
                return "null";

            bool isCollection = type.GetProperty("IsCollection", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData) is true;
            if (isCollection && depth < 2)
            {
                MethodInfo? getElements = type.GetMethod("GetElements", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
                if (getElements?.Invoke(mirrorData, null) is IEnumerable elements)
                {
                    var items = new List<string>();
                    int total = 0;
                    foreach (object? elem in elements)
                    {
                        total++;
                        if (items.Count < 20)
                            items.Add(FormatMirrorData(elem, depth + 1));
                    }

                    if (total > 20)
                        items.Add($"… (+{total - 20} more)");

                    return "[" + string.Join(", ", items) + "]";
                }
            }

            string? stringData = type.GetProperty("StringData", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData) as string;
            if (!string.IsNullOrEmpty(stringData))
                return stringData;

            object? data = type.GetProperty("Data", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData);
            if (data != null)
                return Convert.ToString(data, CultureInfo.InvariantCulture) ?? string.Empty;

            return mirrorData.ToString() ?? string.Empty;
        }
        catch
        {
            return mirrorData.ToString() ?? string.Empty;
        }
    }

    private static string NormalizeGuid(string? raw)
        => string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Trim().Replace("-", string.Empty);
}
