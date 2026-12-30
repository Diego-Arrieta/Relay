using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Stream.Core.Diagnostics;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace Stream.Revit.Execution;

/// <summary>
/// Loads a .NET assembly (.dll) and executes a matching <see cref="IExternalCommand"/>
/// inside Revit's valid API context.
/// </summary>
internal static class RevitDllCommandRunner
{
    private const string LogModule = "RevitDll";

    public static bool Execute(
        UIApplication uiApp,
        string dllPath,
        string? entryCommand,
        string displayName,
        string runId)
    {
        ArgumentNullException.ThrowIfNull(uiApp);

        if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
        {
            string missing = $".NET DLL not found:\n{dllPath}";
            StreamLog.Warn(LogModule, missing, null, runId);
            TaskDialog.Show("Stream", missing);
            return false;
        }

        string? dllDir = Path.GetDirectoryName(Path.GetFullPath(dllPath));
        ResolveEventHandler? resolver = null;
        try
        {
            if (!string.IsNullOrEmpty(dllDir) && Directory.Exists(dllDir))
            {
                resolver = (_, args) => TryResolveSibling(args.Name, dllDir);
                AppDomain.CurrentDomain.AssemblyResolve += resolver;
            }

            Assembly asm = LoadAssembly(dllPath);
            IReadOnlyList<Type> commandTypes = FindExternalCommands(asm);
            if (commandTypes.Count == 0)
            {
                TaskDialog.Show(
                    "Stream",
                    $"No public IExternalCommand classes were found in:\n{Path.GetFileName(dllPath)}");
                return false;
            }

            Type? targetType = ResolveTargetCommand(commandTypes, entryCommand);
            if (targetType == null)
            {
                string available = string.Join("\n", commandTypes.Take(15).Select(t => $"  • {t.FullName}"));
                if (commandTypes.Count > 15)
                    available += $"\n  … (+{commandTypes.Count - 15} more)";

                string reason = string.IsNullOrWhiteSpace(entryCommand)
                    ? "Multiple IExternalCommand classes were found. Set 'Entry Command / Class' in Manage Stream:"
                    : $"Command class '{entryCommand}' was not found. Available commands:";

                TaskDialog.Show("Stream", $"{reason}\n\n{available}");
                return false;
            }

            if (Activator.CreateInstance(targetType) is not IExternalCommand cmd)
            {
                TaskDialog.Show("Stream", $"Could not instantiate command '{targetType.FullName}'.");
                return false;
            }

            ExternalCommandData cmdData = CreateCommandData(uiApp);
            var elements = new ElementSet();
            string message = string.Empty;

            StreamLog.Info(
                LogModule,
                $"Executing IExternalCommand '{targetType.FullName}' from \"{dllPath}\"",
                runId);

            Result result = cmd.Execute(cmdData, ref message, elements);
            StreamLog.Info(
                LogModule,
                $"Finished '{displayName}' ({targetType.FullName}) -> {result}",
                runId);

            if (result == Result.Failed && !string.IsNullOrWhiteSpace(message))
                TaskDialog.Show("Stream", $"{displayName} failed:\n{message}");

            return result == Result.Succeeded;
        }
        catch (Exception ex)
        {
            Exception root = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
            StreamLog.Error(LogModule, $"Failed to execute .NET DLL '{displayName}'.", root, runId, notifyEditor: false);
            TaskDialog.Show("Stream", $"Failed to execute '{displayName}':\n{root.Message}");
            return false;
        }
        finally
        {
            if (resolver != null)
                AppDomain.CurrentDomain.AssemblyResolve -= resolver;
        }
    }

    private static Assembly LoadAssembly(string dllPath)
    {
        string fullPath = Path.GetFullPath(dllPath);
        foreach (Assembly existing in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                if (!string.IsNullOrEmpty(existing.Location) &&
                    string.Equals(Path.GetFullPath(existing.Location), fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    return existing;
                }
            }
            catch { }
        }

        return Assembly.LoadFrom(fullPath);
    }

    private static IReadOnlyList<Type> FindExternalCommands(Assembly asm)
    {
        IEnumerable<Type> types;
        try
        {
            types = asm.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t != null)!;
        }

        Type iface = typeof(IExternalCommand);
        return types
            .Where(t => t.IsClass && !t.IsAbstract && t.IsPublic && iface.IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static Type? ResolveTargetCommand(IReadOnlyList<Type> commandTypes, string? entryCommand)
    {
        if (string.IsNullOrWhiteSpace(entryCommand))
            return commandTypes.Count == 1 ? commandTypes[0] : null;

        string needle = entryCommand.Trim();
        return commandTypes.FirstOrDefault(t => string.Equals(t.FullName, needle, StringComparison.OrdinalIgnoreCase))
            ?? commandTypes.FirstOrDefault(t => string.Equals(t.Name, needle, StringComparison.OrdinalIgnoreCase));
    }

    private static ExternalCommandData CreateCommandData(UIApplication uiApp)
    {
        var cmdData = (ExternalCommandData)(Activator.CreateInstance(typeof(ExternalCommandData), nonPublic: true)
            ?? throw new InvalidOperationException("Could not create ExternalCommandData."));

        cmdData.Application = uiApp;
        if (uiApp.ActiveUIDocument?.ActiveView is Autodesk.Revit.DB.View activeView)
            cmdData.View = activeView;
        cmdData.JournalData = new Dictionary<string, string>();
        return cmdData;
    }

    private static Assembly? TryResolveSibling(string? requestedName, string dllDir)
    {
        if (string.IsNullOrWhiteSpace(requestedName))
            return null;

        string? simpleName;
        try { simpleName = new AssemblyName(requestedName).Name; }
        catch { return null; }

        if (string.IsNullOrWhiteSpace(simpleName))
            return null;

        string candidate = Path.Combine(dllDir, simpleName + ".dll");
        if (!File.Exists(candidate))
            return null;

        try { return Assembly.LoadFrom(candidate); }
        catch { return null; }
    }
}
