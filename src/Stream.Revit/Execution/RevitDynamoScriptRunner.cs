using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;

namespace Stream.Revit.Execution;

/// <summary>
/// Late-bound runner for Dynamo for Revit (DynamoRevitDS.dll).
/// Executes a .dyn graph headlessly (dynShowUI=false) or opens it in the Dynamo editor (dynShowUI=true)
/// via Dynamo.Applications.DynamoRevit.ExecuteCommand(DynamoRevitCommandData).
/// Reads evaluated outputs and warnings using shared <see cref="DynamoOutputFormatter"/>.
/// </summary>
internal static class RevitDynamoScriptRunner
{
    private const string Module = "RevitDynamo";
    private const string DynamoAssemblyName = "DynamoRevitDS";
    private const string DynamoRevitTypeName = "Dynamo.Applications.DynamoRevit";
    private const string CommandDataTypeName = "Dynamo.Applications.DynamoRevitCommandData";

    public static string? TryGetDynamoVersion()
    {
        try
        {
            Assembly? core = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "DynamoCore", StringComparison.OrdinalIgnoreCase));
            return core?.GetName().Version?.ToString();
        }
        catch
        {
            return null;
        }
    }

    public static DynamoRunResult RunDetailed(
        UIApplication uiApp,
        string scriptPath,
        string displayName,
        string runId,
        IReadOnlyList<DynamoOutputSpec>? declaredOutputs = null,
        IReadOnlyList<DynamoPreflightIssue>? preflightIssues = null)
    {
        ArgumentNullException.ThrowIfNull(uiApp);

        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            string missing = $"Dynamo script not found: '{scriptPath}'.";
            StreamLog.Warn(Module, missing, null, runId);
            return new DynamoRunResult(false, displayName, TimeSpan.Zero, [], [], missing, preflightIssues);
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            (Type dynamoRevitType, Type cmdDataType) = ResolveDynamoTypes(uiApp.Application.VersionNumber);
            object dynamoRevit = Activator.CreateInstance(dynamoRevitType)
                ?? throw new InvalidOperationException($"Could not instantiate {DynamoRevitTypeName}.");
            object cmdData = Activator.CreateInstance(cmdDataType)
                ?? throw new InvalidOperationException($"Could not instantiate {CommandDataTypeName}.");

            cmdDataType.GetProperty("Application", BindingFlags.Public | BindingFlags.Instance)
                ?.SetValue(cmdData, uiApp);

            var journalData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["dynShowUI"] = "false",
                ["dynAutomation"] = "true",
                ["dynPath"] = scriptPath,
                ["dynPathExecute"] = "true",
                ["dynForceManualRun"] = "false",
                ["dynModelShutDown"] = "false",
            };
            cmdDataType.GetProperty("JournalData", BindingFlags.Public | BindingFlags.Instance)
                ?.SetValue(cmdData, journalData);

            MethodInfo executeMethod = dynamoRevitType.GetMethod(
                    "ExecuteCommand",
                    BindingFlags.Public | BindingFlags.Instance,
                    binder: null,
                    types: [cmdDataType],
                    modifiers: null)
                ?? throw new InvalidOperationException($"{DynamoRevitTypeName}.ExecuteCommand was not found.");

            StreamLog.Info(Module, $"Dynamo run starting | '{displayName}' | path=\"{scriptPath}\"", runId);
            object? resultObj = executeMethod.Invoke(dynamoRevit, [cmdData]);
            stopwatch.Stop();

            bool succeeded = resultObj is Result.Succeeded or null;
            object? dynamoModel = TryGetRevitDynamoModel(dynamoRevitType);
            IReadOnlyList<DynamoEvaluatedOutput> outputs =
                DynamoOutputFormatter.CaptureEvaluatedOutputs(dynamoModel, declaredOutputs, runId);
            IReadOnlyList<string> rawWarnings =
                DynamoOutputFormatter.CaptureNodeWarnings(dynamoModel);

            string? errorMessage = succeeded
                ? null
                : $"Dynamo returned {resultObj} for '{displayName}'.";

            StreamLog.Info(
                Module,
                string.Format(CultureInfo.InvariantCulture,
                    "Dynamo run finished | '{0}' | {1:0.00}s | succeeded={2} | warnings={3} | outputs={4}",
                    displayName, stopwatch.Elapsed.TotalSeconds, succeeded, rawWarnings.Count, outputs.Count),
                runId);

            return new DynamoRunResult(
                succeeded,
                displayName,
                stopwatch.Elapsed,
                outputs,
                DynamoRunResult.GroupWarnings(rawWarnings),
                errorMessage,
                preflightIssues);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            Exception root = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
            StreamLog.Error(Module, $"Dynamo execution failed for '{displayName}'.", root, runId, notifyEditor: false);
            return new DynamoRunResult(
                succeeded: false,
                displayName,
                stopwatch.Elapsed,
                [],
                [],
                errorMessage: $"Dynamo failed for '{displayName}': {root.Message}",
                preflightIssues: preflightIssues);
        }
    }

    public static bool TryOpenInEditor(
        UIApplication uiApp,
        string scriptPath,
        string displayName,
        string runId,
        out string message)
    {
        ArgumentNullException.ThrowIfNull(uiApp);
        message = string.Empty;

        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            message = $"Dynamo script not found: '{scriptPath}'.";
            StreamLog.Warn(Module, message, null, runId);
            return false;
        }

        try
        {
            (Type dynamoRevitType, Type cmdDataType) = ResolveDynamoTypes(uiApp.Application.VersionNumber);
            object dynamoRevit = Activator.CreateInstance(dynamoRevitType)
                ?? throw new InvalidOperationException($"Could not instantiate {DynamoRevitTypeName}.");
            object cmdData = Activator.CreateInstance(cmdDataType)
                ?? throw new InvalidOperationException($"Could not instantiate {CommandDataTypeName}.");

            cmdDataType.GetProperty("Application", BindingFlags.Public | BindingFlags.Instance)
                ?.SetValue(cmdData, uiApp);

            var journalData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["dynShowUI"] = "true",
                ["dynAutomation"] = "false",
                ["dynPath"] = scriptPath,
                ["dynPathExecute"] = "false",
                ["dynForceManualRun"] = "true",
            };
            cmdDataType.GetProperty("JournalData", BindingFlags.Public | BindingFlags.Instance)
                ?.SetValue(cmdData, journalData);

            MethodInfo executeMethod = dynamoRevitType.GetMethod(
                    "ExecuteCommand",
                    BindingFlags.Public | BindingFlags.Instance,
                    binder: null,
                    types: [cmdDataType],
                    modifiers: null)
                ?? throw new InvalidOperationException($"{DynamoRevitTypeName}.ExecuteCommand was not found.");

            executeMethod.Invoke(dynamoRevit, [cmdData]);

            // Ensure the requested .dyn file is actually loaded even if Dynamo was already open.
            EnsureGraphOpenedInEditor(dynamoRevitType, scriptPath);

            message = $"Opened '{Path.GetFileName(scriptPath)}' in Dynamo.";
            StreamLog.Info(Module, message, runId);
            return true;
        }
        catch (Exception ex)
        {
            Exception root = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
            StreamLog.Error(Module, $"Failed to open '{displayName}' in Dynamo editor.", root, runId, notifyEditor: false);
            message = $"Could not open '{displayName}' in Dynamo: {root.Message}";
            return false;
        }
    }

    private static (Type DynamoRevitType, Type CommandDataType) ResolveDynamoTypes(string revitVersionNumber)
    {
        Assembly? asm = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => string.Equals(a.GetName().Name, DynamoAssemblyName, StringComparison.OrdinalIgnoreCase));

        if (asm == null)
        {
            string candidate = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Autodesk",
                $"Revit {revitVersionNumber}",
                "AddIns",
                "DynamoForRevit",
                "Revit",
                $"{DynamoAssemblyName}.dll");

            if (File.Exists(candidate))
                asm = Assembly.LoadFrom(candidate);
        }

        if (asm == null)
            throw new InvalidOperationException($"Dynamo for Revit ({DynamoAssemblyName}.dll) is not loaded or installed.");

        Type dynamoRevitType = asm.GetType(DynamoRevitTypeName, throwOnError: true)!;
        Type cmdDataType = asm.GetType(CommandDataTypeName, throwOnError: true)!;
        return (dynamoRevitType, cmdDataType);
    }

    private static void EnsureGraphOpenedInEditor(Type dynamoRevitType, string scriptPath)
    {
        try
        {
            object? dynamoModel = TryGetRevitDynamoModel(dynamoRevitType);
            if (dynamoModel == null)
                return;

            object? workspace = dynamoModel.GetType()
                .GetProperty("CurrentWorkspace", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(dynamoModel);
            string? currentFile = workspace?.GetType()
                .GetProperty("FileName", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(workspace) as string;

            if (!string.IsNullOrWhiteSpace(currentFile) &&
                string.Equals(Path.GetFullPath(currentFile), Path.GetFullPath(scriptPath), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            MethodInfo? openTwoArg = dynamoModel.GetType().GetMethod(
                "OpenFileFromPath",
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: [typeof(string), typeof(bool)],
                modifiers: null);
            if (openTwoArg == null)
                return;

            void OpenAction()
            {
                try
                {
                    openTwoArg.Invoke(dynamoModel, [scriptPath, true]);
                }
                catch (Exception ex)
                {
                    StreamLog.Warn(Module, $"Could not invoke OpenFileFromPath for '{scriptPath}'.", ex);
                }
            }

            Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null)
                dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, OpenAction);
            else
                OpenAction();
        }
        catch (Exception ex)
        {
            StreamLog.Warn(Module, "EnsureGraphOpenedInEditor check failed.", ex);
        }
    }

    private static object? TryGetRevitDynamoModel(Type dynamoRevitType)
    {
        try
        {
            return dynamoRevitType.GetProperty("RevitDynamoModel", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        }
        catch
        {
            return null;
        }
    }
}
