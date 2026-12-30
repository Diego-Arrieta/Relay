using System.Reflection;
using System.Xml.Linq;
using Stream.Core.Models;

namespace Stream.Core.Dynamo;

public sealed record DynamoEnvironmentSnapshot(
    IReadOnlyCollection<string> AvailablePythonEngines,
    IReadOnlyCollection<string> InstalledPackages);

public sealed record DynamoPreflightIssue(
    string Kind,
    string Title,
    string Detail);

/// <summary>
/// Checks a parsed Dynamo graph's Python engine usage and package dependencies against
/// the local Civil 3D Dynamo environment to surface missing requirements before execution.
/// </summary>
public static class DynamoPreflightAnalyzer
{
    public const string PythonEngineIssueKind = "PythonEngine";
    public const string PackageIssueKind = "Package";

    public static IReadOnlyList<DynamoPreflightIssue> Analyze(
        DynamoGraphInfo graphInfo,
        DynamoEnvironmentSnapshot env)
    {
        ArgumentNullException.ThrowIfNull(graphInfo);
        ArgumentNullException.ThrowIfNull(env);

        var issues = new List<DynamoPreflightIssue>();
        var engines = new HashSet<string>(env.AvailablePythonEngines, StringComparer.OrdinalIgnoreCase);
        var packages = new HashSet<string>(env.InstalledPackages, StringComparer.OrdinalIgnoreCase);

        if (graphInfo.PythonEngines is { Count: > 0 })
        {
            foreach (DynamoPythonEngineUsage usage in graphInfo.PythonEngines)
            {
                if (engines.Contains(usage.EngineName))
                    continue;

                string nodeLabel = usage.NodeCount == 1 ? "1 Python node" : $"{usage.NodeCount} Python nodes";
                string hint = usage.EngineName.ToUpperInvariant() switch
                {
                    "IRONPYTHON2" => "Install 'DynamoIronPython2.7' via Dynamo Package Manager or migrate these nodes to CPython3.",
                    "IRONPYTHON3" => "Install 'DynamoIronPython3' via Dynamo Package Manager or migrate these nodes to CPython3.",
                    "PYTHONNET3" => "Install 'PythonNet3' via Dynamo Package Manager or switch these nodes to CPython3.",
                    _ => $"Install the '{usage.EngineName}' Python engine package or switch these nodes to an available engine (e.g. CPython3).",
                };

                issues.Add(new DynamoPreflightIssue(
                    PythonEngineIssueKind,
                    $"Missing Python engine: {usage.EngineName}",
                    $"Used by {nodeLabel}. {hint}"));
            }
        }

        if (graphInfo.PackageDependencies is { Count: > 0 })
        {
            foreach (DynamoPackageDependency dep in graphInfo.PackageDependencies)
            {
                if (!string.Equals(dep.ReferenceType, "Package", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (packages.Contains(dep.Name))
                    continue;

                string verSuffix = string.IsNullOrWhiteSpace(dep.Version) ? string.Empty : $" (v{dep.Version})";
                issues.Add(new DynamoPreflightIssue(
                    PackageIssueKind,
                    $"Missing Dynamo package: {dep.Name}{verSuffix}",
                    $"Install '{dep.Name}' from Dynamo Package Manager before running this graph."));
            }
        }

        return issues;
    }

    public static DynamoEnvironmentSnapshot ProbeLocalEnvironment(
        string? dynamoVersion = null,
        string? appDataRoot = null,
        string? dynamoCoreDir = null,
        bool includeLoadedAssemblies = true,
        StreamHostKind hostKind = StreamHostKind.Civil3D)
    {
        var engines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string appData = string.IsNullOrWhiteSpace(appDataRoot)
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : appDataRoot;

        string? majorMinor = ExtractMajorMinor(dynamoVersion);

        string[] products = hostKind == StreamHostKind.Revit
            ? ["Dynamo Core", "Dynamo Revit"]
            : ["Dynamo Core", "Dynamo Civil 3D"];

        if (!string.IsNullOrWhiteSpace(appData))
        {
            foreach (string product in products)
            {
                string productDir = Path.Combine(appData, "Dynamo", product);
                if (!Directory.Exists(productDir))
                    continue;

                IEnumerable<string> versionDirs = EnumerateCandidateVersionDirs(productDir, majorMinor);
                foreach (string verDir in versionDirs)
                {
                    ScanPackageDirectory(Path.Combine(verDir, "packages"), packages, engines);
                    ScanSettingsCustomPackageFolders(Path.Combine(verDir, "DynamoSettings.xml"), packages, engines);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(dynamoCoreDir) && Directory.Exists(dynamoCoreDir))
        {
            ScanCoreDirectoryForEngines(dynamoCoreDir, engines);
        }
        else if (includeLoadedAssemblies)
        {
            string? resolvedCore = TryResolveLoadedDynamoCoreDirectory();
            if (!string.IsNullOrWhiteSpace(resolvedCore) && Directory.Exists(resolvedCore))
                ScanCoreDirectoryForEngines(resolvedCore, engines);
        }

        if (includeLoadedAssemblies)
        {
            ScanLoadedAssembliesForEngines(engines);
        }

        return new DynamoEnvironmentSnapshot(engines, packages);
    }

    private static string? ExtractMajorMinor(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;

        string[] parts = version.Trim().Split('.');
        return parts.Length >= 2 ? $"{parts[0]}.{parts[1]}" : null;
    }

    private static IEnumerable<string> EnumerateCandidateVersionDirs(string productDir, string? majorMinor)
    {
        if (!string.IsNullOrWhiteSpace(majorMinor))
        {
            string exact = Path.Combine(productDir, majorMinor);
            if (Directory.Exists(exact))
                return [exact];
        }

        try
        {
            return Directory.GetDirectories(productDir);
        }
        catch
        {
            return [];
        }
    }

    private static void ScanPackageDirectory(
        string packagesDir,
        HashSet<string> packages,
        HashSet<string> engines)
    {
        if (string.IsNullOrWhiteSpace(packagesDir) || !Directory.Exists(packagesDir))
            return;

        try
        {
            foreach (string dir in Directory.GetDirectories(packagesDir))
            {
                string pkgName = Path.GetFileName(dir);
                if (string.IsNullOrWhiteSpace(pkgName))
                    continue;

                packages.Add(pkgName);
                RegisterEngineFromPackageName(pkgName, engines);
            }
        }
        catch
        {
            // Ignore unreadable package folders.
        }
    }

    private static void ScanSettingsCustomPackageFolders(
        string settingsPath,
        HashSet<string> packages,
        HashSet<string> engines)
    {
        if (!File.Exists(settingsPath))
            return;

        try
        {
            XDocument doc = XDocument.Load(settingsPath);
            foreach (XElement elem in doc.Descendants("string"))
            {
                if (elem.Parent?.Name.LocalName != "CustomPackageFolders")
                    continue;

                string folder = elem.Value.Trim();
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    ScanPackageDirectory(folder, packages, engines);
            }
        }
        catch
        {
            // Ignore malformed DynamoSettings.xml.
        }
    }

    private static void RegisterEngineFromPackageName(string pkgName, HashSet<string> engines)
    {
        if (pkgName.Contains("IronPython2", StringComparison.OrdinalIgnoreCase))
            engines.Add("IronPython2");
        if (pkgName.Contains("IronPython3", StringComparison.OrdinalIgnoreCase))
            engines.Add("IronPython3");
        if (pkgName.Contains("PythonNet3", StringComparison.OrdinalIgnoreCase))
            engines.Add("PythonNet3");
    }

    private static void ScanCoreDirectoryForEngines(string coreDir, HashSet<string> engines)
    {
        try
        {
            if (File.Exists(Path.Combine(coreDir, "DSCPython.dll")))
                engines.Add("CPython3");
            if (File.Exists(Path.Combine(coreDir, "DSIronPython.dll")) ||
                File.Exists(Path.Combine(coreDir, "DSIronPython2.dll")))
            {
                engines.Add("IronPython2");
            }
            if (File.Exists(Path.Combine(coreDir, "DSIronPython3.dll")))
                engines.Add("IronPython3");
            if (File.Exists(Path.Combine(coreDir, "DSPythonNet3.dll")))
                engines.Add("PythonNet3");
        }
        catch
        {
            // Ignore IO errors during probe.
        }
    }

    private static string? TryResolveLoadedDynamoCoreDirectory()
    {
        try
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string? name = asm.GetName().Name;
                if (string.Equals(name, "DynamoCore", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(asm.Location))
                {
                    return Path.GetDirectoryName(asm.Location);
                }

                if (string.Equals(name, "DynamoRevitDS", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(asm.Location))
                {
                    string? revitDir = Path.GetDirectoryName(asm.Location);
                    if (!string.IsNullOrEmpty(revitDir))
                    {
                        string? parent = Path.GetDirectoryName(revitDir);
                        if (!string.IsNullOrEmpty(parent) && File.Exists(Path.Combine(parent, "DynamoCore.dll")))
                            return parent;
                    }
                }

                if (string.Equals(name, "AcDynamo", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(asm.Location))
                {
                    string? parent = Path.GetDirectoryName(asm.Location);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        string core = Path.Combine(parent, "Core");
                        if (Directory.Exists(core))
                            return core;
                    }
                }
            }
        }
        catch
        {
            // Ignore dynamic assembly location errors.
        }

        return null;
    }

    private static void ScanLoadedAssembliesForEngines(HashSet<string> engines)
    {
        try
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string? name = asm.GetName().Name;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                if (string.Equals(name, "DSCPython", StringComparison.OrdinalIgnoreCase))
                    engines.Add("CPython3");
                else if (string.Equals(name, "DSIronPython", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(name, "DSIronPython2", StringComparison.OrdinalIgnoreCase))
                    engines.Add("IronPython2");
                else if (string.Equals(name, "DSIronPython3", StringComparison.OrdinalIgnoreCase))
                    engines.Add("IronPython3");
                else if (string.Equals(name, "DSPythonNet3", StringComparison.OrdinalIgnoreCase))
                    engines.Add("PythonNet3");
            }
        }
        catch
        {
            // Ignore AppDomain inspection errors.
        }
    }
}
