using System.Windows;
using Stream.Core.Models;
using Stream.Core.Ui;
using Stream.Core.Ui.AutodeskTheme;
using Stream.UI.ViewModels;

namespace Stream.UI.Views;

public enum DynamoInputsDialogAction
{
    Cancel,
    Run,
    PickFromHost,
    OpenInPlayer,
}

public partial class DynamoInputsWindow : Window
{
    private readonly Action<DynamoInputsViewModel>? _runRequested;
    private readonly Action<DynamoInputItemViewModel> _pickHandler;

    public DynamoInputsWindow(
        StreamButton button,
        DynamoInputsViewModel viewModel,
        bool isDarkTheme,
        Action<DynamoInputsViewModel>? runRequested = null)
    {
        ApplyTheme(isDarkTheme);
        InitializeComponent();
        ApplyTheme(isDarkTheme);
        DataContext = viewModel;
        ViewModel = viewModel;
        _runRequested = runRequested;
        Title = $"Run — {viewModel.ButtonTitle}";
        ScriptIconImage.Source = IconCatalog.LoadButtonIcon(button, 32);

        _pickHandler = OnPickRequested;
        ViewModel.PickRequested += _pickHandler;
        Closed += (_, _) => ViewModel.PickRequested -= _pickHandler;
    }

    public DynamoInputsViewModel ViewModel { get; }
    public DynamoInputsDialogAction SelectedAction { get; private set; } = DynamoInputsDialogAction.Cancel;
    public DynamoInputItemViewModel? PendingPickItem { get; private set; }

    public void ApplyTheme(bool isDarkTheme) =>
        AutodeskThemeHelper.ApplyTheme(Resources, isDarkTheme);

    private void OnPickRequested(DynamoInputItemViewModel item)
    {
        PendingPickItem = item;
        SelectedAction = DynamoInputsDialogAction.PickFromHost;
        DialogResult = true;
        Close();
    }

    private void RunButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.ValidateBeforeRun())
            return;

        SelectedAction = DynamoInputsDialogAction.Run;
        if (_runRequested != null)
        {
            _runRequested.Invoke(ViewModel);
            if (!ViewModel.CloseAfterRun)
                return;
        }

        DialogResult = true;
        Close();
    }

    private void OpenPlayerButton_OnClick(object sender, RoutedEventArgs e)
    {
        SelectedAction = DynamoInputsDialogAction.OpenInPlayer;
        DialogResult = true;
        Close();
    }

    private void CancelButton_OnClick(object sender, RoutedEventArgs e)
    {
        SelectedAction = DynamoInputsDialogAction.Cancel;
        DialogResult = false;
        Close();
    }
}
