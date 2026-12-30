using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.Runtime;
using Stream.Core.Diagnostics;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Core.Ui.AutodeskTheme;
using Stream.Ribbon;
using Stream.UI;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(Stream.AppEntry))]
[assembly: InternalsVisibleTo("Stream.Core.Tests")]

namespace Stream;

public sealed class AppEntry : IExtensionApplication
{
    public static StreamConfigStore ConfigStore { get; private set; } = new();
    public static StreamConfig CurrentConfig { get; set; } = StreamConfig.CreateDefault();
    public static IAutodeskThemeService ThemeService { get; private set; } = new AutodeskThemeService();

    public void Initialize()
    {
        string version = typeof(AppEntry).Assembly.GetName().Version?.ToString() ?? "1.0.0";
        StreamLog.Initialize(
            version,
            drawingContextProvider: static () =>
            {
                try { return AcadApp.DocumentManager.MdiActiveDocument?.Name; }
                catch { return null; }
            },
            commandLineNotifier: static message =>
            {
                try { AcadApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n[Stream] {message}"); }
                catch { /* ignore */ }
            });

        using OperationScope scope = StreamLog.BeginOperation("Startup", "Initialize", $"version={version}");
        try
        {
            AssemblyBootstrap.Install();

            ConfigStore = new StreamConfigStore();
            ConfigStore.Paths.EnsureDirectories();
            ConfigStore.Paths.CleanupStaleTempRuns(TimeSpan.FromHours(12));
            CurrentConfig = ConfigStore.Load();

            ThemeService = new AutodeskThemeService();
            ThemeService.Initialize();

            StreamRibbonService.Install(CurrentConfig);
            scope.Complete($"Stream initialized with profile '{CurrentConfig.GetActiveProfile().Name}'");
        }
        catch (System.Exception ex)
        {
            scope.Fail(ex, "AppEntry.Initialize failed", notifyEditor: true);
            throw;
        }
    }

    public void Terminate()
    {
        StreamLog.Info("Startup", "Stream terminating.");
        StreamManagerHost.Terminate();
        ThemeService.Dispose();
        AssemblyBootstrap.Uninstall();
    }
}
