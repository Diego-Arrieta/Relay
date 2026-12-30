using System.Globalization;

namespace Stream.Core.Dynamo;

/// <summary>
/// Pure parsing and formatting helpers for Dynamo host selection values
/// (handles, 3D points, and readable entity type names).
/// </summary>
public static class DynamoSelectionFormat
{
    public static bool TryParsePoint3D(string? text, out double x, out double y, out double z)
    {
        x = y = z = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string trimmed = text.Trim().Trim('(', ')');
        if (string.IsNullOrWhiteSpace(trimmed))
            return false;

        char[] separators = trimmed.Contains(';') ? [';'] : [','];
        string[] parts = trimmed.Split(separators, StringSplitOptions.TrimEntries);
        if (parts.Length is < 2 or > 3)
            return false;

        if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x))
            return false;
        if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y))
            return false;

        if (parts.Length == 3 && !string.IsNullOrEmpty(parts[2]))
        {
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                return false;
        }

        return true;
    }

    public static string FormatPointForDynamo(double x, double y, double z) =>
        string.Concat(
            x.ToString(CultureInfo.InvariantCulture), ";",
            y.ToString(CultureInfo.InvariantCulture), ";",
            z.ToString(CultureInfo.InvariantCulture));

    public static string FormatPointDisplay(double x, double y, double z) =>
        string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", x, y, z);

    public static IReadOnlyList<string> ParseHandles(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];

        string[] tokens = raw.Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(tokens.Length);
        foreach (string token in tokens)
        {
            if (token.Length > 0 && seen.Add(token))
                result.Add(token);
        }

        return result;
    }

    public static string FormatHandlesForOverride(IEnumerable<string> handles)
    {
        ArgumentNullException.ThrowIfNull(handles);
        return string.Join(",", handles.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()));
    }

    public static string SummarizeObjects(IReadOnlyList<(string Handle, string EntityTypeName)> items)
    {
        if (items == null || items.Count == 0)
            return "No selection";

        if (items.Count == 1)
        {
            (string handle, string typeName) = items[0];
            return string.IsNullOrWhiteSpace(typeName) ? $"[{handle}]" : $"{typeName} [{handle}]";
        }

        var grouped = items
            .GroupBy(i => string.IsNullOrWhiteSpace(i.EntityTypeName) ? "Object" : i.EntityTypeName, StringComparer.OrdinalIgnoreCase)
            .Select(g => (TypeName: g.Key, Count: g.Count()))
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.TypeName, StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .Select(g => $"{g.Count} {g.TypeName}");

        return $"{items.Count} objects selected ({string.Join(", ", grouped)})";
    }

    public static string CleanEntityTypeName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Object";

        string name = rawName.Trim();
        return name.ToUpperInvariant() switch
        {
            "LWPOLYLINE" or "POLYLINE" or "POLYLINE2D" or "POLYLINE3D" => "Polyline",
            "LINE" => "Line",
            "ARC" => "Arc",
            "CIRCLE" => "Circle",
            "ELLIPSE" => "Ellipse",
            "SPLINE" => "Spline",
            "POINT" => "Point",
            "INSERT" => "Block",
            "TEXT" => "Text",
            "MTEXT" => "MText",
            "MULTILEADER" => "Multileader",
            "HATCH" => "Hatch",
            "3DSOLID" or "SOLID3D" => "Solid3d",
            "REGION" => "Region",
            "DIMENSION" => "Dimension",
            "VIEWPORT" => "Viewport",
            "AECC_TIN_SURFACE" or "AECCDBSURFACETIN" => "TinSurface",
            "AECC_GRID_SURFACE" or "AECCDBSURFACEGRID" => "GridSurface",
            "AECC_ALIGNMENT" or "AECCDBALIGNMENT" => "Alignment",
            "AECC_PROFILE" or "AECCDBPROFILE" => "Profile",
            "AECC_PROFILE_VIEW" or "AECCDBGRAPHPROFILE" => "ProfileView",
            "AECC_CORRIDOR" or "AECCDBCORRIDOR" => "Corridor",
            "AECC_FEATURE_LINE" or "AECCDBFEATURELINE" => "FeatureLine",
            "AECC_COGO_POINT" or "AECCDBCOGOPOINT" => "CogoPoint",
            "AECC_PIPE" or "AECCDBPIPE" => "Pipe",
            "AECC_STRUCTURE" or "AECCDBSTRUCTURE" => "Structure",
            "AECC_PARCEL" or "AECCDBPARCEL" or "AECCDBFACE" => "Parcel",
            "AECC_SAMPLE_LINE" or "AECCDBSAMPLELINE" => "SampleLine",
            "AECC_SECTION" or "AECCDBSECTION" => "Section",
            "AECC_SECTION_VIEW" or "AECCDBGRAPHSECTION" => "SectionView",
            "AECC_ASSEMBLY" or "AECCDBASSEMBLY" => "Assembly",
            _ => FormatFallbackTypeName(name),
        };
    }

    private static string FormatFallbackTypeName(string name)
    {
        if (name.StartsWith("AeccDb", StringComparison.OrdinalIgnoreCase) && name.Length > 6)
            return name[6..];

        if (name.StartsWith("AECC_", StringComparison.OrdinalIgnoreCase) && name.Length > 5)
            name = name[5..];

        if (name.Contains('_') || name == name.ToUpperInvariant())
        {
            string[] parts = name.Split('_', StringSplitOptions.RemoveEmptyEntries);
            return string.Concat(parts.Select(p =>
                p.Length == 0
                    ? string.Empty
                    : char.ToUpperInvariant(p[0]) + (p.Length > 1 ? p[1..].ToLowerInvariant() : string.Empty)));
        }

        return name;
    }
}
