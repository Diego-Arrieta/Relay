using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Stream.Core.Dynamo;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Core.Ui;
using Stream.Ribbon;

namespace Stream.UI.ViewModels;

public enum BannerSeverity
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed record NotificationBanner(string Message, BannerSeverity Severity);

public sealed partial class ButtonItemViewModel : ObservableObject
{
    public ButtonItemViewModel(StreamButton model, PanelItemViewModel ownerPanel)
    {
        Model = model;
        OwnerPanel = ownerPanel;
        RefreshPreview();
    }

    public StreamButton Model { get; }
    public PanelItemViewModel OwnerPanel { get; set; }

    public string Id => Model.Id;

    public string Title
    {
        get => Model.Title;
        set
        {
            if (Model.Title == value) return;
            Model.Title = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SingleLineTitle));
        }
    }

    public string SingleLineTitle => RibbonLayoutPlanner.FormatSingleLineText(Model.Title);

    public ScriptKind ScriptType
    {
        get => Model.ScriptType;
        set
        {
            if (Model.ScriptType == value) return;
            Model.ScriptType = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDynamo));
            OnPropertyChanged(nameof(IsAutoLisp));
            OnPropertyChanged(nameof(IsDotNetDll));
            OnPropertyChanged(nameof(IsFileBased));
            OnPropertyChanged(nameof(IsCommand));
            OnPropertyChanged(nameof(TypeBadge));
        }
    }

    public bool IsDynamo => Model.ScriptType == ScriptKind.Dynamo;
    public bool IsAutoLisp => Model.ScriptType == ScriptKind.AutoLisp;
    public bool IsDotNetDll => Model.ScriptType == ScriptKind.DotNetDll;
    public bool IsFileBased => Model.ScriptType != ScriptKind.Command;
    public bool IsCommand => Model.ScriptType == ScriptKind.Command;

    public string TypeBadge => Model.ScriptType switch
    {
        ScriptKind.Dynamo => "DYN",
        ScriptKind.AutoLisp => "LSP",
        ScriptKind.AutoCadScript => "SCR",
        ScriptKind.DotNetDll => "DLL",
        ScriptKind.Command => "CMD",
        _ => "?",
    };

    public string ScriptPath
    {
        get => Model.ScriptPath;
        set
        {
            if (Model.ScriptPath == value) return;
            Model.ScriptPath = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScriptFileName));
            OnPropertyChanged(nameof(FileExistsText));
        }
    }

    public string ScriptFileName =>
        IsCommand ? Model.ScriptPath : (string.IsNullOrWhiteSpace(Model.ScriptPath) ? "(not set)" : Path.GetFileName(Model.ScriptPath));

    public string FileExistsText =>
        IsCommand ? "AutoCAD command" :
        string.IsNullOrWhiteSpace(Model.ScriptPath) ? "No file selected" :
        File.Exists(Model.ScriptPath) ? "File found" : "File missing!";

    public string? LispEntryCommand
    {
        get => Model.LispEntryCommand;
        set { if (Model.LispEntryCommand == value) return; Model.LispEntryCommand = value; OnPropertyChanged(); }
    }

    public string? DllEntryCommand
    {
        get => Model.DllEntryCommand;
        set { if (Model.DllEntryCommand == value) return; Model.DllEntryCommand = value; OnPropertyChanged(); }
    }

    public string TooltipTitle
    {
        get => Model.TooltipTitle;
        set { if (Model.TooltipTitle == value) return; Model.TooltipTitle = value; OnPropertyChanged(); }
    }

    public string TooltipDescription
    {
        get => Model.TooltipDescription;
        set { if (Model.TooltipDescription == value) return; Model.TooltipDescription = value; OnPropertyChanged(); }
    }

    public StreamButtonSize Size
    {
        get => Model.Size;
        set
        {
            if (Model.Size == value) return;
            Model.Size = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLarge));
            OnPropertyChanged(nameof(IsStandard));
        }
    }

    public bool IsLarge
    {
        get => Model.Size == StreamButtonSize.Large;
        set { if (value) Size = StreamButtonSize.Large; }
    }

    public bool IsStandard
    {
        get => Model.Size == StreamButtonSize.Standard;
        set { if (value) Size = StreamButtonSize.Standard; }
    }

    public DynamoExecutionMode DynamoExecutionMode
    {
        get => Model.DynamoExecutionMode;
        set { if (Model.DynamoExecutionMode == value) return; Model.DynamoExecutionMode = value; OnPropertyChanged(); }
    }

    public bool SaveLastInputValues
    {
        get => Model.SaveLastInputValues;
        set { if (Model.SaveLastInputValues == value) return; Model.SaveLastInputValues = value; OnPropertyChanged(); }
    }

    public bool IsEnabled
    {
        get => Model.IsEnabled;
        set { if (Model.IsEnabled == value) return; Model.IsEnabled = value; OnPropertyChanged(); }
    }

    public string RunStats =>
        Model.RunCount == 0
            ? "Never run"
            : $"Runs: {Model.RunCount} • Last: {Model.LastRunStatus ?? "OK"}";

    [ObservableProperty]
    private BitmapImage? _iconSmall;

    [ObservableProperty]
    private BitmapImage? _iconLarge;

    [ObservableProperty]
    private string _dynamoInspectSummary = string.Empty;

    public void RefreshPreview()
    {
        IconSmall = IconCatalog.LoadButtonIcon(Model, 16);
        IconLarge = IconCatalog.LoadButtonIcon(Model, 32);
    }

    public void ClearSavedInputs()
    {
        Model.LastInputOverrides.Clear();
        OnPropertyChanged(nameof(DynamoInspectSummary));
    }

    public void InspectDynamoGraph()
    {
        if (Model.ScriptType != ScriptKind.Dynamo)
        {
            DynamoInspectSummary = string.Empty;
            return;
        }

        if (string.IsNullOrWhiteSpace(Model.ScriptPath) || !File.Exists(Model.ScriptPath))
        {
            DynamoInspectSummary = "Script file not found on disk.";
            return;
        }

        try
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(Model.ScriptPath);
            string hostNote = info.HasHostSelectionInputs ? " (contains selection inputs)" : string.Empty;
            DynamoInspectSummary = $"Inputs detected: {info.Inputs.Count}{hostNote} • Saved values: {Model.LastInputOverrides.Count}";
        }
        catch (Exception ex)
        {
            DynamoInspectSummary = $"Could not parse .dyn: {ex.Message}";
        }
    }
}

public sealed partial class PanelItemViewModel : ObservableObject
{
    public PanelItemViewModel(StreamPanel model)
    {
        Model = model;
        Buttons = new ObservableCollection<ButtonItemViewModel>(
            model.Buttons.Select(b => new ButtonItemViewModel(b, this)));
    }

    public StreamPanel Model { get; }
    public ObservableCollection<ButtonItemViewModel> Buttons { get; }

    public string Id => Model.Id;

    public string Title
    {
        get => Model.Title;
        set { if (Model.Title == value) return; Model.Title = value; OnPropertyChanged(); }
    }

    public bool IsVisible
    {
        get => Model.IsVisible;
        set { if (Model.IsVisible == value) return; Model.IsVisible = value; OnPropertyChanged(); }
    }

    public string? SyncFolderPath
    {
        get => Model.SyncFolderPath;
        set { if (Model.SyncFolderPath == value) return; Model.SyncFolderPath = value; OnPropertyChanged(); }
    }

    [ObservableProperty]
    private bool _isExpanded = true;

    public void SyncOrderToModel()
    {
        Model.Buttons.Clear();
        foreach (ButtonItemViewModel vm in Buttons)
            Model.Buttons.Add(vm.Model);
    }
}

public sealed partial class PreviewPanelViewModel : ObservableObject
{
    public PreviewPanelViewModel(string id, string title)
    {
        Id = id;
        Title = title;
    }

    public string Id { get; }
    public string Title { get; }
    public ObservableCollection<PreviewSlotViewModel> Slots { get; } = [];
}

public sealed class PreviewSlotViewModel
{
    public bool IsLarge { get; init; }
    public ButtonItemViewModel? LargeButton { get; init; }
    public List<ButtonItemViewModel> StackedButtons { get; init; } = [];
}

public sealed partial class StreamManagerViewModel : ObservableObject
{
    private readonly StreamConfigStore _store;
    private readonly StreamConfig _liveConfig;
    private readonly Action<StreamConfig> _onApplyToHost;
    private readonly Action<ButtonItemViewModel> _onRunButton;

    public StreamManagerViewModel(
        StreamConfigStore store,
        StreamConfig liveConfig,
        Action<StreamConfig> onApplyToHost,
        Action<ButtonItemViewModel> onRunButton,
        HostDescriptor? host = null)
    {
        _store = store;
        _liveConfig = liveConfig;
        _onApplyToHost = onApplyToHost;
        _onRunButton = onRunButton;
        Host = host ?? HostDescriptor.CreateCivil3D();
        ScriptKinds = Host.SupportedScriptKinds;

        DismissBannerCommand = new ActionCommand(DismissBanner);
        SyncSelectedPanelFolderCommand = new ActionCommand(SyncSelectedPanelFolder);
        DeleteSelectedPanelCommand = new ActionCommand(DeleteSelectedPanel);
        MovePanelUpCommand = new ActionCommand(MovePanelUp);
        MovePanelDownCommand = new ActionCommand(MovePanelDown);
        DuplicateSelectedButtonCommand = new ActionCommand(DuplicateSelectedButton);
        DeleteSelectedButtonCommand = new ActionCommand(DeleteSelectedButton);
        MoveButtonUpCommand = new ActionCommand(MoveButtonUp);
        MoveButtonDownCommand = new ActionCommand(MoveButtonDown);
        ClearSavedInputsCommand = new ActionCommand(ClearSavedInputs);
        TestRunSelectedButtonCommand = new ActionCommand(TestRunSelectedButton);
        ApplyChangesCommand = new ActionCommand(ApplyChanges);

        WorkingConfig = liveConfig.DeepClone();
        TabTitle = WorkingConfig.TabTitle;
        ShowManagerPanel = WorkingConfig.ShowManagerPanel;

        ReloadProfilesCollection(WorkingConfig.ActiveProfileId);
        RebuildPreview();
    }

    public StreamConfig WorkingConfig { get; }
    public HostDescriptor Host { get; }
    public ICommand DismissBannerCommand { get; }
    public ICommand SyncSelectedPanelFolderCommand { get; }
    public ICommand DeleteSelectedPanelCommand { get; }
    public ICommand MovePanelUpCommand { get; }
    public ICommand MovePanelDownCommand { get; }
    public ICommand DuplicateSelectedButtonCommand { get; }
    public ICommand DeleteSelectedButtonCommand { get; }
    public ICommand MoveButtonUpCommand { get; }
    public ICommand MoveButtonDownCommand { get; }
    public ICommand ClearSavedInputsCommand { get; }
    public ICommand TestRunSelectedButtonCommand { get; }
    public ICommand ApplyChangesCommand { get; }
    public StreamPaths Paths => _store.Paths;

    public IReadOnlyList<ScriptKind> ScriptKinds { get; }
    public IReadOnlyList<DynamoExecutionMode> DynamoExecutionModes { get; } = Enum.GetValues<DynamoExecutionMode>();

    public ObservableCollection<StreamProfile> Profiles { get; } = [];
    public ObservableCollection<PanelItemViewModel> Panels { get; } = [];
    public ObservableCollection<PreviewPanelViewModel> PreviewPanels { get; } = [];

    [ObservableProperty]
    private string _tabTitle = "Stream";

    [ObservableProperty]
    private bool _showManagerPanel = true;

    [ObservableProperty]
    private StreamProfile? _selectedProfile;

    [ObservableProperty]
    private PanelItemViewModel? _selectedPanel;

    [ObservableProperty]
    private ButtonItemViewModel? _selectedButton;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private NotificationBanner? _activeBanner;

    [ObservableProperty]
    private bool _hasUnsavedChanges;

    public bool HasBanner => ActiveBanner != null;
    public bool IsButtonSelected => SelectedButton != null;
    public bool IsPanelSelected => SelectedButton == null && SelectedPanel != null;
    public bool IsNothingSelected => SelectedButton == null && SelectedPanel == null;
    public bool IsProfileReadOnly => SelectedProfile?.IsReadOnly == true;
    public bool CanEditProfile => SelectedProfile != null && !SelectedProfile.IsReadOnly;

    partial void OnActiveBannerChanged(NotificationBanner? value) => OnPropertyChanged(nameof(HasBanner));

    partial void OnSelectedProfileChanged(StreamProfile? value)
    {
        OnPropertyChanged(nameof(IsProfileReadOnly));
        OnPropertyChanged(nameof(CanEditProfile));

        if (value == null)
            return;

        WorkingConfig.ActiveProfileId = value.Id;
        Panels.Clear();
        foreach (StreamPanel p in value.Panels.OrderBy(p => p.Order))
            Panels.Add(new PanelItemViewModel(p));

        SelectedPanel = Panels.FirstOrDefault();
        SelectedButton = SelectedPanel?.Buttons.FirstOrDefault();
        RebuildPreview();
    }

    partial void OnSelectedPanelChanged(PanelItemViewModel? value)
    {
        OnPropertyChanged(nameof(IsPanelSelected));
        OnPropertyChanged(nameof(IsNothingSelected));
    }

    partial void OnSelectedButtonChanged(ButtonItemViewModel? value)
    {
        if (value != null)
        {
            SelectedPanel = value.OwnerPanel;
            value.InspectDynamoGraph();
        }

        OnPropertyChanged(nameof(IsButtonSelected));
        OnPropertyChanged(nameof(IsPanelSelected));
        OnPropertyChanged(nameof(IsNothingSelected));
    }

    public void ShowBanner(string message, BannerSeverity severity = BannerSeverity.Info)
        => ActiveBanner = new NotificationBanner(message, severity);

    private void DismissBanner() => ActiveBanner = null;

    public void MarkDirty()
    {
        HasUnsavedChanges = true;
        RebuildPreview();
    }

    public void RebuildPreview()
    {
        PreviewPanels.Clear();
        if (SelectedProfile == null)
            return;

        SyncModelsFromViewModels();
        IReadOnlyList<PlannedUserPanel> planned = RibbonLayoutPlanner.PlanProfile(SelectedProfile);
        var vmById = Panels.SelectMany(p => p.Buttons).ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);

        foreach (PlannedUserPanel p in planned)
        {
            var previewPanel = new PreviewPanelViewModel(p.Id, p.Title);
            foreach (PlannedRibbonItem item in p.Items)
            {
                switch (item)
                {
                    case PlannedLargeButton large when vmById.TryGetValue(large.Button.Id, out ButtonItemViewModel? bvm):
                        previewPanel.Slots.Add(new PreviewSlotViewModel { IsLarge = true, LargeButton = bvm });
                        break;

                    case PlannedButtonStack stack:
                        var stacked = stack.Buttons
                            .Where(b => vmById.ContainsKey(b.Id))
                            .Select(b => vmById[b.Id])
                            .ToList();
                        if (stacked.Count > 0)
                            previewPanel.Slots.Add(new PreviewSlotViewModel { IsLarge = false, StackedButtons = stacked });
                        break;
                }
            }

            PreviewPanels.Add(previewPanel);
        }
    }

    public void SyncModelsFromViewModels()
    {
        WorkingConfig.TabTitle = string.IsNullOrWhiteSpace(TabTitle) ? "Stream" : TabTitle.Trim();
        WorkingConfig.ShowManagerPanel = ShowManagerPanel;

        if (SelectedProfile != null)
        {
            SelectedProfile.Panels.Clear();
            for (int i = 0; i < Panels.Count; i++)
            {
                PanelItemViewModel p = Panels[i];
                p.Model.Order = i;
                p.SyncOrderToModel();
                SelectedProfile.Panels.Add(p.Model);
            }
        }
    }

    public void AddProfile(string name)
    {
        var profile = new StreamProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Panels =
            [
                new StreamPanel
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Title = "My Scripts",
                    Order = 0,
                    IsVisible = true,
                },
            ],
        };
        WorkingConfig.Profiles.Add(profile);
        ReloadProfilesCollection(profile.Id);
        MarkDirty();
        ShowBanner($"Created profile '{name}'.", BannerSeverity.Success);
    }

    public void DuplicateSelectedProfile(string newName)
    {
        if (SelectedProfile == null)
            return;

        StreamProfile copy = SelectedProfile.DeepClone(preserveIds: false, newName: newName);
        copy.IsReadOnly = false;
        WorkingConfig.Profiles.Add(copy);
        ReloadProfilesCollection(copy.Id);
        MarkDirty();
        ShowBanner($"Duplicated profile as '{newName}'.", BannerSeverity.Success);
    }

    public void RenameSelectedProfile(string newName)
    {
        if (SelectedProfile == null)
            return;

        SelectedProfile.Name = newName;
        ReloadProfilesCollection(SelectedProfile.Id);
        MarkDirty();
        ShowBanner($"Renamed profile to '{newName}'.", BannerSeverity.Success);
    }

    public void DeleteSelectedProfile()
    {
        if (SelectedProfile == null)
            return;

        if (WorkingConfig.Profiles.Count <= 1)
        {
            ShowBanner("Cannot delete the last remaining profile.", BannerSeverity.Warning);
            return;
        }

        string removedName = SelectedProfile.Name;
        WorkingConfig.Profiles.Remove(SelectedProfile);
        ReloadProfilesCollection(WorkingConfig.Profiles[0].Id);
        MarkDirty();
        ShowBanner($"Deleted profile '{removedName}'.", BannerSeverity.Info);
    }

    public void AddImportedProfile(StreamProfile imported)
    {
        WorkingConfig.Profiles.Add(imported);
        ReloadProfilesCollection(imported.Id);
        MarkDirty();
        ShowBanner($"Imported profile '{imported.Name}' ({imported.Panels.Count} panel(s)).", BannerSeverity.Success);
    }

    public void AddPanel(string title)
    {
        if (SelectedProfile == null || SelectedProfile.IsReadOnly)
            return;

        var model = new StreamPanel
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = title,
            Order = Panels.Count,
            IsVisible = true,
        };
        var vm = new PanelItemViewModel(model);
        Panels.Add(vm);
        SelectedPanel = vm;
        SelectedButton = null;
        MarkDirty();
        ShowBanner($"Added panel '{title}'.", BannerSeverity.Success);
    }

    public PanelItemViewModel? EnsureTargetPanel()
    {
        if (IsProfileReadOnly || SelectedProfile == null)
            return null;

        if (SelectedPanel != null)
            return SelectedPanel;

        if (Panels.Count > 0)
        {
            SelectedPanel = Panels[0];
            return SelectedPanel;
        }

        AddPanel("My Scripts");
        return SelectedPanel;
    }

    public int AddScriptsToPanel(PanelItemViewModel panel, IEnumerable<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(filePaths);

        if (IsProfileReadOnly)
            return 0;

        int added = 0;
        foreach (string rawPath in filePaths)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath))
                continue;

            ScriptKind kind = FolderSyncService.InferScriptKind(rawPath);
            if (AddButtonToPanel(panel, kind, rawPath) != null)
                added++;
        }

        if (added > 0)
        {
            string noun = added == 1 ? "script" : "scripts";
            ShowBanner($"Added {added} {noun} to '{panel.Title}'.", BannerSeverity.Success);
        }

        return added;
    }

    public void ImportFolderAsPanel(string folderPath)
    {
        if (SelectedProfile == null || SelectedProfile.IsReadOnly)
            return;

        string panelTitle = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(panelTitle))
            panelTitle = "Imported Scripts";

        var model = new StreamPanel
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = panelTitle,
            Order = Panels.Count,
            IsVisible = true,
        };

        FolderSyncResult result = FolderSyncService.SyncPanel(
            model,
            folderPath,
            includeLispAndScripts: Host.SupportsLispAndScripts);
        var vm = new PanelItemViewModel(model);
        Panels.Add(vm);
        SelectedPanel = vm;
        SelectedButton = vm.Buttons.FirstOrDefault();
        MarkDirty();
        ShowBanner($"Imported {result.AddedCount} script(s) into panel '{panelTitle}'.", BannerSeverity.Success);
    }

    private void SyncSelectedPanelFolder()
    {
        if (SelectedPanel == null || string.IsNullOrWhiteSpace(SelectedPanel.SyncFolderPath))
            return;

        try
        {
            SelectedPanel.SyncOrderToModel();
            FolderSyncResult result = FolderSyncService.SyncPanel(
                SelectedPanel.Model,
                SelectedPanel.SyncFolderPath,
                includeLispAndScripts: Host.SupportsLispAndScripts);
            SelectedPanel.Buttons.Clear();
            foreach (StreamButton b in SelectedPanel.Model.Buttons)
                SelectedPanel.Buttons.Add(new ButtonItemViewModel(b, SelectedPanel));

            MarkDirty();
            ShowBanner(
                $"Folder sync complete: {result.AddedCount} added, {result.UpdatedCount} updated, {result.SkippedCount} unchanged.",
                BannerSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowBanner($"Folder sync failed: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void DeleteSelectedPanel()
    {
        if (SelectedPanel == null || IsProfileReadOnly)
            return;

        int idx = Panels.IndexOf(SelectedPanel);
        string title = SelectedPanel.Title;
        Panels.Remove(SelectedPanel);
        SelectedButton = null;
        SelectedPanel = Panels.Count > 0 ? Panels[Math.Clamp(idx, 0, Panels.Count - 1)] : null;
        MarkDirty();
        ShowBanner($"Deleted panel '{title}'.", BannerSeverity.Info);
    }

    private void MovePanelUp()
    {
        if (SelectedPanel == null || IsProfileReadOnly)
            return;

        int idx = Panels.IndexOf(SelectedPanel);
        if (idx <= 0) return;
        Panels.Move(idx, idx - 1);
        MarkDirty();
    }

    private void MovePanelDown()
    {
        if (SelectedPanel == null || IsProfileReadOnly)
            return;

        int idx = Panels.IndexOf(SelectedPanel);
        if (idx < 0 || idx >= Panels.Count - 1) return;
        Panels.Move(idx, idx + 1);
        MarkDirty();
    }

    public ButtonItemViewModel? AddButtonToPanel(PanelItemViewModel panel, ScriptKind kind, string scriptPath = "")
    {
        if (IsProfileReadOnly)
            return null;

        string title = "New Script";
        string tooltipTitle = string.Empty;
        string tooltipDesc = string.Empty;
        string iconKey = kind switch
        {
            ScriptKind.Dynamo => "ICO_DYNAMO",
            ScriptKind.AutoLisp => "ICO_LISP",
            ScriptKind.AutoCadScript => "ICO_SCRIPT",
            ScriptKind.DotNetDll => "ICO_DLL",
            ScriptKind.Command => "ICO_BOLT",
            _ => "ICO_PLAY",
        };

        if (!string.IsNullOrWhiteSpace(scriptPath) && kind != ScriptKind.Command)
        {
            string baseName = Path.GetFileNameWithoutExtension(scriptPath);
            if (kind == ScriptKind.Dynamo && File.Exists(scriptPath))
            {
                try
                {
                    DynamoGraphInfo info = DynamoGraphParser.ParseFile(scriptPath);
                    if (!string.IsNullOrWhiteSpace(info.Name))
                        baseName = info.Name;
                    tooltipDesc = info.Description;
                }
                catch
                {
                    // Use filename fallback.
                }
            }

            title = FolderSyncService.FormatButtonTitle(baseName);
            tooltipTitle = baseName;
        }
        else if (kind == ScriptKind.Command)
        {
            title = "Custom\nCommand";
        }

        var model = new StreamButton
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = title,
            ScriptType = kind,
            ScriptPath = scriptPath,
            TooltipTitle = tooltipTitle,
            TooltipDescription = tooltipDesc,
            Size = StreamButtonSize.Large,
            IconMode = StreamIconMode.BuiltIn,
            IconKey = iconKey,
            DynamoExecutionMode = DynamoExecutionMode.AutoDetectInputs,
            IsEnabled = true,
        };

        var vm = new ButtonItemViewModel(model, panel);
        panel.Buttons.Add(vm);
        panel.IsExpanded = true;
        SelectedPanel = panel;
        SelectedButton = vm;
        MarkDirty();
        return vm;
    }

    private void DuplicateSelectedButton()
    {
        if (SelectedButton == null || IsProfileReadOnly)
            return;

        PanelItemViewModel panel = SelectedButton.OwnerPanel;
        StreamButton copy = SelectedButton.Model.DeepClone(preserveIds: false);
        copy.Title = SelectedButton.Title + " Copy";
        var vm = new ButtonItemViewModel(copy, panel);
        int idx = panel.Buttons.IndexOf(SelectedButton);
        panel.Buttons.Insert(idx + 1, vm);
        SelectedButton = vm;
        MarkDirty();
    }

    private void DeleteSelectedButton()
    {
        if (SelectedButton == null || IsProfileReadOnly)
            return;

        PanelItemViewModel panel = SelectedButton.OwnerPanel;
        int idx = panel.Buttons.IndexOf(SelectedButton);
        panel.Buttons.Remove(SelectedButton);
        SelectedButton = panel.Buttons.Count > 0 ? panel.Buttons[Math.Clamp(idx, 0, panel.Buttons.Count - 1)] : null;
        MarkDirty();
    }

    private void MoveButtonUp()
    {
        if (SelectedButton == null || IsProfileReadOnly)
            return;

        PanelItemViewModel panel = SelectedButton.OwnerPanel;
        int idx = panel.Buttons.IndexOf(SelectedButton);
        if (idx <= 0) return;
        panel.Buttons.Move(idx, idx - 1);
        MarkDirty();
    }

    private void MoveButtonDown()
    {
        if (SelectedButton == null || IsProfileReadOnly)
            return;

        PanelItemViewModel panel = SelectedButton.OwnerPanel;
        int idx = panel.Buttons.IndexOf(SelectedButton);
        if (idx < 0 || idx >= panel.Buttons.Count - 1) return;
        panel.Buttons.Move(idx, idx + 1);
        MarkDirty();
    }

    public void MoveSelectedButtonToPanel(PanelItemViewModel targetPanel)
    {
        if (SelectedButton == null || IsProfileReadOnly || ReferenceEquals(SelectedButton.OwnerPanel, targetPanel))
            return;

        ButtonItemViewModel btn = SelectedButton;
        btn.OwnerPanel.Buttons.Remove(btn);
        btn.OwnerPanel = targetPanel;
        targetPanel.Buttons.Add(btn);
        SelectedPanel = targetPanel;
        SelectedButton = btn;
        MarkDirty();
    }

    private void ClearSavedInputs()
    {
        if (SelectedButton == null)
            return;

        SelectedButton.ClearSavedInputs();
        MarkDirty();
        ShowBanner("Cleared saved input values for this button.", BannerSeverity.Info);
    }

    private void TestRunSelectedButton()
    {
        if (SelectedButton == null)
            return;

        ApplyChanges();
        _onRunButton(SelectedButton);
    }

    private void ApplyChanges()
    {
        SyncModelsFromViewModels();
        _store.Save(WorkingConfig);

        // Update live reference in-place so AppEntry/Ribbon stay aligned.
        _liveConfig.TabTitle = WorkingConfig.TabTitle;
        _liveConfig.ActiveProfileId = WorkingConfig.ActiveProfileId;
        _liveConfig.ShowManagerPanel = WorkingConfig.ShowManagerPanel;
        _liveConfig.Profiles = WorkingConfig.Profiles.Select(p => p.DeepClone(preserveIds: true)).ToList();

        _onApplyToHost(_liveConfig);
        HasUnsavedChanges = false;
        RebuildPreview();
        ShowBanner($"Saved and updated ribbon tab '{_liveConfig.TabTitle}'.", BannerSeverity.Success);
    }

    private void ReloadProfilesCollection(string activeId)
    {
        Profiles.Clear();
        foreach (StreamProfile p in WorkingConfig.Profiles)
            Profiles.Add(p);

        SelectedProfile = Profiles.FirstOrDefault(p => string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase))
            ?? Profiles.FirstOrDefault();
    }
}
