using Autodesk.Revit.UI;
using Stream.Core.Diagnostics;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.Core.Ui.AutodeskTheme;
using Stream.Revit.Execution;
using Stream.Revit.Ribbon;
using Stream.Revit.Theme;
using Stream.Revit.UI;

namespace Stream.Revit;

public sealed class RevitAppEntry : IExternalApplication
{
    public static StreamConfigStore ConfigStore { get; private set; } = new(StreamHostKind.Revit);
    public static StreamConfig CurrentConfig { get; set; } = StreamConfig.CreateDefault();
    public static IAutodeskThemeService ThemeService { get; private set; } = new RevitThemeService();
    public static StreamRevitExternalEventHandler EventHandler { get; } = new();

    public Result OnStartup(UIControlledApplication application)
    {
        string version = typeof(RevitAppEntry).Assembly.GetName().Version?.ToString() ?? "0.4.0";
        StreamLog.Initialize(version, hostSubdirectory: "Revit");

        using OperationScope scope = StreamLog.BeginOperation(
            "RevitStartup",
            "OnStartup",
            $"version={version} revit={application.ControlledApplication.VersionNumber}");

        try
        {
            RevitAssemblyBootstrap.Install();

            ConfigStore = new StreamConfigStore(StreamHostKind.Revit);
            ConfigStore.Paths.EnsureDirectories();
            ConfigStore.Paths.CleanupStaleTempRuns(TimeSpan.FromHours(12));
            CurrentConfig = ConfigStore.Load();

            ThemeService = new RevitThemeService(application);
            ThemeService.Initialize();

            EventHandler.Initialize();
            RevitRibbonService.Install(application, CurrentConfig);

            scope.Complete($"Stream for Revit initialized with profile '{CurrentConfig.GetActiveProfile().Name}'");
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            scope.Fail(ex, "RevitAppEntry.OnStartup failed", notifyEditor: false);
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        StreamLog.Info("RevitStartup", "Stream for Revit shutting down.");
        RevitManagerHost.Terminate();
        ThemeService.Dispose();
        RevitAssemblyBootstrap.Uninstall();
        return Result.Succeeded;
    }
}
