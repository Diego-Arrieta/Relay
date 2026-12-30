using System.Collections;
using System.Reflection;
using Stream.Core.Diagnostics;

namespace Stream.Core.Dynamo;

/// <summary>
/// Dynamically resolves dropdown item lists from Dynamo <c>DSDropDownBase</c> node classes
/// (such as <c>Autodesk.AutoCAD.DynamoNodes.AcObjectTypes</c>, <c>Enum*</c>, and package dropdowns)
/// that do not serialize <c>ItemList</c> into the .dyn JSON.
/// </summary>
public static class DynamoDropdownResolver
{
    private const string LogModule = "DynamoDropdown";

    public static IReadOnlyList<string>? TryQueryItems(
        string concreteType,
        IEnumerable<string>? additionalProbeDirectories = null)
    {
        if (string.IsNullOrWhiteSpace(concreteType))
            return null;

        (string fullTypeName, string assemblyName) = SplitConcreteType(concreteType);
        if (string.IsNullOrEmpty(fullTypeName))
            return null;

        List<string> probeDirs = additionalProbeDirectories?
            .Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

        ResolveEventHandler? resolver = null;
        try
        {
            if (probeDirs.Count > 0)
            {
                resolver = (_, args) => TryResolveFromDirectories(args.Name, probeDirs);
                AppDomain.CurrentDomain.AssemblyResolve += resolver;
            }

            Type? nodeType = FindTypeInLoadedAssemblies(fullTypeName, assemblyName)
                ?? Type.GetType(concreteType, throwOnError: false);

            if (nodeType == null && !string.IsNullOrEmpty(assemblyName) && probeDirs.Count > 0)
            {
                Assembly? loaded = TryLoadAssembly(assemblyName, probeDirs);
                if (loaded != null)
                    nodeType = loaded.GetType(fullTypeName, throwOnError: false, ignoreCase: false);
            }

            if (nodeType == null)
                return null;

            return TryQueryItemsFromType(nodeType);
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, $"Could not resolve dropdown items for '{concreteType}'.", ex);
            return null;
        }
        finally
        {
            if (resolver != null)
                AppDomain.CurrentDomain.AssemblyResolve -= resolver;
        }
    }

    internal static IReadOnlyList<string>? TryQueryItemsFromType(Type nodeType)
    {
        ArgumentNullException.ThrowIfNull(nodeType);

        try
        {
            object? instance = Activator.CreateInstance(nodeType, nonPublic: true);
            if (instance == null)
                return null;

            IReadOnlyList<string> items = ReadItemsProperty(instance);
            if (items.Count == 0)
            {
                MethodInfo? populate = nodeType.GetMethod(
                    "PopulateItems",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    binder: null,
                    types: Type.EmptyTypes,
                    modifiers: null);

                if (populate != null)
                {
                    populate.Invoke(instance, null);
                    items = ReadItemsProperty(instance);
                }
            }

            if (items.Count == 0)
                items = ReadEnumDictionaryProperty(instance);

            return items.Count > 0 ? items : null;
        }
        catch (Exception ex)
        {
            Exception root = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
            StreamLog.Warn(LogModule, $"Failed to populate dropdown items from '{nodeType.FullName}'.", root);
            return null;
        }
    }

    private static IReadOnlyList<string> ReadItemsProperty(object instance)
    {
        PropertyInfo? itemsProp = instance.GetType().GetProperty("Items", BindingFlags.Public | BindingFlags.Instance);
        if (itemsProp?.GetValue(instance) is not IEnumerable enumerable)
            return [];

        var list = new List<string>();
        foreach (object? entry in enumerable)
        {
            if (entry == null)
                continue;

            string? name = entry.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(entry) as string
                ?? entry.ToString();

            if (!string.IsNullOrWhiteSpace(name))
                list.Add(name);
        }

        return list;
    }

    private static IReadOnlyList<string> ReadEnumDictionaryProperty(object instance)
    {
        PropertyInfo? dictProp = instance.GetType().GetProperty("EnumDictionary", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (dictProp?.GetValue(instance) is not IDictionary dict)
            return [];

        var list = new List<string>(dict.Count);
        foreach (DictionaryEntry entry in dict)
        {
            string? value = entry.Value?.ToString() ?? entry.Key?.ToString();
            if (!string.IsNullOrWhiteSpace(value))
                list.Add(value);
        }

        return list;
    }

    private static (string FullTypeName, string AssemblyName) SplitConcreteType(string concreteType)
    {
        int comma = concreteType.IndexOf(',');
        if (comma < 0)
            return (concreteType.Trim(), string.Empty);

        string typeName = concreteType[..comma].Trim();
        string rest = concreteType[(comma + 1)..];
        int nextComma = rest.IndexOf(',');
        string asmName = (nextComma >= 0 ? rest[..nextComma] : rest).Trim();
        return (typeName, asmName);
    }

    private static Type? FindTypeInLoadedAssemblies(string fullTypeName, string assemblyName)
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        if (!string.IsNullOrEmpty(assemblyName))
        {
            foreach (Assembly asm in assemblies)
            {
                if (string.Equals(asm.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    Type? found = asm.GetType(fullTypeName, throwOnError: false, ignoreCase: false);
                    if (found != null)
                        return found;
                }
            }
        }

        foreach (Assembly asm in assemblies)
        {
            Type? found = asm.GetType(fullTypeName, throwOnError: false, ignoreCase: false);
            if (found != null)
                return found;
        }

        return null;
    }

    private static Assembly? TryLoadAssembly(string assemblyName, IReadOnlyList<string> probeDirs)
    {
        foreach (string dir in probeDirs)
        {
            string candidate = Path.Combine(dir, assemblyName + ".dll");
            if (File.Exists(candidate))
            {
                try { return Assembly.LoadFrom(candidate); }
                catch { /* continue probing */ }
            }
        }

        return null;
    }

    private static Assembly? TryResolveFromDirectories(string? requestedName, IReadOnlyList<string> probeDirs)
    {
        if (string.IsNullOrWhiteSpace(requestedName))
            return null;

        string? simpleName;
        try { simpleName = new AssemblyName(requestedName).Name; }
        catch { return null; }

        if (string.IsNullOrWhiteSpace(simpleName))
            return null;

        return TryLoadAssembly(simpleName, probeDirs);
    }
}
