using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Core.Ui;
using Stream.Core.Ui.AutodeskTheme;
using Stream.UI.ViewModels;

namespace Stream.UI.Views;

public partial class StreamManagerWindow : Window
{
    private readonly StreamManagerViewModel _viewModel;
    private bool _isDarkTheme;
    private bool _initialized;

    public StreamManagerWindow(StreamManagerViewModel viewModel, bool isDarkTheme)
    {
        _viewModel = viewModel;
        _isDarkTheme = isDarkTheme;

        ApplyTheme(isDarkTheme);
        InitializeComponent();
        ApplyTheme(isDarkTheme);

        DataContext = viewModel;
        HeaderLogoImage.Source = IconCatalog.LoadBuiltInIcon("STREAM_MANAGER", 32);
        SubtitleText.Text = _viewModel.Host.Subtitle;
        _initialized = true;
    }

    public void ApplyTheme(bool isDarkTheme)
    {
        _isDarkTheme = isDarkTheme;
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);
    }

    private void Field_OnChanged(object sender, RoutedEventArgs e)
    {
        if (!_initialized) return;
        _viewModel.MarkDirty();
    }

    private void Field_OnChanged(object sender, TextChangedEventArgs e)
    {
        if (!_initialized) return;
        _viewModel.MarkDirty();
    }

    private void Field_OnChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;
        _viewModel.SelectedButton?.InspectDynamoGraph();
        _viewModel.MarkDirty();
    }

    private void NewProfile_OnClick(object sender, RoutedEventArgs e)
    {
        string? name = TextPromptWindow.Show("New Profile", "Enter a name for the new Stream profile:", "Project Profile", _isDarkTheme, this);
        if (!string.IsNullOrWhiteSpace(name))
            _viewModel.AddProfile(name);
    }

    private void DuplicateProfile_OnClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedProfile == null) return;
        string? name = TextPromptWindow.Show("Duplicate Profile", "Enter a name for the duplicated profile:", $"{_viewModel.SelectedProfile.Name} Copy", _isDarkTheme, this);
        if (!string.IsNullOrWhiteSpace(name))
            _viewModel.DuplicateSelectedProfile(name);
    }

    private void RenameProfile_OnClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedProfile == null) return;
        string? name = TextPromptWindow.Show("Rename Profile", "Enter a new name for this profile:", _viewModel.SelectedProfile.Name, _isDarkTheme, this);
        if (!string.IsNullOrWhiteSpace(name))
            _viewModel.RenameSelectedProfile(name);
    }

    private void DeleteProfile_OnClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedProfile == null) return;
        MessageBoxResult answer = System.Windows.MessageBox.Show(
            this,
            $"Delete profile '{_viewModel.SelectedProfile.Name}'?",
            "Stream",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes)
            _viewModel.DeleteSelectedProfile();
    }

    private void ImportPackage_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import Stream Package (.stream)",
                Filter = "Stream Package (*.stream)|*.stream|Zip archive (*.zip)|*.zip|All files (*.*)|*.*",
                CheckFileExists = true,
            };
            if (dlg.ShowDialog(this) != true)
                return;

            string? packageHost = StreamPackageService.InspectPackageHost(dlg.FileName);
            string currentHost = _viewModel.Host.Kind.ToString();
            if (!string.IsNullOrWhiteSpace(packageHost) &&
                !string.Equals(packageHost, currentHost, StringComparison.OrdinalIgnoreCase))
            {
                MessageBoxResult confirm = System.Windows.MessageBox.Show(
                    this,
                    $"This .stream package was exported for '{packageHost}', but you are running Stream for '{_viewModel.Host.HostName}'.\nSome scripts or commands may not work here. Import anyway?",
                    "Stream",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes)
                    return;
            }

            StreamProfile imported = StreamPackageService.ImportProfile(dlg.FileName, _viewModel.Paths, makeNewIds: true);
            _viewModel.AddImportedProfile(imported);
        }
        catch (Exception ex)
        {
            StreamLog.Error("UI", "Package import failed.", ex);
            _viewModel.ShowBanner($"Package import failed: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void ExportPackage_OnClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedProfile == null) return;
        _viewModel.SyncModelsFromViewModels();
        var dlg = new ExportPackageWindow(
            _viewModel.SelectedProfile,
            _isDarkTheme,
            this,
            _viewModel.Host.Kind.ToString());
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.ExportedPath))
            _viewModel.ShowBanner($"Exported profile to '{Path.GetFileName(dlg.ExportedPath)}'.", BannerSeverity.Success);
    }

    private void AddPanel_OnClick(object sender, RoutedEventArgs e)
    {
        string? title = TextPromptWindow.Show("New Panel", "Enter a title for the ribbon panel:", "Tools", _isDarkTheme, this);
        if (!string.IsNullOrWhiteSpace(title))
            _viewModel.AddPanel(title);
    }

    private void ImportFolder_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = $"Select folder containing {_viewModel.Host.DefaultFolderSyncExtensionsLabel} scripts",
                Multiselect = false,
            };
            if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName))
                return;

            _viewModel.ImportFolderAsPanel(dlg.FolderName);
        }
        catch (Exception ex)
        {
            StreamLog.Error("UI", "Folder import failed.", ex);
            _viewModel.ShowBanner($"Folder import failed: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void AddScript_OnClick(object sender, RoutedEventArgs e)
    {
        BrowseAndAddScripts(_viewModel.EnsureTargetPanel());
    }

    private void AddScriptToPanel_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PanelItemViewModel panel })
            return;

        BrowseAndAddScripts(panel);
    }

    private void AddCommandButton_OnClick(object sender, RoutedEventArgs e)
    {
        PanelItemViewModel? panel = _viewModel.EnsureTargetPanel();
        if (panel == null) return;

        _viewModel.AddButtonToPanel(panel, ScriptKind.Command);
    }

    private void BrowseAndAddScripts(PanelItemViewModel? targetPanel)
    {
        if (targetPanel == null)
        {
            _viewModel.ShowBanner("This profile is read-only. Duplicate or switch profiles to add scripts.", BannerSeverity.Warning);
            return;
        }

        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Dynamo (.dyn) or script file(s) to add",
                Filter = _viewModel.Host.ScriptFileDialogFilter,
                Multiselect = true,
                CheckFileExists = true,
            };

            if (dlg.ShowDialog(this) != true || dlg.FileNames.Length == 0)
                return;

            _viewModel.AddScriptsToPanel(targetPanel, dlg.FileNames);
        }
        catch (Exception ex)
        {
            StreamLog.Error("UI", "Failed to add script to panel.", ex);
            _viewModel.ShowBanner($"Could not add script: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void Window_OnDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (!_viewModel.CanEditProfile || !e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = System.Windows.DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Window_OnDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (!_viewModel.CanEditProfile || e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] paths)
            return;

        try
        {
            var folders = paths.Where(Directory.Exists).ToList();
            foreach (string folder in folders)
                _viewModel.ImportFolderAsPanel(folder);

            var files = paths
                .Where(p => File.Exists(p) && _viewModel.Host.SupportedExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (files.Count > 0)
            {
                PanelItemViewModel? panel = _viewModel.EnsureTargetPanel();
                if (panel != null)
                    _viewModel.AddScriptsToPanel(panel, files);
            }
        }
        catch (Exception ex)
        {
            StreamLog.Error("UI", "Drag-and-drop import failed.", ex);
            _viewModel.ShowBanner($"Drop failed: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void PanelHeader_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PanelItemViewModel panel })
        {
            _viewModel.SelectedButton = null;
            _viewModel.SelectedPanel = panel;
        }
    }

    private void ButtonItem_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ButtonItemViewModel btn })
            _viewModel.SelectedButton = btn;
    }

    private void PreviewButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ButtonItemViewModel btn })
            _viewModel.SelectedButton = btn;
    }

    private void BrowseScript_OnClick(object sender, RoutedEventArgs e)
    {
        ButtonItemViewModel? btn = _viewModel.SelectedButton;
        if (btn == null) return;

        try
        {
            string? initialDir = null;
            if (!string.IsNullOrWhiteSpace(btn.ScriptPath))
            {
                string? dir = Path.GetDirectoryName(btn.ScriptPath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    initialDir = dir;
            }

            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select script file",
                Filter = _viewModel.Host.ScriptFileDialogFilter,
                CheckFileExists = true,
            };
            if (initialDir != null)
                dlg.InitialDirectory = initialDir;

            if (dlg.ShowDialog(this) != true)
                return;

            ScriptKind kind = FolderSyncService.InferScriptKind(dlg.FileName);
            btn.ScriptType = kind;
            btn.ScriptPath = dlg.FileName;

            if (kind == ScriptKind.Dynamo)
            {
                try
                {
                    DynamoGraphInfo info = DynamoGraphParser.ParseFile(dlg.FileName);
                    string baseName = !string.IsNullOrWhiteSpace(info.Name)
                        ? info.Name
                        : Path.GetFileNameWithoutExtension(dlg.FileName);

                    if (string.Equals(btn.Title, "New Script", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrWhiteSpace(btn.Title))
                    {
                        btn.Title = FolderSyncService.FormatButtonTitle(baseName);
                    }

                    if (string.IsNullOrWhiteSpace(btn.TooltipTitle))
                        btn.TooltipTitle = baseName;

                    if (string.IsNullOrWhiteSpace(btn.TooltipDescription) && !string.IsNullOrWhiteSpace(info.Description))
                        btn.TooltipDescription = info.Description;
                }
                catch
                {
                    // Keep existing metadata if the .dyn fails to parse.
                }
            }

            btn.InspectDynamoGraph();
            _viewModel.MarkDirty();
        }
        catch (Exception ex)
        {
            StreamLog.Error("UI", "Browse script failed.", ex);
            _viewModel.ShowBanner($"Could not select script: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void PickIcon_OnClick(object sender, RoutedEventArgs e)
    {
        ButtonItemViewModel? btn = _viewModel.SelectedButton;
        if (btn == null) return;

        var picker = new IconPickerWindow(btn.Model.IconKey, _viewModel.Paths.IconsDirectory, _isDarkTheme, this);
        if (picker.ShowDialog() != true)
            return;

        btn.Model.IconMode = picker.SelectedMode;
        if (picker.SelectedMode == StreamIconMode.CustomFile)
        {
            btn.Model.CustomIconPath = picker.SelectedCustomIconPath;
        }
        else
        {
            btn.Model.IconKey = picker.SelectedIconKey;
        }

        btn.RefreshPreview();
        _viewModel.MarkDirty();
    }

    private void BrowseSyncFolder_OnClick(object sender, RoutedEventArgs e)
    {
        PanelItemViewModel? panel = _viewModel.SelectedPanel;
        if (panel == null) return;

        try
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Select folder to link to this panel",
                Multiselect = false,
            };
            if (!string.IsNullOrWhiteSpace(panel.SyncFolderPath) && Directory.Exists(panel.SyncFolderPath))
                dlg.InitialDirectory = panel.SyncFolderPath;

            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
            {
                panel.SyncFolderPath = dlg.FolderName;
                _viewModel.MarkDirty();
            }
        }
        catch (Exception ex)
        {
            StreamLog.Error("UI", "Browse sync folder failed.", ex);
            _viewModel.ShowBanner($"Could not select folder: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void OpenLogs_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            string logPath = StreamLog.CurrentLogFilePath;
            if (File.Exists(logPath))
                Process.Start(new ProcessStartInfo(logPath) { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("explorer.exe", StreamLog.LogDirectory) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _viewModel.ShowBanner($"Could not open logs: {ex.Message}", BannerSeverity.Error);
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Close();
}
