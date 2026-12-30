using System.Reflection;

namespace Stream.Core.Execution;

/// <summary>
/// Best-effort probe of the Dynamo for Civil 3D runtime inside the current AutoCAD process.
/// A missing Dynamo assembly means <c>AECCRUNDYNAMOSCRIPT</c> may not be registered yet
/// (the module is demand-loaded), which is logged as an actionable warning before dispatch.
/// </summary>
public static class DynamoRuntimeProbe
{
    public static IReadOnlyList<string> GetLoadedDynamoAssemblies()
    {
        try
        {
            var names = new List<string>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string? name = null;
                try
                {
                    name = assembly.GetName().Name;
                }
                catch
                {
                    // Dynamic assemblies or broken images: ignore.
                }

                if (!string.IsNullOrWhiteSpace(name) &&
                    name.Contains("Dynamo", StringComparison.OrdinalIgnoreCase) &&
                    !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }

            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static bool IsDynamoRuntimeLoaded => GetLoadedDynamoAssemblies().Count > 0;

    public static string DescribeLoaded()
    {
        IReadOnlyList<string> loaded = GetLoadedDynamoAssemblies();
        return loaded.Count == 0
            ? "not loaded in this session (demand-loaded on first use)"
            : string.Join(", ", loaded);
    }
}
