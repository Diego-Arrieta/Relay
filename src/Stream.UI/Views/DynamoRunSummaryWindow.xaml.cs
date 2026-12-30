using System.Windows;
using System.Windows.Media;
using Stream.Core.Dynamo;
using Stream.Core.Ui.AutodeskTheme;

namespace Stream.UI.Views;

public partial class DynamoRunSummaryWindow : Window
{
    private readonly DynamoRunResult _result;

    public DynamoRunSummaryWindow(DynamoRunResult result, bool isDarkTheme)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        ApplyTheme(isDarkTheme);
        InitializeComponent();
        ApplyTheme(isDarkTheme);

        Title = $"Dynamo Summary — {result.DisplayName}";
        GraphTitleText.Text = result.DisplayName;
        ElapsedText.Text = $"Execution time: {result.ElapsedLabel}";
        StatusBadgeText.Text = result.StatusLabel;

        string bannerKey = !result.Succeeded
            ? "ErrorBannerBrush"
            : result.HasWarnings
                ? "WarningBannerBrush"
                : "SuccessBannerBrush";
        string borderKey = !result.Succeeded
            ? "ErrorBrush"
            : result.HasWarnings
                ? "WarningBrush"
                : "SuccessBrush";

        if (Resources[bannerKey] is System.Windows.Media.Brush bg)
            StatusBadge.Background = bg;
        if (Resources[borderKey] is System.Windows.Media.Brush br)
        {
            StatusBadge.BorderBrush = br;
            StatusBadge.BorderThickness = new Thickness(1);
        }

        if (result.HasError)
        {
            ErrorSection.Visibility = Visibility.Visible;
            ErrorText.Text = result.ErrorMessage;
        }

        if (result.HasOutputs)
        {
            OutputsSection.Visibility = Visibility.Visible;
            OutputsList.ItemsSource = result.Outputs;
        }

        if (result.HasPreflightIssues)
        {
            PreflightSection.Visibility = Visibility.Visible;
            PreflightList.ItemsSource = result.PreflightIssues;
        }

        if (result.HasWarnings)
        {
            WarningsSection.Visibility = Visibility.Visible;
            WarningsHeader.Text = result.TotalWarningCount == result.WarningGroups.Count
                ? $"Warnings ({result.TotalWarningCount})"
                : $"Warnings ({result.TotalWarningCount} total, {result.WarningGroups.Count} unique)";
            WarningsList.ItemsSource = result.WarningGroups;
        }
    }

    public void ApplyTheme(bool isDarkTheme) =>
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);

    private void CopyButton_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(_result.BuildClipboardReport());
            CopyButton.Content = "Copied!";
        }
        catch
        {
            CopyButton.Content = "Copy failed";
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
