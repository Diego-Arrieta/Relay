using System.Windows.Interop;
using Autodesk.Revit.UI;
using Stream.Core.Models;
using Stream.Revit.Execution;
using Stream.Revit.Ribbon;
using Stream.UI.ViewModels;
using Stream.UI.Views;

namespace Stream.Revit.UI;

public static class RevitManagerHost
{
    private static StreamManagerWindow? s_window;
    private static bool s_themeHooked;

    public static void Show(UIApplication uiApp)
    {
        if (!s_themeHooked)
        {
            RevitAppEntry.ThemeService.ThemeChanged += OnThemeChanged;
            s_themeHooked = true;
        }

        if (s_window != null)
        {
            try
            {
                if (s_window.WindowState == System.Windows.WindowState.Minimized)
                    s_window.WindowState = System.Windows.WindowState.Normal;
                s_window.Activate();
                return;
            }
            catch
            {
                s_window = null;
            }
        }

        string version = uiApp.Application.VersionNumber;
        var vm = new StreamManagerViewModel(
            RevitAppEntry.ConfigStore,
            RevitAppEntry.CurrentConfig,
            onApplyToHost: updated => RevitRibbonService.Rebuild(updated),
            onRunButton: btn =>
            {
                RevitScriptExecutionService.ExecuteButton(
                    btn.Model,
                    RevitAppEntry.ConfigStore,
                    RevitAppEntry.CurrentConfig,
                    RevitAppEntry.ThemeService.IsDarkTheme);
            },
            host: HostDescriptor.CreateRevit(version));

        s_window = new StreamManagerWindow(vm, RevitAppEntry.ThemeService.IsDarkTheme);
        if (uiApp.MainWindowHandle != IntPtr.Zero)
            new WindowInteropHelper(s_window).Owner = uiApp.MainWindowHandle;

        s_window.Closed += (_, _) => s_window = null;
        s_window.Show();
    }

    public static void Terminate()
    {
        if (s_themeHooked)
        {
            RevitAppEntry.ThemeService.ThemeChanged -= OnThemeChanged;
            s_themeHooked = false;
        }

        if (s_window != null)
        {
            try { s_window.Close(); }
            catch { /* ignore during shutdown */ }
            s_window = null;
        }
    }

    private static void OnThemeChanged(object? sender, bool isDark)
        => s_window?.ApplyTheme(isDark);
}
