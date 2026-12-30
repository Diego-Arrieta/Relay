using System.Windows.Input;
using Autodesk.Windows;
using Stream.Core.Diagnostics;
using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Core.Ui;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using AcadDocument = Autodesk.AutoCAD.ApplicationServices.Document;

namespace Stream.Ribbon;

/// <summary>
/// Builds and live-rebuilds the customizable "Stream" ribbon tab in Civil 3D 2025-2027.
/// </summary>
public static class StreamRibbonService
{
    public const string TabId = "STREAM_CUSTOM_TAB";

    private static StreamConfig? s_pendingConfig;
    private static bool s_waitingForRibbon;

    public static bool IsTabInstalled
    {
        get
        {
            try
            {
                RibbonControl? ribbon = ComponentManager.Ribbon;
                return ribbon != null && ribbon.Tabs.Any(t => string.Equals(t.Id, TabId, StringComparison.Ordinal));
            }
            catch
            {
                return false;
            }
        }
    }

    public static void Install(StreamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        s_pendingConfig = config;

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

        RibbonTab? tab = ribbon.Tabs.FirstOrDefault(t => string.Equals(t.Id, TabId, StringComparison.Ordinal));
        if (tab == null)
        {
            tab = new RibbonTab
            {
                Id = TabId,
                Title = string.IsNullOrWhiteSpace(config.TabTitle) ? "Stream" : config.TabTitle,
            };
            ribbon.Tabs.Add(tab);
        }
        else
        {
            tab.Title = string.IsNullOrWhiteSpace(config.TabTitle) ? "Stream" : config.TabTitle;
            tab.Panels.Clear();
        }

        if (config.ShowManagerPanel)
            tab.Panels.Add(CreateManagerPanel(config));

        StreamProfile activeProfile = config.GetActiveProfile();
        IReadOnlyList<PlannedUserPanel> planned = RibbonLayoutPlanner.PlanProfile(activeProfile);
        foreach (PlannedUserPanel userPanel in planned)
            tab.Panels.Add(CreateUserPanel(userPanel, config));

        StreamLog.Info(
            "Ribbon",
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
            CommandParameter = "STREAM ",
            CommandHandler = new AcadCommandHandler("STREAM ", "Manage Stream"),
            ToolTip = new RibbonToolTip
            {
                Title = "Manage Stream",
                Content = "Configure Stream profiles, panels, script buttons, custom icons, and .stream packages.",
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
                CommandHandler = new SwitchProfileHandler(profile.Id),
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
            CommandParameter = "STREAMRELOAD ",
            CommandHandler = new AcadCommandHandler("STREAMRELOAD ", "Reload"),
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
            CommandParameter = "STREAMADDSCRIPT ",
            CommandHandler = new AcadCommandHandler("STREAMADDSCRIPT ", "Add Script"),
            ToolTip = new RibbonToolTip
            {
                Title = "Add Script (.dyn)",
                Content = "Add one or more Dynamo (.dyn), .NET (.dll), AutoLISP (.lsp/.vlx), or .scr scripts, or import an entire folder.",
            },
        };

        var addScriptItem = new RibbonButton
        {
            Text = "Add Script (.dyn)...",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Image = IconCatalog.LoadBuiltInIcon("ICO_DYNAMO", 16),
            CommandParameter = "STREAMADDSCRIPT ",
            CommandHandler = new AcadCommandHandler("STREAMADDSCRIPT ", "Add Script"),
            ToolTip = new RibbonToolTip
            {
                Title = "Add Script (.dyn)...",
                Content = "Pick one or more .dyn, .lsp, .vlx, or .scr files to add as buttons.",
            },
        };

        var importFolderItem = new RibbonButton
        {
            Text = "Import Folder...",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Image = IconCatalog.LoadBuiltInIcon("STREAM_IMPORT_FOLDER", 16),
            CommandParameter = "STREAMIMPORTFOLDER ",
            CommandHandler = new AcadCommandHandler("STREAMIMPORTFOLDER ", "Import Folder"),
            ToolTip = new RibbonToolTip
            {
                Title = "Import Folder...",
                Content = "Import Dynamo (.dyn), .NET (.dll), AutoLISP (.lsp/.vlx), and .scr scripts from a folder as a new panel.",
            },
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
        else if (spec.ScriptType is ScriptKind.AutoLisp or ScriptKind.AutoCadScript)
        {
            expandedContent += "\nShift + Click: Open file  |  Ctrl + Click: Open folder";
        }
        else if (spec.ScriptType == ScriptKind.DotNetDll)
        {
            if (!string.IsNullOrWhiteSpace(spec.DllEntryCommand))
                content += $"\nEntry: {spec.DllEntryCommand.Trim()}";
            expandedContent += "\nCtrl + Click: Open folder";
        }

        var button = new RibbonButton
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

        return button;
    }

    private sealed class AcadCommandHandler(string commandLine, string label) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            StreamLog.Info("Ribbon", $"Click '{label}' -> {commandLine.Trim()}");
            AcadDocument? doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null)
                return;

            try
            {
                doc.SendStringToExecute(commandLine, true, false, true);
            }
            catch (Exception ex)
            {
                StreamLog.Error("Ribbon", $"Failed to dispatch '{commandLine.Trim()}'.", ex);
            }
        }
    }

    private sealed class SwitchProfileHandler(string profileId) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            try
            {
                StreamConfigStore store = AppEntry.ConfigStore;
                StreamConfig config = AppEntry.CurrentConfig;
                if (!config.Profiles.Any(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase)))
                    return;

                config.ActiveProfileId = profileId;
                store.Save(config);
                Rebuild(config);
                AppEntry.ThemeService.Initialize();
            }
            catch (Exception ex)
            {
                StreamLog.Error("Ribbon", "Failed to switch profile.", ex);
            }
        }
    }

    private sealed class ScriptButtonHandler(StreamButton spec, StreamConfig config) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            ScriptExecutionService.ExecuteButton(
                spec,
                AppEntry.ConfigStore,
                config,
                AppEntry.ThemeService.IsDarkTheme,
                Keyboard.Modifiers);
        }
    }
}
