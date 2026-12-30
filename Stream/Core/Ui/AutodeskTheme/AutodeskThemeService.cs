using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Stream.Core.Ui.AutodeskTheme;

public interface IAutodeskThemeService : IDisposable
{
    bool IsDarkTheme { get; }
    event EventHandler<bool>? ThemeChanged;
    void Initialize();
}

/// <summary>
/// Tracks Civil 3D's COLORTHEME system variable (0 = Dark, 1 = Light) and notifies WPF views.
/// </summary>
public sealed class AutodeskThemeService : IAutodeskThemeService
{
    private readonly Dispatcher _uiDispatcher;
    private bool _isSubscribed;
    private bool _disposed;

    public AutodeskThemeService()
    {
        _uiDispatcher = Dispatcher.CurrentDispatcher;
    }

    public bool IsDarkTheme { get; private set; } = true;

    public event EventHandler<bool>? ThemeChanged;

    public void Initialize()
    {
        IsDarkTheme = ReadColorTheme();
        if (!_isSubscribed)
        {
            AcadApp.SystemVariableChanged += OnSystemVariableChanged;
            _isSubscribed = true;
        }
    }

    private void OnSystemVariableChanged(object? sender, SystemVariableChangedEventArgs e)
    {
        if (_disposed || !string.Equals(e.Name, "COLORTHEME", StringComparison.OrdinalIgnoreCase))
            return;

        bool dark = ReadColorTheme();
        if (dark == IsDarkTheme)
            return;

        IsDarkTheme = dark;
        if (_uiDispatcher.CheckAccess())
            ThemeChanged?.Invoke(this, IsDarkTheme);
        else
            _uiDispatcher.BeginInvoke(DispatcherPriority.Normal, () => ThemeChanged?.Invoke(this, IsDarkTheme));
    }

    private static bool ReadColorTheme()
    {
        try
        {
            object? val = AcadApp.GetSystemVariable("COLORTHEME");
            if (val is not null && int.TryParse(val.ToString(), out int themeCode))
                return themeCode == 0;
        }
        catch
        {
            // Fallback to dark theme during startup.
        }

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_isSubscribed)
        {
            AcadApp.SystemVariableChanged -= OnSystemVariableChanged;
            _isSubscribed = false;
        }
    }
}
