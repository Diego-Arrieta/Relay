using System.Windows.Input;
using Autodesk.Revit.UI;
using Autodesk.Windows;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Ribbon;
using Stream.Core.Storage;
using Stream.Core.Ui;
using Stream.Revit.Execution;
using Stream.Revit.UI;
using RibbonButton = Autodesk.Windows.RibbonButton;
using RibbonItem = Autodesk.Windows.RibbonItem;
using RibbonPanel = Autodesk.Windows.RibbonPanel;
using RibbonPanelSource = Autodesk.Windows.RibbonPanelSource;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace Stream.Revit.Ribbon;

/// <summary>
/// Builds and live-rebuilds the customizable "Stream" ribbon tab in Revit 2025-2027
/// using Autodesk.Windows (AdWindows) and the shared RibbonLayoutPlanner.
/// </summary>
public static class RevitRibbonService
{
    public const string TabId = "STREAM_CUSTOM_TAB";
    private const string BootstrapPanelTitle = "Stream";

    private static StreamConfig? s_pendingConfig;
    private static bool s_waitingForRibbon;
    private static string s_installedTabTitle = "Stream";

    public static void Install(UIControlledApplication app, StreamConfig config)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(config);

        s_pendingConfig = config;
        string tabTitle = string.IsNullOrWhiteSpace(config.TabTitle) ? "Stream" : config.TabTitle;
        s_installedTabTitle = tabTitle;

        try
        {
            app.CreateRibbonTab(tabTitle);
        }
        catch
        {
            // Tab already exists in this session.
        }

        try
        {
            // Ensure Revit registers the tab before AdWindows rebuild runs.
            app.CreateRibbonPanel(tabTitle, BootstrapPanelTitle);
        }
        catch
        {
            // Panel already exists.
        }

        RibbonControl? ribbon = ComponentManager.Ribbon;
        if (ribbon != null)
        {
            Rebuild(config);
            return;
        }

        if (!s_waitingForRibbon)
        {
            s_waitingForRibbon = true;
            ComponentManager.ItemInitialized += OnItemInitialized;
        }
    }

    private static void OnItemInitialized(object? sender, RibbonItemEventArgs e)
    {
        RibbonControl? ribbon = ComponentManager.Ribbon;
        if (ribbon == null)
            return;

        ComponentManager.ItemInitialized -= OnItemInitialized;
        s_waitingForRibbon = false;

        if (s_pendingConfig != null)
            Rebuild(s_pendingConfig);
    }

    public static void Rebuild(StreamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        s_pendingConfig = config;

        RibbonControl? ribbon = ComponentManager.Ribbon;
        if (ribbon == null)
            return;

        string targetTitle = string.IsNullOrWhiteSpace(config.TabTitle) ? "Stream" : config.TabTitle;
        RibbonTab? tab = ribbon.Tabs.FirstOrDefault(t =>
            string.Equals(t.Id, TabId, StringComparison.Ordinal) ||
            string.Equals(t.Title, s_installedTabTitle, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.Title, targetTitle, StringComparison.OrdinalIgnoreCase));

        if (tab == null)
        {
            tab = new RibbonTab
            {
                Id = TabId,
                Title = targetTitle,
            };
            ribbon.Tabs.Add(tab);
        }
        else
        {
            tab.Id = TabId;
            tab.Title = targetTitle;
            tab.Panels.Clear();
        }

        s_installedTabTitle = targetTitle;

        if (config.ShowManagerPanel)
            tab.Panels.Add(CreateManagerPanel(config));

        StreamProfile activeProfile = config.GetActiveProfile();
        IReadOnlyList<PlannedUserPanel> planned = RibbonLayoutPlanner.PlanProfile(activeProfile);
        foreach (PlannedUserPanel userPanel in planned)
            tab.Panels.Add(CreateUserPanel(userPanel, config));

        StreamLog.Info(
            "RevitRibbon",
            $"Rebuilt tab '{tab.Title}' | profile=\"{activeProfile.Name}\" | panels={planned.Count}");
    }

    private static RibbonPanel CreateManagerPanel(StreamConfig config)
    {
        var source = new RibbonPanelSource { Title = "Stream" };

        var manageBtn = new RibbonButton
        {
            Text = "Manage\nStream",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Large,
            Orientation = System.Windows.Controls.Orientation.Vertical,
            Image = IconCatalog.LoadBuiltInIcon("STREAM_MANAGER", 16),
            LargeImage = IconCatalog.LoadBuiltInIcon("STREAM_MANAGER", 32),
            CommandHandler = new ActionCommandHandler(() => RevitAppEntry.EventHandler.Enqueue(RevitManagerHost.Show)),
            ToolTip = new RibbonToolTip
            {
                Title = "Manage Stream",
                Content = "Configure Stream profiles, panels, Dynamo buttons, custom icons, and .stream packages.",
            },
        };
        source.Items.Add(manageBtn);

        var stack = new RibbonRowPanel();
        StreamProfile active = config.GetActiveProfile();

        var profileSplit = new RibbonSplitButton
        {
            Text = active.Name,
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            IsSplit = false,
            IsSynchronizedWithCurrentItem = false,
            ListStyle = RibbonSplitButtonListStyle.List,
            Image = IconCatalog.LoadBuiltInIcon("STREAM_PROFILE", 16),
            LargeImage = IconCatalog.LoadBuiltInIcon("STREAM_PROFILE", 32),
            ToolTip = new RibbonToolTip
            {
                Title = $"Profile: {active.Name}",
                Content = "Switch the active Stream script profile.",
            },
        };

        foreach (StreamProfile profile in config.Profiles)
        {
            string label = string.Equals(profile.Id, active.Id, StringComparison.OrdinalIgnoreCase)
                ? $"✓ {profile.Name}"
                : profile.Name;

            var item = new RibbonButton
            {
                Text = label,
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Standard,
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Image = IconCatalog.LoadBuiltInIcon("STREAM_PROFILE", 16),
                CommandHandler = new ActionCommandHandler(() => SwitchProfile(profile.Id)),
                ToolTip = new RibbonToolTip
                {
                    Title = profile.Name,
                    Content = string.IsNullOrWhiteSpace(profile.Description)
                        ? $"Switch to profile '{profile.Name}'."
                        : profile.Description,
                },
            };
            profileSplit.Items.Add(item);
        }

        var reloadBtn = new RibbonButton
        {
            Text = "Reload",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Image = IconCatalog.LoadBuiltInIcon("STREAM_RELOAD", 16),
            CommandHandler = new ActionCommandHandler(ReloadFromDisk),
            ToolTip = new RibbonToolTip
            {
                Title = "Reload Stream Ribbon",
                Content = "Reload configuration, sync linked folders, and rebuild the Stream tab.",
            },
        };

        var addSplit = new RibbonSplitButton
        {
            Text = "Add Script",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            IsSplit = true,
            IsSynchronizedWithCurrentItem = false,
            ListStyle = RibbonSplitButtonListStyle.List,
            Image = IconCatalog.LoadBuiltInIcon("ICO_DYNAMO", 16),
            LargeImage = IconCatalog.LoadBuiltInIcon("ICO_DYNAMO", 32),
            CommandHandler = new ActionCommandHandler(AddDynamoScripts),
            ToolTip = new RibbonToolTip
            {
                Title = "Add Script (.dyn / .dll)",
                Content = "Add one or more Dynamo (.dyn) scripts or .NET (.dll) assemblies, or import an entire folder.",
            },
        };

        var addScriptItem = new RibbonButton
        {
            Text = "Add Script (.dyn / .dll)...",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Image = IconCatalog.LoadBuiltInIcon("ICO_DYNAMO", 16),
            CommandHandler = new ActionCommandHandler(AddDynamoScripts),
        };

        var importFolderItem = new RibbonButton
        {
            Text = "Import Folder...",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Image = IconCatalog.LoadBuiltInIcon("STREAM_IMPORT_FOLDER", 16),
            CommandHandler = new ActionCommandHandler(ImportFolder),
        };

        addSplit.Items.Add(addScriptItem);
        addSplit.Items.Add(importFolderItem);
        addSplit.Current = addScriptItem;

        stack.Items.Add(profileSplit);
        stack.Items.Add(new RibbonRowBreak());
        stack.Items.Add(reloadBtn);
        stack.Items.Add(new RibbonRowBreak());
        stack.Items.Add(addSplit);
        source.Items.Add(stack);

        return new RibbonPanel { Source = source };
    }

    private static RibbonPanel CreateUserPanel(PlannedUserPanel panel, StreamConfig config)
    {
        var source = new RibbonPanelSource { Title = panel.Title };

        foreach (PlannedRibbonItem item in panel.Items)
        {
            switch (item)
            {
                case PlannedLargeButton large:
                    source.Items.Add(CreateScriptButton(large.Button, config, large: true));
                    break;

                case PlannedButtonStack stack:
                    var rowPanel = new RibbonRowPanel();
                    for (int i = 0; i < stack.Buttons.Count; i++)
                    {
                        if (i > 0)
                            rowPanel.Items.Add(new RibbonRowBreak());

                        rowPanel.Items.Add(CreateScriptButton(stack.Buttons[i], config, large: false));
                    }

                    source.Items.Add(rowPanel);
                    break;
            }
        }

        return new RibbonPanel { Source = source };
    }

    private static RibbonButton CreateScriptButton(StreamButton spec, StreamConfig config, bool large)
    {
        string displayText = large
            ? spec.Title
            : RibbonLayoutPlanner.FormatSingleLineText(spec.Title);

        string content = string.IsNullOrWhiteSpace(spec.TooltipDescription)
            ? $"Runs {spec.ScriptType}: {Path.GetFileName(spec.ScriptPath)}"
            : spec.TooltipDescription;
        string expandedContent = $"{spec.ScriptType}: {spec.ScriptPath}";
        if (spec.ScriptType == ScriptKind.Dynamo)
        {
            string modeLabel = ExecutionDiagnosticsFormat.FormatDynamoExecutionMode(spec.DynamoExecutionMode);
            content += $"\nMode: {modeLabel}";
            expandedContent += $"\nMode: {modeLabel}";
            expandedContent += "\nShift + Click: Open in Dynamo  |  Ctrl + Click: Open folder";
        }
        else if (spec.ScriptType == ScriptKind.DotNetDll)
        {
            if (!string.IsNullOrWhiteSpace(spec.DllEntryCommand))
                content += $"\nEntry: {spec.DllEntryCommand.Trim()}";
            expandedContent += "\nCtrl + Click: Open folder";
        }

        return new RibbonButton
        {
            Text = displayText,
            ShowText = true,
            ShowImage = true,
            Size = large ? RibbonItemSize.Large : RibbonItemSize.Standard,
            Orientation = large
                ? System.Windows.Controls.Orientation.Vertical
                : System.Windows.Controls.Orientation.Horizontal,
            Image = IconCatalog.LoadButtonIcon(spec, 16),
            LargeImage = IconCatalog.LoadButtonIcon(spec, 32),
            CommandHandler = new ScriptButtonHandler(spec, config),
            ToolTip = new RibbonToolTip
            {
                Title = string.IsNullOrWhiteSpace(spec.TooltipTitle)
                    ? RibbonLayoutPlanner.FormatSingleLineText(spec.Title)
                    : spec.TooltipTitle,
                Content = content,
                ExpandedContent = expandedContent,
            },
        };
    }

    private static void SwitchProfile(string profileId)
    {
        try
        {
            StreamConfig config = RevitAppEntry.CurrentConfig;
            if (!config.Profiles.Any(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase)))
                return;

            config.ActiveProfileId = profileId;
            RevitAppEntry.ConfigStore.Save(config);
            Rebuild(config);
        }
        catch (Exception ex)
        {
            StreamLog.Error("RevitRibbon", "Failed to switch profile.", ex);
        }
    }

    private static void ReloadFromDisk()
    {
        try
        {
            StreamConfig config = RevitAppEntry.ConfigStore.Load();
            StreamProfile active = config.GetActiveProfile();

            int added = 0;
            foreach (StreamPanel panel in active.Panels)
            {
                if (!string.IsNullOrWhiteSpace(panel.SyncFolderPath) && Directory.Exists(panel.SyncFolderPath))
                    added += FolderSyncService.SyncPanel(panel, panel.SyncFolderPath, includeLispAndScripts: false).AddedCount;
            }

            if (added > 0)
                RevitAppEntry.ConfigStore.Save(config);

            RevitAppEntry.CurrentConfig = config;
            Rebuild(config);
        }
        catch (Exception ex)
        {
            StreamLog.Error("RevitRibbon", "Failed to reload configuration.", ex);
        }
    }

    private static void AddDynamoScripts()
    {
        StreamConfig config = RevitAppEntry.CurrentConfig;
        StreamProfile active = config.GetActiveProfile();
        if (active.IsReadOnly)
        {
            TaskDialog.Show("Stream", $"Profile '{active.Name}' is read-only. Switch or duplicate it before adding scripts.");
            return;
        }

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add Dynamo (.dyn) or .NET (.dll) file(s) to Stream",
            Filter = "Dynamo Graphs (*.dyn)|*.dyn|Supported files (*.dyn;*.dll)|*.dyn;*.dll|.NET Assembly (*.dll)|*.dll|All files (*.*)|*.*",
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
                catch { }
            }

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
                IconKey = kind == ScriptKind.DotNetDll ? "ICO_DLL" : "ICO_DYNAMO",
                DynamoExecutionMode = DynamoExecutionMode.AutoDetectInputs,
                IsEnabled = true,
            });
        }

        RevitAppEntry.ConfigStore.Save(config);
        Rebuild(config);
    }

    private static void ImportFolder()
    {
        StreamConfig config = RevitAppEntry.CurrentConfig;
        StreamProfile active = config.GetActiveProfile();
        if (active.IsReadOnly)
        {
            TaskDialog.Show("Stream", $"Profile '{active.Name}' is read-only. Switch or duplicate it before importing.");
            return;
        }

        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select folder containing Dynamo (.dyn) scripts",
            Multiselect = false,
        };
        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.FolderName))
            return;

        string folderName = Path.GetFileName(dlg.FolderName.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var panel = new StreamPanel
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = string.IsNullOrWhiteSpace(folderName) ? "Imported" : folderName,
            Order = active.Panels.Count,
            IsVisible = true,
        };

        FolderSyncService.SyncPanel(panel, dlg.FolderName, includeLispAndScripts: false);
        active.Panels.Add(panel);
        RevitAppEntry.ConfigStore.Save(config);
        Rebuild(config);
    }

    private sealed class ActionCommandHandler(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }

    private sealed class ScriptButtonHandler(StreamButton spec, StreamConfig config) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            RevitScriptExecutionService.ExecuteButton(
                spec,
                RevitAppEntry.ConfigStore,
                config,
                RevitAppEntry.ThemeService.IsDarkTheme,
                Keyboard.Modifiers);
        }
    }
}
