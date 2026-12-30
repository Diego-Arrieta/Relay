using System.Windows;
using Stream.Core.Ui.AutodeskTheme;

namespace Stream.UI.Views;

public partial class TextPromptWindow : Window
{
    public TextPromptWindow(string title, string prompt, string initialValue, bool isDarkTheme, Window? owner = null)
    {
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);
        InitializeComponent();
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);

        Title = title;
        PromptLabel.Text = prompt;
        InputBox.Text = initialValue;
        InputBox.SelectAll();
        if (owner != null)
            Owner = owner;

        Loaded += (_, _) => InputBox.Focus();
    }

    public string ResultText => InputBox.Text.Trim();

    private void OkButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(InputBox.Text))
            return;

        DialogResult = true;
        Close();
    }

    public static string? Show(string title, string prompt, string initialValue, bool isDarkTheme, Window? owner = null)
    {
        var dlg = new TextPromptWindow(title, prompt, initialValue, isDarkTheme, owner);
        return dlg.ShowDialog() == true ? dlg.ResultText : null;
    }
}
