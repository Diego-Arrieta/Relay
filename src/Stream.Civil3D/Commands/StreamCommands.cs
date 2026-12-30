using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Ribbon;
using Stream.UI;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: CommandClass(typeof(Stream.Commands.StreamCommands))]

namespace Stream.Commands;

public sealed class StreamCommands
{
    [CommandMethod("STREAM")]
    [CommandMethod("STREAMMGR")]
    [CommandMethod("STREAMCONFIG")]
    public void OpenManager()
    {
        CommandRunner.Run("Commands", "STREAM", StreamManagerHost.Show);
    }

    [CommandMethod("STREAMRELOAD")]
    public void ReloadRibbon()
    {
        CommandRunner.Run("Commands", "STREAMRELOAD", () =>
        {
            StreamConfig config = AppEntry.ConfigStore.Load();
            StreamProfile active = config.GetActiveProfile();

            int totalAdded = 0;
            foreach (StreamPanel panel in active.Panels)
            {
                if (!string.IsNullOrWhiteSpace(panel.SyncFolderPath) && Directory.Exists(panel.SyncFolderPath))
                {
                    FolderSyncResult sync = FolderSyncService.SyncPanel(panel, panel.SyncFolderPath);
                    totalAdded += sync.AddedCount;
                }
            }

            if (totalAdded > 0)
                AppEntry.ConfigStore.Save(config);

            AppEntry.CurrentConfig = config;
            StreamRibbonService.Rebuild(config);

            WriteMessage($"Ribbon reloaded | profile='{active.Name}' | panels={active.Panels.Count}" +
                         (totalAdded > 0 ? $" | synced +{totalAdded} new script(s)" : string.Empty));
        });
    }

    [CommandMethod("STREAMADDSCRIPT")]
    [CommandMethod("STREAMADDDYN")]
    public void AddScript()
    {
        CommandRunner.Run("Commands", "STREAMADDSCRIPT", () =>
        {
            StreamConfig config = AppEntry.CurrentConfig;
            StreamProfile active = config.GetActiveProfile();
            if (active.IsReadOnly)
            {
                WriteMessage($"Profile '{active.Name}' is read-only. Switch or duplicate it before adding scripts.");
                return;
            }

            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Add Dynamo (.dyn) or script file(s) to Stream",
                Filter = "Dynamo Graphs (*.dyn)|*.dyn|Supported scripts (*.dyn;*.lsp;*.vlx;*.scr;*.dll)|*.dyn;*.lsp;*.vlx;*.scr;*.dll|AutoLISP (*.lsp;*.vlx)|*.lsp;*.vlx|AutoCAD Scripts (*.scr)|*.scr|.NET Assembly (*.dll)|*.dll|All files (*.*)|*.*",
                Multiselect = true,
                CheckFileExists = true,
            };

            if (dlg.ShowDialog() != true || dlg.FileNames.Length == 0)
                return;

            StreamPanel? panel = active.Panels.OrderBy(p => p.Order).FirstOrDefault();
            if (panel == null)
            {
                panel = new StreamPanel
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Title = "My Scripts",
                    Order = 0,
                    IsVisible = true,
                };
                active.Panels.Add(panel);
            }

            int added = 0;
            foreach (string filePath in dlg.FileNames)
            {
                if (!File.Exists(filePath))
                    continue;

                ScriptKind kind = FolderSyncService.InferScriptKind(filePath);
                string baseName = Path.GetFileNameWithoutExtension(filePath);
                string tooltipDesc = $"Runs {Path.GetFileName(filePath)}";

                if (kind == ScriptKind.Dynamo)
                {
                    try
                    {
                        DynamoGraphInfo info = DynamoGraphParser.ParseFile(filePath);
                        if (!string.IsNullOrWhiteSpace(info.Name))
                            baseName = info.Name;
                        if (!string.IsNullOrWhiteSpace(info.Description))
                            tooltipDesc = info.Description;
                    }
                    catch
                    {
                        // Fall back to file name if .dyn fails to parse.
                    }
                }

                string iconKey = kind switch
                {
                    ScriptKind.Dynamo => "ICO_DYNAMO",
                    ScriptKind.AutoLisp => "ICO_LISP",
                    ScriptKind.AutoCadScript => "ICO_SCRIPT",
                    ScriptKind.DotNetDll => "ICO_DLL",
                    _ => "ICO_PLAY",
                };

                panel.Buttons.Add(new StreamButton
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Title = FolderSyncService.FormatButtonTitle(baseName),
                    ScriptType = kind,
                    ScriptPath = filePath,
                    TooltipTitle = baseName,
                    TooltipDescription = tooltipDesc,
                    Size = StreamButtonSize.Large,
                    IconMode = StreamIconMode.BuiltIn,
                    IconKey = iconKey,
                    DynamoExecutionMode = DynamoExecutionMode.AutoDetectInputs,
                    IsEnabled = true,
                });
                added++;
            }

            if (added > 0)
            {
                AppEntry.ConfigStore.Save(config);
                StreamRibbonService.Rebuild(config);
                WriteMessage($"Added {added} script(s) to panel '{panel.Title}'.");
            }
        });
    }

    [CommandMethod("STREAMIMPORTFOLDER")]
    public void ImportFolder()
    {
        CommandRunner.Run("Commands", "STREAMIMPORTFOLDER", () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Select folder with Dynamo (.dyn), .NET (.dll), AutoLISP (.lsp/.vlx), or .scr scripts",
                Multiselect = false,
            };

            if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.FolderName))
                return;

            StreamConfig config = AppEntry.CurrentConfig;
            StreamProfile active = config.GetActiveProfile();
            if (active.IsReadOnly)
            {
                WriteMessage($"Profile '{active.Name}' is read-only. Switch or duplicate it before importing.");
                return;
            }

            string folderName = Path.GetFileName(dlg.FolderName.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var panel = new StreamPanel
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = string.IsNullOrWhiteSpace(folderName) ? "Imported" : folderName,
                Order = active.Panels.Count,
                IsVisible = true,
            };

            FolderSyncResult result = FolderSyncService.SyncPanel(panel, dlg.FolderName);
            active.Panels.Add(panel);
            AppEntry.ConfigStore.Save(config);
            StreamRibbonService.Rebuild(config);

            WriteMessage($"Imported {result.AddedCount} script(s) into panel '{panel.Title}'.");
        });
    }

    [CommandMethod("STREAMINFO")]
    public void Info()
    {
        CommandRunner.Run("Commands", "STREAMINFO", () =>
        {
            string version = typeof(AppEntry).Assembly.GetName().Version?.ToString() ?? "unknown";
            string location = typeof(AppEntry).Assembly.Location;
            string series = typeof(AppEntry).Assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), inherit: false)
                .OfType<System.Reflection.AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "AcadSeries")?.Value ?? "unknown";
            StreamProfile active = AppEntry.CurrentConfig.GetActiveProfile();
            int buttonCount = active.Panels.Sum(p => p.Buttons.Count);

            WriteMessage($"Stream v{version} (series {series})");
            WriteMessage($"  Host     : AutoCAD/Civil 3D {AcadApp.Version}");
            WriteMessage($"  Assembly : {location}");
            WriteMessage($"  Ribbon   : {(StreamRibbonService.IsTabInstalled ? "installed" : "not installed")} (tab='{AppEntry.CurrentConfig.TabTitle}')");
            WriteMessage($"  Profile  : {active.Name} ({active.Panels.Count} panel(s), {buttonCount} button(s))");
            WriteMessage($"  Config   : {AppEntry.ConfigStore.Paths.ConfigFilePath}");
            WriteMessage($"  Log file : {StreamLog.CurrentLogFilePath}");
            WriteMessage($"  Dynamo   : {DynamoRuntimeProbe.DescribeLoaded()}");
        });
    }

    [CommandMethod("STREAMLOGS")]
    public void OpenLogs()
    {
        CommandRunner.Run("Commands", "STREAMLOGS", () =>
        {
            string logPath = StreamLog.CurrentLogFilePath;
            IReadOnlyList<string> errors = StreamLog.GetRecentErrors(5);
            WriteMessage($"Active log: {logPath}");

            if (errors.Count == 0)
                WriteMessage("  No errors recorded today.");
            else
            {
                WriteMessage("  Last errors:");
                foreach (string line in errors)
                    WriteMessage($"  {line}");
            }

            IReadOnlyList<string> recent = StreamLog.GetRecentLines(30);
            if (recent.Count > 0)
            {
                WriteMessage($"  Last {recent.Count} log line(s):");
                foreach (string line in recent)
                    WriteMessage($"  {line}");
            }

            if (File.Exists(logPath))
                Process.Start(new ProcessStartInfo(logPath) { UseShellExecute = true });
        });
    }

    [CommandMethod("STREAMRUNDYN")]
    public void RunPendingDynamo()
    {
        CommandRunner.Run("Commands", "STREAMRUNDYN", () =>
        {
            if (!DynamoRunRequestQueue.TryDequeue(out DynamoRunRequest? request) || request == null)
            {
                WriteMessage("No pending Dynamo run request.");
                return;
            }

            Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
            DynamoGraphInfo? graphInfo = null;
            IReadOnlyList<DynamoPreflightIssue> preflightIssues = [];
            try
            {
                if (File.Exists(request.ScriptPath))
                {
                    graphInfo = DynamoGraphParser.ParseFile(request.ScriptPath);
                    DynamoEnvironmentSnapshot env = DynamoPreflightAnalyzer.ProbeLocalEnvironment(
                        AcDynamoScriptRunner.TryGetDynamoVersion());
                    preflightIssues = DynamoPreflightAnalyzer.Analyze(graphInfo, env);
                }
            }
            catch
            {
                // Best-effort metadata/preflight inspection only.
            }

            DynamoRunResult result;
            try
            {
                result = AcDynamoScriptRunner.RunDetailed(
                    request.ScriptPath,
                    request.DisplayName,
                    request.RunId,
                    graphInfo?.Outputs,
                    preflightIssues);
            }
            catch (System.Exception ex)
            {
                // JIT/load failure of ACAD's AcDynamo.dll (e.g. plain AutoCAD without Dynamo):
                // fall back to the legacy command-queue dispatch.
                StreamLog.Warn("Dynamo", "AcDynamo runtime API not available; falling back to the command-queue dispatch.", ex, request.RunId);
                if (doc == null)
                {
                    WriteMessage("No active document for the Dynamo fallback dispatch.");
                    return;
                }

                ScriptExecutionService.DispatchDynamoViaCommandQueue(doc, request.ScriptPath, request.DisplayName, request.RunId);
                WriteMessage($"Dynamo runtime API unavailable; '{request.DisplayName}' dispatched through the command queue (fallback).");
                return;
            }

            string message = result.ToEditorMessage();
            if (!string.IsNullOrWhiteSpace(message))
                WriteMessage(message);

            ScriptExecutionService.ShowRunSummaryIfNeeded(result, AppEntry.ThemeService.IsDarkTheme);
        });
    }

    [CommandMethod("STREAMOPENDYN")]
    public void OpenPendingDynamo()
    {
        CommandRunner.Run("Commands", "STREAMOPENDYN", () =>
        {
            if (!DynamoOpenRequestQueue.TryDequeue(out DynamoOpenRequest? request) || request == null)
            {
                WriteMessage("No pending open-in-Dynamo request.");
                return;
            }

            Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
            string message;
            try
            {
                AcDynamoScriptRunner.TryOpenInEditor(request.ScriptPath, request.DisplayName, request.RunId, out message);
            }
            catch (System.Exception ex)
            {
                StreamLog.Warn("Dynamo", "AcDynamo runtime API unavailable to open graph directly; launching Dynamo editor.", ex, request.RunId);
                if (doc != null)
                {
                    string editorCommand = ScriptCommandBuilder.BuildDynamoEditorCommand();
                    doc.SendStringToExecute(editorCommand, true, false, true);
                }

                WriteMessage($"Opening Dynamo editor (open manually: '{request.ScriptPath}').");
                return;
            }

            if (!string.IsNullOrWhiteSpace(message))
                WriteMessage(message);
        });
    }

    [CommandMethod("STREAMRUNINPUTS")]
    public void RunInteractiveDynamo()
    {
        CommandRunner.Run("Commands", "STREAMRUNINPUTS", () =>
        {
            if (!DynamoInteractiveRunQueue.TryDequeue(out DynamoInteractiveRunRequest? request) || request == null)
            {
                WriteMessage("No pending interactive Dynamo request.");
                return;
            }

            Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                WriteMessage("No active document for interactive Dynamo input.");
                return;
            }

            ScriptExecutionService.RunInteractiveDynamoInCommandContext(doc, request);
        });
    }

    [CommandMethod("STREAMLOGFOLDER")]
    public void OpenLogFolder()
    {
        CommandRunner.Run("Commands", "STREAMLOGFOLDER", () =>
        {
            Directory.CreateDirectory(StreamLog.LogDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", StreamLog.LogDirectory) { UseShellExecute = true });
        });
    }

    private static void WriteMessage(string message)
    {
        Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
        Editor? ed = doc?.Editor;
        ed?.WriteMessage($"\n[Stream] {message}");
    }
}
