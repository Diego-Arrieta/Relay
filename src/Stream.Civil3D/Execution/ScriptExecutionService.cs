using System.Diagnostics;
using System.Windows.Input;
using Autodesk.AutoCAD.ApplicationServices;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.UI.ViewModels;
using Stream.UI.Views;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using AcadUiApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Stream.Core.Execution;

public static class ScriptExecutionService
{
    private const string ExecuteModule = "Execute";
    private const int DynamoTimeoutSeconds = 20;

    public static void ExecuteButton(
        StreamButton button,
        StreamConfigStore store,
        StreamConfig config,
        bool isDarkTheme,
        ModifierKeys modifiers = ModifierKeys.None)
    {
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(config);

        string displayName = button.Title.Replace('\n', ' ').Trim();
        using OperationScope scope = StreamLog.BeginOperation(
            "Execute",
            $"{button.ScriptType}:{displayName}",
            $"path=\"{button.ScriptPath}\"");

        Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (doc == null)
        {
            scope.Warn("No active document.");
            return;
        }

        try
        {
            RibbonClickAction action = RibbonClickResolver.Resolve(modifiers, button.ScriptType);
            if (action == RibbonClickAction.OpenFolder)
            {
                OpenScriptFolder(doc, button, displayName, scope);
                return;
            }

            if (action == RibbonClickAction.OpenScriptFile)
            {
                OpenScriptFileWithShell(doc, button, displayName, scope);
                return;
            }

            if (action == RibbonClickAction.OpenInDynamo)
            {
                DispatchOpenInDynamo(doc, button, store, config, displayName, scope);
                return;
            }

            switch (button.ScriptType)
            {
                case ScriptKind.Dynamo:
                    ExecuteDynamo(doc, button, store, config, isDarkTheme, scope);
                    break;

                case ScriptKind.AutoLisp:
                    ExecuteFileScript(
                        doc,
                        button,
                        () => ScriptCommandBuilder.BuildAutoLispCommand(button.ScriptPath, button.LispEntryCommand),
                        monitoredCommand: null,
                        restoreFilediaAfter: false,
                        store, config, scope);
                    break;

                case ScriptKind.AutoCadScript:
                    ExecuteFileScript(
                        doc,
                        button,
                        () =>
                        {
                            int prev = ReadFiledia();
                            return ScriptCommandBuilder.BuildAutoCadScriptCommand(button.ScriptPath, prev);
                        },
                        monitoredCommand: "SCRIPT",
                        restoreFilediaAfter: true,
                        store, config, scope);
                    break;

                case ScriptKind.DotNetDll:
                    bool alreadyLoaded = IsAssemblyLoadedFromPath(button.ScriptPath);
                    bool runEntryOnly = alreadyLoaded && !string.IsNullOrWhiteSpace(button.DllEntryCommand);
                    ExecuteFileScript(
                        doc,
                        button,
                        () =>
                        {
                            int prev = ReadFiledia();
                            return ScriptCommandBuilder.BuildNetLoadCommand(
                                button.ScriptPath,
                                button.DllEntryCommand,
                                prev,
                                alreadyLoaded);
                        },
                        monitoredCommand: runEntryOnly ? null : "NETLOAD",
                        restoreFilediaAfter: !runEntryOnly,
                        store, config, scope);
                    break;

                case ScriptKind.Command:
                    string cmd = ScriptCommandBuilder.BuildRawCommand(button.ScriptPath);
                    if (string.IsNullOrWhiteSpace(cmd))
                    {
                        WarnUser(doc, $"Button '{displayName}' has no command configured.");
                        scope.Warn("Empty command string.");
                        return;
                    }

                    StreamLog.Info(ExecuteModule, $"Dispatching raw command: \"{ExecutionDiagnosticsFormat.EscapeForLog(cmd)}\"", scope.RunId);
                    WarnUser(doc, $"Running command '{cmd.Trim()}'...");
                    doc.SendStringToExecute(cmd, true, false, true);
                    RecordRun(button, store, config, "Dispatched");
                    scope.Complete("Command sent");
                    break;
            }
        }
        catch (Exception ex)
        {
            RecordRun(button, store, config, $"Error: {ex.Message}");
            scope.Fail(ex, $"Failed to run '{displayName}'", notifyEditor: true);
        }
    }

    private static void ExecuteDynamo(
        Document doc,
        StreamButton button,
        StreamConfigStore store,
        StreamConfig config,
        bool isDarkTheme,
        OperationScope scope)
    {
        string displayName = button.Title.Replace('\n', ' ').Trim();
        string mode = button.DynamoExecutionMode.ToString();

        if (button.DynamoExecutionMode == DynamoExecutionMode.OpenInPlayer)
        {
            string playerCommand = ScriptCommandBuilder.BuildDynamoPlayerCommand();
            StreamLog.Info(ExecuteModule, $"Dispatching Dynamo Player command: \"{ExecutionDiagnosticsFormat.EscapeForLog(playerCommand)}\"", scope.RunId);
            doc.SendStringToExecute(playerCommand, true, false, true);
            WarnUser(doc, $"Opening Dynamo Player for '{button.ScriptPath}'.");
            RecordRun(button, store, config, "Opened Player");
            scope.Complete("Launched Dynamo Player");
            return;
        }

        if (button.DynamoExecutionMode == DynamoExecutionMode.OpenInDynamo)
        {
            DispatchOpenInDynamo(doc, button, store, config, displayName, scope);
            return;
        }

        if (string.IsNullOrWhiteSpace(button.ScriptPath) || !File.Exists(button.ScriptPath))
        {
            WarnUser(doc, $"Dynamo script not found: '{button.ScriptPath}'.");
            RecordRun(button, store, config, "Missing file");
            scope.Warn("Script file not found.");
            return;
        }

        string sourceDynPath = SafeGetFullPath(button.ScriptPath);
        string targetDynPath = sourceDynPath;

        // Parse the graph in both AutoDetectInputs and SilentRun so the log always explains
        // whether the graph has inputs and whether they were shown or silently ignored.
        DynamoGraphInfo? graphInfo = null;
        try
        {
            graphInfo = DynamoGraphParser.ParseFile(sourceDynPath);
            StreamLog.Info(
                ExecuteModule,
                $"Graph parsed | name=\"{graphInfo.Name}\" | inputs={graphInfo.Inputs.Count} | editable={graphInfo.Inputs.Count(i => i.IsEditable)} | mode={mode}",
                scope.RunId);
        }
        catch (Exception ex)
        {
            StreamLog.Warn(ExecuteModule, $"Could not parse inputs from '{sourceDynPath}'; continuing without input detection.", ex, scope.RunId);
        }

        if (button.DynamoExecutionMode == DynamoExecutionMode.SilentRun)
        {
            if (graphInfo != null && graphInfo.Inputs.Count > 0)
            {
                string warning =
                    $"Graph '{graphInfo.Name}' has {graphInfo.Inputs.Count} input(s) but the button is set to SilentRun; inputs are ignored. " +
                    "Change 'Dynamo Execution Mode' to AutoDetectInputs in Stream Manager (STREAM) to be prompted.";
                StreamLog.Warn(ExecuteModule, warning, null, scope.RunId);
                WarnUser(doc, warning);
            }
        }
        else if (button.DynamoExecutionMode == DynamoExecutionMode.AutoDetectInputs &&
                 graphInfo != null &&
                 graphInfo.Inputs.Count > 0)
        {
            // Hand the interactive dialog (viewport picking, live DWG dropdowns, and execution)
            // into AutoCAD Document Command Context via STREAMRUNINPUTS so GetEntity/GetSelection/GetPoint
            // and AcDynamoRuntime work reliably from both the Ribbon and the Manager window.
            DynamoInteractiveRunQueue.Enqueue(new DynamoInteractiveRunRequest(
                button,
                sourceDynPath,
                displayName,
                store,
                config,
                isDarkTheme,
                scope.RunId));

            StreamLog.Info(
                ExecuteModule,
                $"Queued STREAMRUNINPUTS | inputs={graphInfo.Inputs.Count} | interactive={graphInfo.Inputs.Count(i => i.IsInteractiveHostSelection)}",
                scope.RunId);

            doc.SendStringToExecute("_.STREAMRUNINPUTS ", true, false, true);
            scope.Complete("Dispatched interactive input session via STREAMRUNINPUTS");
            return;
        }

        LogDynamoPreflight(sourceDynPath, targetDynPath, mode, scope);
        DispatchDynamoRunCommand(doc, button, store, config, targetDynPath, displayName, scope.RunId);
        scope.Complete($"Dispatched '{Path.GetFileName(targetDynPath)}' via STREAMRUNDYN (AcDynamoRuntime)");
    }

    /// <summary>
    /// Runs the interactive Dynamo input dialog inside AutoCAD Document Command Context, supporting
    /// inline viewport picking (Select Object / Select Objects / Pick Point) via a clean close-pick-reopen
    /// loop, live DWG dropdown refresh, and immediate AcDynamoRuntime execution.
    /// </summary>
    public static void RunInteractiveDynamoInCommandContext(Document doc, DynamoInteractiveRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(request);

        StreamButton button = request.Button;
        string mode = button.DynamoExecutionMode.ToString();

        using OperationScope scope = StreamLog.BeginOperation(
            ExecuteModule,
            $"InteractiveDynamo:{request.DisplayName}",
            $"path=\"{request.SourceDynPath}\"");

        if (string.IsNullOrWhiteSpace(request.SourceDynPath) || !File.Exists(request.SourceDynPath))
        {
            WarnUser(doc, $"Dynamo script not found: '{request.SourceDynPath}'.");
            RecordRun(button, request.Store, request.Config, "Missing file");
            scope.Warn("Script file not found.");
            return;
        }

        DynamoGraphInfo graphInfo;
        try
        {
            graphInfo = DynamoGraphParser.ParseFile(request.SourceDynPath);
        }
        catch (Exception ex)
        {
            RecordRun(button, request.Store, request.Config, $"Error: {ex.Message}");
            scope.Fail(ex, $"Could not parse '{request.SourceDynPath}'", notifyEditor: true);
            return;
        }

        var interactor = new AutoCadDynamoHostInteractor(doc);
        DynamoEnvironmentSnapshot env = DynamoPreflightAnalyzer.ProbeLocalEnvironment(
            AcDynamoScriptRunner.TryGetDynamoVersion());
        IReadOnlyList<DynamoPreflightIssue> preflightIssues = DynamoPreflightAnalyzer.Analyze(graphInfo, env);
        foreach (DynamoPreflightIssue issue in preflightIssues)
        {
            StreamLog.Warn(ExecuteModule, $"Preflight: {issue.Title} — {issue.Detail}", null, scope.RunId);
        }

        var vm = new DynamoInputsViewModel(
            button.Title,
            graphInfo,
            button.LastInputOverrides,
            button.SaveLastInputValues,
            button.CloseAfterRun,
            interactor,
            preflightIssues);

        double? lastLeft = null;
        double? lastTop = null;
        int runsDispatched = 0;

        while (true)
        {
            var dlg = new DynamoInputsWindow(button, vm, request.IsDarkTheme);
            if (lastLeft.HasValue && lastTop.HasValue)
            {
                dlg.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
                dlg.Left = lastLeft.Value;
                dlg.Top = lastTop.Value;
            }

            AcadUiApp.ShowModalWindow(dlg);
            if (double.IsFinite(dlg.Left) && double.IsFinite(dlg.Top))
            {
                lastLeft = dlg.Left;
                lastTop = dlg.Top;
            }

            if (dlg.SelectedAction == DynamoInputsDialogAction.PickFromHost && dlg.PendingPickItem is { } pickItem)
            {
                HostSelectionResult pickResult = pickItem.Kind switch
                {
                    DynamoInputKind.SelectObject => interactor.PickSingleObject(pickItem.Name),
                    DynamoInputKind.SelectObjects => interactor.PickMultipleObjects(pickItem.Name),
                    DynamoInputKind.PickPoint => interactor.PickPoint(pickItem.Name),
                    _ => HostSelectionResult.Empty,
                };

                if (pickResult.Succeeded)
                {
                    pickItem.ApplyHostPick(pickResult);
                    StreamLog.Info(
                        ExecuteModule,
                        $"Picked '{pickItem.Name}' ({pickItem.Kind}) -> {pickItem.SelectionSummary}",
                        scope.RunId);
                }

                continue;
            }

            if (dlg.SelectedAction == DynamoInputsDialogAction.OpenInPlayer)
            {
                button.SaveLastInputValues = vm.SaveLastInputValues;
                button.CloseAfterRun = vm.CloseAfterRun;
                TrySaveConfig(request.Store, request.Config);

                string playerCommand = ScriptCommandBuilder.BuildDynamoPlayerCommand();
                StreamLog.Info(ExecuteModule, $"Dispatching Dynamo Player command: \"{ExecutionDiagnosticsFormat.EscapeForLog(playerCommand)}\"", scope.RunId);
                doc.SendStringToExecute(playerCommand, true, false, true);
                RecordRun(button, request.Store, request.Config, "Opened Player");
                scope.Complete("Launched Dynamo Player from input dialog");
                return;
            }

            if (dlg.SelectedAction == DynamoInputsDialogAction.Run)
            {
                Dictionary<string, string> overrides = vm.CollectOverrides();
                Dictionary<string, string> persistable = vm.CollectPersistableOverrides();
                Dictionary<string, IReadOnlyList<string>> refreshedChoices = vm.CollectRefreshedChoices();

                button.SaveLastInputValues = vm.SaveLastInputValues;
                button.CloseAfterRun = vm.CloseAfterRun;
                if (vm.SaveLastInputValues)
                    button.LastInputOverrides = persistable;

                StreamLog.Info(
                    ExecuteModule,
                    $"Input overrides ({overrides.Count}): {ExecutionDiagnosticsFormat.FormatOverrides(graphInfo, overrides)}",
                    scope.RunId);

                string runTarget = request.SourceDynPath;
                if (overrides.Count > 0 || refreshedChoices.Count > 0)
                {
                    request.Store.Paths.CleanupStaleTempRuns(TimeSpan.FromHours(12));
                    runTarget = DynamoGraphPatcher.WritePatchedTempCopy(
                        request.SourceDynPath,
                        overrides,
                        request.Store.Paths.TempRunsDirectory,
                        refreshedChoices);
                    StreamLog.Info(ExecuteModule, $"Patched temp graph written: \"{runTarget}\"", scope.RunId);
                }

                TrySaveConfig(request.Store, request.Config);
                LogDynamoPreflight(request.SourceDynPath, runTarget, mode, scope);

                bool usedFallback = false;
                DynamoRunResult? runResult = null;
                try
                {
                    runResult = AcDynamoScriptRunner.RunDetailed(
                        runTarget,
                        request.DisplayName,
                        scope.RunId,
                        graphInfo.Outputs,
                        preflightIssues);
                    string editorMsg = runResult.ToEditorMessage();
                    if (!string.IsNullOrWhiteSpace(editorMsg))
                        WarnUser(doc, editorMsg);
                    RecordRun(button, request.Store, request.Config, runResult.StatusLabel);
                }
                catch (Exception ex)
                {
                    usedFallback = true;
                    StreamLog.Warn(ExecuteModule, "AcDynamo runtime API not available; falling back to command-queue dispatch.", ex, scope.RunId);
                    DispatchDynamoViaCommandQueue(doc, runTarget, request.DisplayName, scope.RunId);
                    WarnUser(doc, $"Dynamo runtime API unavailable; '{request.DisplayName}' dispatched through the command queue (fallback).");
                    RecordRun(button, request.Store, request.Config, "Dispatched (fallback)");
                }

                if (runResult != null)
                    ShowRunSummaryIfNeeded(runResult, request.IsDarkTheme);

                runsDispatched++;
                if (vm.CloseAfterRun || usedFallback)
                {
                    scope.Complete(usedFallback
                        ? $"Dispatched '{Path.GetFileName(runTarget)}' via fallback"
                        : runsDispatched == 1
                            ? $"Executed '{Path.GetFileName(runTarget)}' via AcDynamoRuntime"
                            : $"Executed {runsDispatched} runs via AcDynamoRuntime");
                    return;
                }

                continue;
            }

            // Cancelled
            button.SaveLastInputValues = vm.SaveLastInputValues;
            button.CloseAfterRun = vm.CloseAfterRun;
            TrySaveConfig(request.Store, request.Config);

            if (runsDispatched > 0)
                scope.Complete($"Executed {runsDispatched} run(s) from the input dialog");
            else
                scope.Cancel("User cancelled input dialog.");
            return;
        }
    }

    public static void ShowRunSummaryIfNeeded(DynamoRunResult result, bool isDarkTheme)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.ShouldShowSummaryDialog)
            return;

        try
        {
            var summaryDlg = new DynamoRunSummaryWindow(result, isDarkTheme);
            AcadUiApp.ShowModalWindow(summaryDlg);
        }
        catch (Exception ex)
        {
            StreamLog.Warn(ExecuteModule, "Could not show Dynamo run summary window.", ex);
        }
    }

    private static void OpenScriptFolder(Document doc, StreamButton button, string displayName, OperationScope scope)
    {
        if (button.ScriptType == ScriptKind.Command)
        {
            WarnUser(doc, $"'{displayName}' is a direct command and has no folder to open.");
            scope.Warn("Command button has no script folder.");
            return;
        }

        string expanded = string.IsNullOrWhiteSpace(button.ScriptPath)
            ? string.Empty
            : SafeGetFullPath(Environment.ExpandEnvironmentVariables(button.ScriptPath.Trim()));

        bool fileExists = !string.IsNullOrEmpty(expanded) && File.Exists(expanded);
        string? candidateDir = fileExists
            ? Path.GetDirectoryName(expanded)
            : (string.IsNullOrEmpty(expanded) ? null : (Directory.Exists(expanded) ? expanded : Path.GetDirectoryName(expanded)));
        bool dirExists = !string.IsNullOrEmpty(candidateDir) && Directory.Exists(candidateDir);

        string? args = RibbonClickResolver.BuildExplorerArguments(
            fileExists ? expanded : candidateDir,
            fileExists,
            dirExists,
            out string? targetDir);

        if (args == null)
        {
            WarnUser(doc, $"Path not found for '{displayName}': '{button.ScriptPath}'.");
            scope.Warn("Script path and parent folder not found.");
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        StreamLog.Info(ExecuteModule, $"Opened Explorer | args={args}", scope.RunId);
        scope.Complete($"Opened folder '{targetDir}'");
    }

    private static void OpenScriptFileWithShell(Document doc, StreamButton button, string displayName, OperationScope scope)
    {
        string expanded = string.IsNullOrWhiteSpace(button.ScriptPath)
            ? string.Empty
            : SafeGetFullPath(Environment.ExpandEnvironmentVariables(button.ScriptPath.Trim()));

        if (string.IsNullOrEmpty(expanded) || !File.Exists(expanded))
        {
            WarnUser(doc, $"Script file not found for '{displayName}': '{button.ScriptPath}'.");
            scope.Warn("Script file not found.");
            return;
        }

        Process.Start(new ProcessStartInfo(expanded) { UseShellExecute = true });
        StreamLog.Info(ExecuteModule, $"Opened script file in default editor | path=\"{expanded}\"", scope.RunId);
        scope.Complete($"Opened '{Path.GetFileName(expanded)}'");
    }

    private static void DispatchOpenInDynamo(
        Document doc,
        StreamButton button,
        StreamConfigStore store,
        StreamConfig config,
        string displayName,
        OperationScope scope)
    {
        string expanded = string.IsNullOrWhiteSpace(button.ScriptPath)
            ? string.Empty
            : SafeGetFullPath(Environment.ExpandEnvironmentVariables(button.ScriptPath.Trim()));

        if (string.IsNullOrEmpty(expanded) || !File.Exists(expanded))
        {
            WarnUser(doc, $"Dynamo script not found: '{button.ScriptPath}'.");
            scope.Warn("Dynamo script file not found.");
            return;
        }

        DynamoOpenRequestQueue.Enqueue(new DynamoOpenRequest(expanded, displayName, scope.RunId));
        StreamLog.Info(ExecuteModule, $"Queued STREAMOPENDYN | path=\"{expanded}\"", scope.RunId);
        WarnUser(doc, $"Opening '{Path.GetFileName(expanded)}' in Dynamo...");
        doc.SendStringToExecute("_.STREAMOPENDYN ", true, false, true);
        RecordRun(button, store, config, "Opened Dynamo");
        scope.Complete($"Queued open in Dynamo: '{Path.GetFileName(expanded)}'");
    }

    private static void DispatchDynamoRunCommand(
        Document doc,
        StreamButton button,
        StreamConfigStore store,
        StreamConfig config,
        string targetPath,
        string displayName,
        string runId)
    {
        // AECCRUNDYNAMOSCRIPT in Civil 3D 2026 always shows a file prompt and never reads a
        // command-line path, so Stream hands the run to the STREAMRUNDYN command, which calls the
        // same AcDynamoRuntime API the native command uses to execute the chosen graph.
        DynamoRunRequestQueue.Enqueue(new DynamoRunRequest(targetPath, displayName, runId));
        StreamLog.Info(
            ExecuteModule,
            $"Queued STREAMRUNDYN (AcDynamoRuntime API) | target=\"{targetPath}\"",
            runId);

        WarnUser(doc, $"Running Dynamo '{Path.GetFileName(targetPath)}'...");
        doc.SendStringToExecute("_.STREAMRUNDYN ", true, false, true);
        RecordRun(button, store, config, "Dispatched");
    }

    private static void TrySaveConfig(StreamConfigStore store, StreamConfig config)
    {
        try
        {
            store.Save(config);
        }
        catch (Exception ex)
        {
            StreamLog.Warn(ExecuteModule, "Could not persist config.", ex);
        }
    }

    /// <summary>
    /// Fallback for environments where the AcDynamo runtime API is unavailable: dispatches the
    /// legacy FILEDIA + AECCRUNDYNAMOSCRIPT command-queue sequence and watches its outcome.
    /// </summary>
    internal static void DispatchDynamoViaCommandQueue(Document doc, string targetDynPath, string displayName, string runId)
    {
        int prevFiledia = ReadFiledia();
        string command = ScriptCommandBuilder.BuildDynamoRunCommand(targetDynPath, prevFiledia);
        StreamLog.Info(
            ExecuteModule,
            $"Fallback dispatch via command queue | FILEDIA={prevFiledia} | \"{ExecutionDiagnosticsFormat.EscapeForLog(command)}\"",
            runId);

        CommandExecutionMonitor.Watch(
            doc,
            "AECCRUNDYNAMOSCRIPT",
            displayName,
            runId,
            originalFiledia: prevFiledia,
            timeoutSeconds: DynamoTimeoutSeconds);

        doc.SendStringToExecute(command, true, false, true);
    }

    private static void LogDynamoPreflight(
        string sourceDynPath,
        string targetDynPath,
        string mode,
        OperationScope scope)
    {
        try
        {
            string fileInfo;
            try
            {
                var fi = new FileInfo(targetDynPath);
                fileInfo = fi.Exists
                    ? $"size={fi.Length} bytes | modified={fi.LastWriteTime:yyyy-MM-dd HH:mm:ss}"
                    : "target file not found";
            }
            catch (Exception ex)
            {
                fileInfo = $"file info unavailable: {ex.Message}";
            }

            StreamLog.Info(
                ExecuteModule,
                $"Dynamo preflight | mode={mode} | source=\"{sourceDynPath}\" | target=\"{targetDynPath}\" | {fileInfo}",
                scope.RunId);

            IReadOnlyList<string> dynamoAssemblies = DynamoRuntimeProbe.GetLoadedDynamoAssemblies();
            if (dynamoAssemblies.Count == 0)
            {
                StreamLog.Warn(
                    ExecuteModule,
                    "Dynamo runtime is NOT loaded in this AutoCAD session (no Dynamo assemblies found). AECCRUNDYNAMOSCRIPT may be an unknown command: open the Dynamo editor (DYNAMO) or Dynamo Player once, then retry.",
                    null,
                    scope.RunId);
            }
            else
            {
                StreamLog.Info(ExecuteModule, $"Dynamo runtime assemblies loaded: {string.Join(", ", dynamoAssemblies)}", scope.RunId);
            }
        }
        catch (Exception ex)
        {
            StreamLog.Warn(ExecuteModule, "Dynamo preflight diagnostics failed.", ex, scope.RunId);
        }
    }

    private static void ExecuteFileScript(
        Document doc,
        StreamButton button,
        Func<string> commandFactory,
        string? monitoredCommand,
        bool restoreFilediaAfter,
        StreamConfigStore store,
        StreamConfig config,
        OperationScope scope)
    {
        string displayName = button.Title.Replace('\n', ' ').Trim();

        if (string.IsNullOrWhiteSpace(button.ScriptPath) || !File.Exists(button.ScriptPath))
        {
            WarnUser(doc, $"Script file not found: '{button.ScriptPath}'.");
            RecordRun(button, store, config, "Missing file");
            scope.Warn("Script file not found.");
            return;
        }

        int prevFiledia = ReadFiledia();
        string command = commandFactory();
        StreamLog.Info(
            ExecuteModule,
            $"FILEDIA={prevFiledia} | sending to command queue: \"{ExecutionDiagnosticsFormat.EscapeForLog(command)}\"",
            scope.RunId);

        if (!string.IsNullOrWhiteSpace(monitoredCommand))
        {
            CommandExecutionMonitor.Watch(
                doc,
                monitoredCommand,
                displayName,
                scope.RunId,
                originalFiledia: restoreFilediaAfter ? prevFiledia : 1,
                timeoutSeconds: DynamoTimeoutSeconds);
        }

        WarnUser(doc, $"Running '{Path.GetFileName(button.ScriptPath)}'...");
        doc.SendStringToExecute(command, true, false, true);
        RecordRun(button, store, config, "Dispatched");
        scope.Complete($"Dispatched '{Path.GetFileName(button.ScriptPath)}'");
    }

    private static void RecordRun(StreamButton button, StreamConfigStore store, StreamConfig config, string status)
    {
        try
        {
            button.RunCount++;
            button.LastRunUtc = DateTime.UtcNow;
            button.LastRunStatus = status;
            store.Save(config);
        }
        catch (Exception ex)
        {
            StreamLog.Warn(ExecuteModule, "Could not persist run metadata.", ex);
        }
    }

    private static bool IsAssemblyLoadedFromPath(string dllPath)
    {
        if (string.IsNullOrWhiteSpace(dllPath))
            return false;

        string target;
        try { target = Path.GetFullPath(dllPath); }
        catch { return false; }

        foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                if (!string.IsNullOrEmpty(asm.Location) &&
                    string.Equals(Path.GetFullPath(asm.Location), target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch
            {
                // Dynamic assemblies throw NotSupportedException on Location.
            }
        }

        return false;
    }

    private static int ReadFiledia()
    {
        try
        {
            object? val = AcadUiApp.GetSystemVariable("FILEDIA");
            if (val != null && int.TryParse(val.ToString(), out int parsed))
                return parsed == 0 ? 0 : 1;
        }
        catch
        {
            // Default to 1.
        }

        return 1;
    }

    private static void WarnUser(Document doc, string message)
    {
        try
        {
            doc.Editor.WriteMessage($"\n[Stream] {message}");
        }
        catch
        {
            // Ignore editor issues.
        }
    }

    private static string SafeGetFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));
        }
        catch
        {
            return path;
        }
    }

}
