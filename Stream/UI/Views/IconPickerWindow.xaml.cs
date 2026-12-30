using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Stream.Core.Models;
using Stream.Core.Ui;
using Stream.Core.Ui.AutodeskTheme;

namespace Stream.UI.Views;

public sealed record IconPickerItem(string Key, string DisplayName, string Category, BitmapImage? Preview);

public partial class IconPickerWindow : Window
{
    private readonly List<IconPickerItem> _allItems;
    private readonly string _iconsDirectory;

    public IconPickerWindow(string currentKey, string iconsDirectory, bool isDarkTheme, Window? owner = null)
    {
        _iconsDirectory = iconsDirectory;
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);
        InitializeComponent();
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);
        if (owner != null)
            Owner = owner;

        _allItems = IconCatalog.ScriptIcons
            .Select(entry => new IconPickerItem(entry.Key, entry.DisplayName, entry.Category, IconCatalog.LoadBuiltInIcon(entry.Key, 32)))
            .ToList();

        IconList.ItemsSource = _allItems;
        IconList.SelectedItem = _allItems.FirstOrDefault(i => string.Equals(i.Key, currentKey, StringComparison.OrdinalIgnoreCase))
            ?? _allItems.FirstOrDefault();
    }

    public StreamIconMode SelectedMode { get; private set; } = StreamIconMode.BuiltIn;
    public string SelectedIconKey { get; private set; } = IconCatalog.DefaultIconKey;
    public string? SelectedCustomIconPath { get; private set; }

    private void SearchBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        string filter = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(filter))
        {
            IconList.ItemsSource = _allItems;
            return;
        }

        IconList.ItemsSource = _allItems
            .Where(i => i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                        i.Category.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                        i.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void BrowseCustom_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select custom button icon",
                Filter = "Image files (*.png;*.jpg;*.jpeg;*.ico)|*.png;*.jpg;*.jpeg;*.ico|All files (*.*)|*.*",
                CheckFileExists = true,
            };

            if (dlg.ShowDialog(this) != true)
                return;

            string importedPath = IconCatalog.ImportCustomIcon(dlg.FileName, _iconsDirectory);
            SelectedMode = StreamIconMode.CustomFile;
            SelectedCustomIconPath = importedPath;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Could not load custom icon:\n{ex.Message}",
                "Stream Icon Picker",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void IconList_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IconList.SelectedItem is IconPickerItem item)
        {
            SelectedMode = StreamIconMode.BuiltIn;
            SelectedIconKey = item.Key;
            DialogResult = true;
            Close();
        }
    }

    private void OkButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (IconList.SelectedItem is not IconPickerItem item)
            return;

        SelectedMode = StreamIconMode.BuiltIn;
        SelectedIconKey = item.Key;
        DialogResult = true;
        Close();
    }
}
