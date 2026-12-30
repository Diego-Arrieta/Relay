using System.Windows;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Core.Ui.AutodeskTheme;

namespace Stream.UI.Views;

public partial class ExportPackageWindow : Window
{
    private readonly StreamProfile _profile;
    private readonly string? _targetHost;

    public ExportPackageWindow(StreamProfile profile, bool isDarkTheme, Window? owner = null, string? targetHost = null)
    {
        _profile = profile;
        _targetHost = targetHost;
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);
        InitializeComponent();
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);
        if (owner != null)
            Owner = owner;

        ProfileNameText.Text = $"Profile: {profile.Name} ({profile.Panels.Count} panel(s))";
        string safeName = new(profile.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        DestinationBox.Text = Path.Combine(docs, $"{safeName}.stream");
    }

    public string? ExportedPath { get; private set; }

    private void Browse_OnClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export Stream Profile Package",
            Filter = "Stream Package (*.stream)|*.stream|All files (*.*)|*.*",
            DefaultExt = ".stream",
            AddExtension = true,
            FileName = Path.GetFileName(DestinationBox.Text),
        };

        string? initialDir = Path.GetDirectoryName(DestinationBox.Text);
        if (!string.IsNullOrWhiteSpace(initialDir) && Directory.Exists(initialDir))
            dlg.InitialDirectory = initialDir;

        if (dlg.ShowDialog(this) == true)
            DestinationBox.Text = dlg.FileName;
    }

    private void Export_OnClick(object sender, RoutedEventArgs e)
    {
        string dest = DestinationBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(dest))
            return;

        try
        {
            var options = new StreamExportOptions(
                IncludeScripts: IncludeScriptsCheck.IsChecked == true,
                MarkReadOnly: MarkReadOnlyCheck.IsChecked == true,
                TargetHost: _targetHost);

            StreamPackageService.ExportProfile(_profile, dest, options);
            ExportedPath = dest;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Export failed:\n{ex.Message}",
                "Stream Export",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
