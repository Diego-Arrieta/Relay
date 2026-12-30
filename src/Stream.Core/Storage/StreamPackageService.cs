using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stream.Core.Models;

namespace Stream.Core.Storage;

public sealed record StreamExportOptions(
    bool IncludeScripts = true,
    bool MarkReadOnly = false,
    string? TargetHost = null);

public sealed class StreamPackageManifest
{
    public int FormatVersion { get; set; } = 1;
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public bool ScriptsEmbedded { get; set; }
    public string? TargetHost { get; set; }
    public StreamProfile Profile { get; set; } = new();
}

public static class StreamPackageService
{
    private const string ManifestEntryName = "manifest.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void ExportProfile(
        StreamProfile profile,
        string destinationZipPath,
        StreamExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (string.IsNullOrWhiteSpace(destinationZipPath))
            throw new ArgumentException("Destination path is required.", nameof(destinationZipPath));

        options ??= new StreamExportOptions();
        StreamProfile clone = profile.DeepClone(preserveIds: true);
        clone.IsReadOnly = options.MarkReadOnly;

        string? dir = Path.GetDirectoryName(destinationZipPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        if (File.Exists(destinationZipPath))
            File.Delete(destinationZipPath);

        using var archive = ZipFile.Open(destinationZipPath, ZipArchiveMode.Create);
        var copiedIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (StreamPanel panel in clone.Panels)
        {
            foreach (StreamButton button in panel.Buttons)
            {
                if (options.IncludeScripts &&
                    button.ScriptType != ScriptKind.Command &&
                    !string.IsNullOrWhiteSpace(button.ScriptPath) &&
                    File.Exists(button.ScriptPath))
                {
                    string fileName = Path.GetFileName(button.ScriptPath);
                    string entryPath = $"scripts/{button.Id}/{fileName}";
                    archive.CreateEntryFromFile(button.ScriptPath, entryPath, CompressionLevel.Optimal);
                    button.ScriptPath = entryPath;
                }

                if (button.IconMode == StreamIconMode.CustomFile &&
                    !string.IsNullOrWhiteSpace(button.CustomIconPath) &&
                    File.Exists(button.CustomIconPath))
                {
                    string iconFileName = Path.GetFileName(button.CustomIconPath);
                    string entryPath = $"icons/{iconFileName}";
                    if (copiedIcons.Add(entryPath))
                        archive.CreateEntryFromFile(button.CustomIconPath, entryPath, CompressionLevel.Optimal);

                    button.CustomIconPath = entryPath;
                }
            }
        }

        var manifest = new StreamPackageManifest
        {
            FormatVersion = 1,
            ExportedAtUtc = DateTime.UtcNow,
            ScriptsEmbedded = options.IncludeScripts,
            TargetHost = options.TargetHost,
            Profile = clone,
        };

        ZipArchiveEntry manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
        using System.IO.Stream entryStream = manifestEntry.Open();
        JsonSerializer.Serialize(entryStream, manifest, JsonOptions);
    }

    public static string? InspectPackageHost(string packagePath)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
            return null;

        try
        {
            using ZipArchive archive = ZipFile.OpenRead(packagePath);
            ZipArchiveEntry? manifestEntry = archive.GetEntry(ManifestEntryName);
            if (manifestEntry == null)
                return null;

            using System.IO.Stream s = manifestEntry.Open();
            StreamPackageManifest? manifest = JsonSerializer.Deserialize<StreamPackageManifest>(s, JsonOptions);
            return string.IsNullOrWhiteSpace(manifest?.TargetHost) ? null : manifest.TargetHost.Trim();
        }
        catch
        {
            return null;
        }
    }

    public static StreamProfile ImportProfile(
        string packagePath,
        StreamPaths paths,
        bool makeNewIds = true)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
            throw new FileNotFoundException("Stream package file not found.", packagePath);

        ArgumentNullException.ThrowIfNull(paths);
        paths.EnsureDirectories();

        using ZipArchive archive = ZipFile.OpenRead(packagePath);
        ZipArchiveEntry? manifestEntry = archive.GetEntry(ManifestEntryName)
            ?? throw new InvalidDataException("Invalid .stream package: manifest.json is missing.");

        StreamPackageManifest manifest;
        using (System.IO.Stream s = manifestEntry.Open())
        {
            manifest = JsonSerializer.Deserialize<StreamPackageManifest>(s, JsonOptions)
                ?? throw new InvalidDataException("Invalid .stream package: manifest.json could not be parsed.");
        }

        StreamProfile profile = manifest.Profile ?? throw new InvalidDataException("Invalid .stream package: profile is null.");
        string targetProfileId = makeNewIds ? Guid.NewGuid().ToString("N") : profile.Id;
        profile.Id = targetProfileId;

        string packageExtractRoot = Path.Combine(paths.PackagesDirectory, targetProfileId);
        string packageRootFull = Path.GetFullPath(packageExtractRoot);
        string iconsRootFull = Path.GetFullPath(paths.IconsDirectory);

        foreach (StreamPanel panel in profile.Panels)
        {
            if (makeNewIds)
                panel.Id = Guid.NewGuid().ToString("N");

            foreach (StreamButton button in panel.Buttons)
            {
                if (makeNewIds)
                    button.Id = Guid.NewGuid().ToString("N");

                if (!string.IsNullOrWhiteSpace(button.ScriptPath) &&
                    button.ScriptPath.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase))
                {
                    ZipArchiveEntry? scriptEntry = archive.GetEntry(button.ScriptPath);
                    if (scriptEntry != null)
                    {
                        string relative = button.ScriptPath["scripts/".Length..].Replace('/', Path.DirectorySeparatorChar);
                        string destination = Path.GetFullPath(Path.Combine(packageRootFull, relative));
                        if (!destination.StartsWith(packageRootFull, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Unsafe script entry path in package: {button.ScriptPath}");

                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        scriptEntry.ExtractToFile(destination, overwrite: true);
                        button.ScriptPath = destination;
                    }
                }

                if (button.IconMode == StreamIconMode.CustomFile &&
                    !string.IsNullOrWhiteSpace(button.CustomIconPath) &&
                    button.CustomIconPath.StartsWith("icons/", StringComparison.OrdinalIgnoreCase))
                {
                    ZipArchiveEntry? iconEntry = archive.GetEntry(button.CustomIconPath);
                    if (iconEntry != null)
                    {
                        string fileName = Path.GetFileName(button.CustomIconPath);
                        string destination = Path.GetFullPath(Path.Combine(iconsRootFull, fileName));
                        if (!destination.StartsWith(iconsRootFull, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Unsafe icon entry path in package: {button.CustomIconPath}");

                        Directory.CreateDirectory(iconsRootFull);
                        iconEntry.ExtractToFile(destination, overwrite: true);
                        button.CustomIconPath = destination;
                    }
                }
            }
        }

        return profile;
    }
}
