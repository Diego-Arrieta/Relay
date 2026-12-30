using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Autodesk.Revit.UI;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.UI.ViewModels;
using Stream.UI.Views;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace Stream.Revit.Execution;

public static class RevitScriptExecutionService
{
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
            "RevitExecute",
            $"{button.ScriptType}:{displayName}",
            $"path=\"{button.ScriptPath}\"");

        try
        {
            RibbonClickAction action = RibbonClickResolver.Resolve(modifiers, button.ScriptType);
            if (action == RibbonClickAction.OpenFolder)
            {
                OpenScriptFolder(button.ScriptPath, displayName);
                scope.Complete("Opened folder");
                return;
            }

            if (action == RibbonClickAction.OpenInDynamo)
            {
                RevitAppEntry.EventHandler.Enqueue(uiApp =>
                {
                    if (!RevitDynamoScriptRunner.TryOpenInEditor(uiApp, button.ScriptPath, displayName, scope.RunId, out string msg))
                        TaskDialog.Show("Stream", msg);
                });
                scope.Complete("Queued OpenInDynamo");
                return;
            }

            switch (button.ScriptType)
            {
                case ScriptKind.Dynamo:
                    QueueDynamoExecution(button, store, config, isDarkTheme, scope.RunId);
                    break;

                case ScriptKind.Command:
                    QueueRevitCommand(button.ScriptPath, displayName);
                    break;

                case ScriptKind.DotNetDll:
                    RevitAppEntry.EventHandler.Enqueue(uiApp =>
                    {
                        bool ok = RevitDllCommandRunner.Execute(
                            uiApp,
                            button.ScriptPath,
                            button.DllEntryCommand,
                            displayName,
                            scope.RunId);
                        RecordRun(button, store, config, ok ? "OK" : "Error");
                    });
                    break;

                default:
                    TaskDialog.Show("Stream", $"Script type '{button.ScriptType}' is not supported in Revit.");
                    break;
            }

            scope.Complete("Queued");
        }
        catch (Exception ex)
        {
            scope.Fail(ex, $"Failed to execute '{displayName}'", notifyEditor: false);
            TaskDialog.Show("Stream", $"Failed to execute '{displayName}':\n{ex.Message}");
        }
    }

    private static void QueueDynamoExecution(
        StreamButton button,
        StreamConfigStore store,
        StreamConfig config,
        bool isDarkTheme,
        string runId)
    {
        string displayName = button.Title.Replace('\n', ' ').Trim();

        if (!File.Exists(button.ScriptPath))
        {
            TaskDialog.Show("Stream", $"Dynamo script not found:\n{button.ScriptPath}");
            return;
        }

        switch (button.DynamoExecutionMode)
        {
            case DynamoExecutionMode.OpenInPlayer:
                RevitAppEntry.EventHandler.Enqueue(PostDynamoPlayer);
                return;

            case DynamoExecutionMode.OpenInDynamo:
                RevitAppEntry.EventHandler.Enqueue(uiApp =>
                {
                    if (!RevitDynamoScriptRunner.TryOpenInEditor(uiApp, button.ScriptPath, displayName, runId, out string msg))
                        TaskDialog.Show("Stream", msg);
                });
                return;

            case DynamoExecutionMode.SilentRun:
                RevitAppEntry.EventHandler.Enqueue(uiApp => RunSilent(uiApp, button, store, config, isDarkTheme, runId));
                return;

            default:
                DynamoGraphInfo info;
                try
                {
                    info = DynamoGraphParser.ParseFile(button.ScriptPath);
                }
                catch (Exception ex)
                {
                    StreamLog.Warn("RevitExecute", "Could not parse .dyn inputs; falling back to silent run.", ex, runId);
                    RevitAppEntry.EventHandler.Enqueue(uiApp => RunSilent(uiApp, button, store, config, isDarkTheme, runId));
                    return;
                }

                if (!info.HasEditableInputs)
                {
                    RevitAppEntry.EventHandler.Enqueue(uiApp => RunSilent(uiApp, button, store, config, isDarkTheme, runId));
                    return;
                }

                RevitAppEntry.EventHandler.Enqueue(uiApp => RunInteractive(uiApp, button, info, store, config, isDarkTheme, runId));
                return;
        }
    }

    private static void RunSilent(
        UIApplication uiApp,
        StreamButton button,
        StreamConfigStore store,
        StreamConfig config,
        bool isDarkTheme,
        string runId)
    {
        string displayName = button.Title.Replace('\n', ' ').Trim();
        DynamoGraphInfo? info = null;
        IReadOnlyList<DynamoPreflightIssue> preflight = [];
        try
        {
            info = DynamoGraphParser.ParseFile(button.ScriptPath);
            DynamoEnvironmentSnapshot env = DynamoPreflightAnalyzer.ProbeLocalEnvironment(
                RevitDynamoScriptRunner.TryGetDynamoVersion(),
                hostKind: StreamHostKind.Revit);
            preflight = DynamoPreflightAnalyzer.Analyze(info, env);
        }
        catch { }

        DynamoRunResult result = RevitDynamoScriptRunner.RunDetailed(
            uiApp,
            button.ScriptPath,
            displayName,
            runId,
            info?.Outputs,
            preflight);

        RecordRun(button, store, config, result.Succeeded ? "OK" : "Error");
        ShowRunSummaryIfNeeded(uiApp, result, isDarkTheme);
    }

    private static void RunInteractive(
        UIApplication uiApp,
        StreamButton button,
        DynamoGraphInfo info,
        StreamConfigStore store,
        StreamConfig config,
        bool isDarkTheme,
        string runId)
    {
        UIDocument? uiDoc = uiApp.ActiveUIDocument;
        IDynamoHostInteractor? interactor = uiDoc != null ? new RevitDynamoHostInteractor(uiDoc) : null;
        DynamoEnvironmentSnapshot env = DynamoPreflightAnalyzer.ProbeLocalEnvironment(
            RevitDynamoScriptRunner.TryGetDynamoVersion(),
            hostKind: StreamHostKind.Revit);
        IReadOnlyList<DynamoPreflightIssue> preflight = DynamoPreflightAnalyzer.Analyze(info, env);

        var vm = new DynamoInputsViewModel(
            button.Title,
            info,
            button.SaveLastInputValues ? button.LastInputOverrides : null,
            button.SaveLastInputValues,
            button.CloseAfterRun,
            interactor,
            preflight);

        void ExecuteWithViewModel(DynamoInputsViewModel activeVm)
        {
            Dictionary<string, string> overrides = activeVm.CollectOverrides();
            Dictionary<string, IReadOnlyList<string>> updatedChoices = activeVm.CollectRefreshedChoices();

            button.SaveLastInputValues = activeVm.SaveLastInputValues;
            button.CloseAfterRun = activeVm.CloseAfterRun;
            if (activeVm.SaveLastInputValues)
            {
                button.LastInputOverrides = new Dictionary<string, string>(
                    activeVm.CollectPersistableOverrides(),
                    StringComparer.OrdinalIgnoreCase);
            }

            string tempPath = DynamoGraphPatcher.WritePatchedTempCopy(
                button.ScriptPath,
                overrides,
                store.Paths.TempRunsDirectory,
                updatedChoices);

            string displayName = button.Title.Replace('\n', ' ').Trim();
            DynamoRunResult result = RevitDynamoScriptRunner.RunDetailed(
                uiApp,
                tempPath,
                displayName,
                runId,
                info.Outputs,
                preflight);

            RecordRun(button, store, config, result.Succeeded ? "OK" : "Error");
            ShowRunSummaryIfNeeded(uiApp, result, isDarkTheme);
        }

        while (true)
        {
            var dlg = new DynamoInputsWindow(button, vm, isDarkTheme);
            SetOwner(dlg, uiApp.MainWindowHandle);
            bool? ok = dlg.ShowDialog();

            if (ok != true || dlg.SelectedAction == DynamoInputsDialogAction.Cancel)
                return;

            if (dlg.SelectedAction == DynamoInputsDialogAction.OpenInPlayer)
            {
                PostDynamoPlayer(uiApp);
                return;
            }

            if (dlg.SelectedAction == DynamoInputsDialogAction.PickFromHost && dlg.PendingPickItem != null)
            {
                if (interactor == null)
                {
                    TaskDialog.Show("Stream", "Open a Revit document before picking elements or points.");
                    continue;
                }

                DynamoInputItemViewModel item = dlg.PendingPickItem;
                string prompt = string.IsNullOrWhiteSpace(item.Name) ? "Select in Revit" : item.Name;
                HostSelectionResult picked = item.Kind switch
                {
                    DynamoInputKind.SelectObject => interactor.PickSingleObject(prompt),
                    DynamoInputKind.SelectObjects => interactor.PickMultipleObjects(prompt),
                    DynamoInputKind.PickPoint => interactor.PickPoint(prompt),
                    _ => HostSelectionResult.Cancel,
                };

                if (picked.Succeeded && !picked.Cancelled)
                    item.ApplyHostPick(picked);

                continue;
            }

            if (dlg.SelectedAction == DynamoInputsDialogAction.Run)
            {
                ExecuteWithViewModel(vm);
                if (vm.CloseAfterRun)
                    return;
            }
        }
    }

    private static void QueueRevitCommand(string commandText, string displayName)
    {
        if (string.IsNullOrWhiteSpace(commandText))
        {
            TaskDialog.Show("Stream", $"Button '{displayName}' has no Revit command configured.");
            return;
        }

        RevitAppEntry.EventHandler.Enqueue(uiApp =>
        {
            try
            {
                string trimmed = commandText.Trim();
                RevitCommandId? cmdId = null;

                if (Enum.TryParse<PostableCommand>(trimmed, ignoreCase: true, out PostableCommand postable))
                    cmdId = RevitCommandId.LookupPostableCommandId(postable);
                else
                    cmdId = RevitCommandId.LookupCommandId(trimmed);

                if (cmdId == null)
                {
                    TaskDialog.Show("Stream", $"Revit command not found: '{trimmed}'.");
                    return;
                }

                uiApp.PostCommand(cmdId);
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Stream", $"Could not invoke Revit command '{commandText}':\n{ex.Message}");
            }
        });
    }

    private static void PostDynamoPlayer(UIApplication uiApp)
    {
        try
        {
            RevitCommandId? cmdId = RevitCommandId.LookupCommandId("ID_PLAYLIST_DYNAMO");
            if (cmdId != null)
                uiApp.PostCommand(cmdId);
            else
                TaskDialog.Show("Stream", "Dynamo Player command ('ID_PLAYLIST_DYNAMO') was not found in this Revit version.");
        }
        catch (Exception ex)
        {
            TaskDialog.Show("Stream", $"Could not open Dynamo Player:\n{ex.Message}");
        }
    }

    private static void ShowRunSummaryIfNeeded(UIApplication uiApp, DynamoRunResult result, bool isDarkTheme)
    {
        if (!result.ShouldShowSummaryDialog)
            return;

        try
        {
            var summary = new DynamoRunSummaryWindow(result, isDarkTheme);
            SetOwner(summary, uiApp.MainWindowHandle);
            summary.ShowDialog();
        }
        catch (Exception ex)
        {
            StreamLog.Warn("RevitExecute", "Could not display DynamoRunSummaryWindow.", ex);
        }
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
        catch
        {
            // Non-fatal.
        }
    }

    private static void OpenScriptFolder(string scriptPath, string displayName)
    {
        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            TaskDialog.Show("Stream", $"File not found for '{displayName}':\n{scriptPath}");
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{scriptPath}\"") { UseShellExecute = true });
    }

    private static void SetOwner(Window window, IntPtr mainWindowHandle)
    {
        try
        {
            if (mainWindowHandle != IntPtr.Zero)
                new WindowInteropHelper(window).Owner = mainWindowHandle;
        }
        catch
        {
            // Ignore owner assignment issues.
        }
    }
}
