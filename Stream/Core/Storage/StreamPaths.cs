namespace Stream.Core.Storage;

public sealed class StreamPaths
{
    public StreamPaths(string? baseDirectory = null, string? tempRunsDirectory = null)
    {
        BaseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? ResolveDefaultBaseDirectory()
            : baseDirectory;
        ConfigFilePath = Path.Combine(BaseDirectory, "config.json");
        IconsDirectory = Path.Combine(BaseDirectory, "icons");
        PackagesDirectory = Path.Combine(BaseDirectory, "packages");
        TempRunsDirectory = string.IsNullOrWhiteSpace(tempRunsDirectory)
            ? Path.Combine(Path.GetTempPath(), "Stream", "runs")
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

    private static string ResolveDefaultBaseDirectory()
    {
        string? custom = Environment.GetEnvironmentVariable("STREAM_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(custom))
            return custom.Trim();

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Stream");
    }
}
