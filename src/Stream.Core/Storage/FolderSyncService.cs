using Stream.Core.Dynamo;
using Stream.Core.Models;

namespace Stream.Core.Storage;

public sealed record FolderSyncResult(int AddedCount, int UpdatedCount, int SkippedCount);

public static class FolderSyncService
{
    public static readonly string[] DefaultExtensions = [".dyn", ".lsp", ".vlx", ".scr", ".dll"];

    public static FolderSyncResult SyncPanel(
        StreamPanel panel,
        string folderPath,
        bool includeLispAndScripts = true,
        bool recursive = false)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            throw new DirectoryNotFoundException($"Sync folder not found: '{folderPath}'.");

        HashSet<string> allowed = includeLispAndScripts
            ? new HashSet<string>(DefaultExtensions, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>([".dyn", ".dll"], StringComparer.OrdinalIgnoreCase);

        SearchOption option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        List<string> files = Directory.GetFiles(folderPath, "*.*", option)
            .Where(f => allowed.Contains(Path.GetExtension(f)))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var existingByPath = new Dictionary<string, StreamButton>(StringComparer.OrdinalIgnoreCase);
        foreach (StreamButton existing in panel.Buttons)
        {
            if (!string.IsNullOrWhiteSpace(existing.ScriptPath))
                existingByPath[NormalizePath(existing.ScriptPath)] = existing;
        }

        int added = 0;
        int updated = 0;
        int skipped = 0;

        foreach (string file in files)
        {
            string normalized = NormalizePath(file);
            ScriptKind kind = InferScriptKind(file);

            string? dynDescription = null;
            string? dynName = null;
            if (kind == ScriptKind.Dynamo)
            {
                try
                {
                    DynamoGraphInfo info = DynamoGraphParser.ParseFile(file);
                    dynName = info.Name;
                    dynDescription = info.Description;
                }
                catch
                {
                    // Keep file-based fallback metadata if a .dyn fails to parse.
                }
            }

            if (existingByPath.TryGetValue(normalized, out StreamButton? existing))
            {
                bool changed = false;
                if (string.IsNullOrWhiteSpace(existing.TooltipDescription) && !string.IsNullOrWhiteSpace(dynDescription))
                {
                    existing.TooltipDescription = dynDescription;
                    changed = true;
                }

                if (changed)
                    updated++;
                else
                    skipped++;

                continue;
            }

            string baseName = !string.IsNullOrWhiteSpace(dynName)
                ? dynName
                : Path.GetFileNameWithoutExtension(file);

            string displayTitle = FormatButtonTitle(baseName);
            string iconKey = kind switch
            {
                ScriptKind.Dynamo => "ICO_DYNAMO",
                ScriptKind.AutoLisp => "ICO_LISP",
                ScriptKind.AutoCadScript => "ICO_SCRIPT",
                ScriptKind.DotNetDll => "ICO_DLL",
                _ => "ICO_PLAY",
            };

            panel.Buttons.Add(new StreamButton
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = displayTitle,
                ScriptType = kind,
                ScriptPath = file,
                TooltipTitle = baseName,
                TooltipDescription = dynDescription ?? $"Runs {Path.GetFileName(file)}",
                Size = StreamButtonSize.Large,
                IconMode = StreamIconMode.BuiltIn,
                IconKey = iconKey,
                DynamoExecutionMode = DynamoExecutionMode.AutoDetectInputs,
                IsEnabled = true,
            });
            added++;
        }

        panel.SyncFolderPath = folderPath;
        return new FolderSyncResult(added, updated, skipped);
    }

    public static ScriptKind InferScriptKind(string filePath)
    {
        string ext = Path.GetExtension(filePath);
        return ext.ToLowerInvariant() switch
        {
            ".dyn" => ScriptKind.Dynamo,
            ".lsp" or ".vlx" or ".fas" => ScriptKind.AutoLisp,
            ".scr" => ScriptKind.AutoCadScript,
            ".dll" => ScriptKind.DotNetDll,
            _ => ScriptKind.Dynamo,
        };
    }

    public static string FormatButtonTitle(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Script";

        string clean = rawName.Replace('_', ' ').Replace('-', ' ').Trim();
        clean = string.Join(" ", clean.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length <= 14)
            return clean;

        string[] words = clean.Split(' ');
        if (words.Length >= 2)
        {
            int split = Math.Max(1, words.Length / 2);
            return string.Join(" ", words.Take(split)) + "\n" + string.Join(" ", words.Skip(split));
        }

        return clean;
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return path;
        }
    }
}
