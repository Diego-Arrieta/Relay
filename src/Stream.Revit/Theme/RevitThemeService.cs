using System.Windows.Threading;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Stream.Core.Ui.AutodeskTheme;

namespace Stream.Revit.Theme;

/// <summary>
/// Tracks Revit's UIThemeManager.CurrentTheme (Dark / Light) and notifies WPF views live.
/// </summary>
public sealed class RevitThemeService : IAutodeskThemeService
{
    private readonly UIControlledApplication? _uiControlledApp;
    private readonly Dispatcher _uiDispatcher;
    private bool _isSubscribed;
    private bool _disposed;

    public RevitThemeService(UIControlledApplication? uiControlledApp = null)
    {
        _uiControlledApp = uiControlledApp;
        _uiDispatcher = Dispatcher.CurrentDispatcher;
    }

    public bool IsDarkTheme { get; private set; } = true;

    public event EventHandler<bool>? ThemeChanged;

    public void Initialize()
    {
        IsDarkTheme = ReadCurrentTheme();
        if (!_isSubscribed && _uiControlledApp != null)
        {
            _uiControlledApp.ThemeChanged += OnRevitThemeChanged;
            _isSubscribed = true;
        }
    }

    private void OnRevitThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        if (_disposed)
            return;

        bool dark = ReadCurrentTheme();
        if (dark == IsDarkTheme)
            return;

        IsDarkTheme = dark;
        if (_uiDispatcher.CheckAccess())
            ThemeChanged?.Invoke(this, IsDarkTheme);
        else
            _uiDispatcher.BeginInvoke(DispatcherPriority.Normal, () => ThemeChanged?.Invoke(this, IsDarkTheme));
    }

    private static bool ReadCurrentTheme()
    {
        try
        {
            return UIThemeManager.CurrentTheme == UITheme.Dark;
        }
        catch
        {
            return true;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_isSubscribed && _uiControlledApp != null)
        {
            try { _uiControlledApp.ThemeChanged -= OnRevitThemeChanged; }
            catch { /* ignore during shutdown */ }
            _isSubscribed = false;
        }
    }
}
