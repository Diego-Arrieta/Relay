using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Core.Ui.AutodeskTheme;
using Stream.Ribbon;
using Stream.UI.ViewModels;
using Stream.UI.Views;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using AcadUiApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Stream.UI;

public static class StreamManagerHost
{
    private static StreamManagerWindow? s_window;
    private static bool s_themeHooked;

    public static void Show()
    {
        if (!s_themeHooked)
        {
            AppEntry.ThemeService.ThemeChanged += OnThemeChanged;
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

        string? hostVersion = null;
        try { hostVersion = AcadApp.Version.ToString(); } catch { }

        var vm = new StreamManagerViewModel(
            AppEntry.ConfigStore,
            AppEntry.CurrentConfig,
            onApplyToHost: updated => StreamRibbonService.Rebuild(updated),
            onRunButton: btn =>
            {
                ScriptExecutionService.ExecuteButton(
                    btn.Model,
                    AppEntry.ConfigStore,
                    AppEntry.CurrentConfig,
                    AppEntry.ThemeService.IsDarkTheme);
            },
            host: HostDescriptor.CreateCivil3D(hostVersion));

        s_window = new StreamManagerWindow(vm, AppEntry.ThemeService.IsDarkTheme);
        s_window.Closed += (_, _) => s_window = null;
        AcadUiApp.ShowModelessWindow(s_window);
    }

    public static void Terminate()
    {
        if (s_themeHooked)
        {
            AppEntry.ThemeService.ThemeChanged -= OnThemeChanged;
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
    {
        s_window?.ApplyTheme(isDark);
    }
}
