using Stream.Core.Models;

namespace Stream.Core.Storage;

public sealed class StreamPaths
{
    public StreamPaths(
        string? baseDirectory = null,
        string? tempRunsDirectory = null,
        StreamHostKind hostKind = StreamHostKind.Civil3D)
    {
        BaseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? ResolveDefaultBaseDirectory(hostKind)
            : baseDirectory;
        ConfigFilePath = Path.Combine(BaseDirectory, "config.json");
        IconsDirectory = Path.Combine(BaseDirectory, "icons");
        PackagesDirectory = Path.Combine(BaseDirectory, "packages");
        TempRunsDirectory = string.IsNullOrWhiteSpace(tempRunsDirectory)
            ? ResolveDefaultTempRunsDirectory(hostKind)
            : tempRunsDirectory;
    }

    public string BaseDirectory { get; }
    public string ConfigFilePath { get; }
    public string IconsDirectory { get; }
    public string PackagesDirectory { get; }
    public string TempRunsDirectory { get; }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(IconsDirectory);
        Directory.CreateDirectory(PackagesDirectory);
        Directory.CreateDirectory(TempRunsDirectory);
    }

    public void CleanupStaleTempRuns(TimeSpan maxAge)
    {
        try
        {
            if (!Directory.Exists(TempRunsDirectory))
                return;

            DateTime cutoff = DateTime.UtcNow - maxAge;
            foreach (string file in Directory.GetFiles(TempRunsDirectory, "*.dyn"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                        File.Delete(file);
                }
                catch
                {
                    // Ignore files still held open by Dynamo.
                }
            }
        }
        catch
        {
            // Never break startup on temp cleanup.
        }
    }

    private static string ResolveDefaultBaseDirectory(StreamHostKind hostKind)
    {
        string? custom = Environment.GetEnvironmentVariable("STREAM_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(custom))
            return custom.Trim();

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return hostKind == StreamHostKind.Revit
            ? Path.Combine(appData, "Stream", "Revit")
            : Path.Combine(appData, "Stream");
    }

    private static string ResolveDefaultTempRunsDirectory(StreamHostKind hostKind)
    {
        return hostKind == StreamHostKind.Revit
            ? Path.Combine(Path.GetTempPath(), "Stream", "Revit", "runs")
            : Path.Combine(Path.GetTempPath(), "Stream", "runs");
    }
}
