using System.Text.Json;
using System.Text.Json.Serialization;
using Stream.Core.Diagnostics;
using Stream.Core.Models;

namespace Stream.Core.Storage;

public sealed class StreamConfigStore
{
    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();

    public StreamConfigStore(StreamPaths? paths = null)
    {
        Paths = paths ?? new StreamPaths();
    }

    public StreamConfigStore(StreamHostKind hostKind)
    {
        Paths = new StreamPaths(hostKind: hostKind);
    }

    public StreamPaths Paths { get; }

    public StreamConfig Load()
    {
        lock (_gate)
        {
            string primary = Paths.ConfigFilePath;
            string backup = primary + ".bak";

            StreamConfig? config = TryLoadFile(primary);
            if (config != null)
            {
                EnsureValid(config);
                return config;
            }

            if (File.Exists(primary))
                StreamLog.Warn("ConfigStore", $"Primary config '{primary}' could not be read; trying backup.");

            config = TryLoadFile(backup);
            if (config != null)
            {
                EnsureValid(config);
                StreamLog.Warn("ConfigStore", $"Loaded config from backup '{backup}'.");
                return config;
            }

            StreamConfig defaults = StreamConfig.CreateDefault();
            Save(defaults);
            return defaults;
        }
    }

    public void Save(StreamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_gate)
        {
            EnsureValid(config);
            Paths.EnsureDirectories();

            string primary = Paths.ConfigFilePath;
            string temp = primary + ".tmp";
            string backup = primary + ".bak";

            string json = JsonSerializer.Serialize(config, SerializerOptions);
            File.WriteAllText(temp, json);

            if (File.Exists(primary))
            {
                try
                {
                    File.Copy(primary, backup, overwrite: true);
                }
                catch (Exception ex)
                {
                    StreamLog.Warn("ConfigStore", "Could not update config backup.", ex);
                }
            }

            File.Move(temp, primary, overwrite: true);
        }
    }

    private static StreamConfig? TryLoadFile(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;

            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            return JsonSerializer.Deserialize<StreamConfig>(json, SerializerOptions);
        }
        catch (Exception ex)
        {
            StreamLog.Warn("ConfigStore", $"Failed to parse config file '{path}'.", ex);
            return null;
        }
    }

    private static void EnsureValid(StreamConfig config)
    {
        config.SchemaVersion = Math.Max(1, config.SchemaVersion);
        if (string.IsNullOrWhiteSpace(config.TabTitle))
            config.TabTitle = "Stream";

        config.Profiles ??= [];
        if (config.Profiles.Count == 0)
            config.Profiles.Add(StreamProfile.CreateDefault());

        foreach (StreamProfile profile in config.Profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.Id))
                profile.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(profile.Name))
                profile.Name = "Profile";

            profile.Panels ??= [];
            for (int i = 0; i < profile.Panels.Count; i++)
            {
                StreamPanel panel = profile.Panels[i];
                if (string.IsNullOrWhiteSpace(panel.Id))
                    panel.Id = Guid.NewGuid().ToString("N");
                if (string.IsNullOrWhiteSpace(panel.Title))
                    panel.Title = "Scripts";
                panel.Order = i;
                panel.Buttons ??= [];

                foreach (StreamButton button in panel.Buttons)
                {
                    if (string.IsNullOrWhiteSpace(button.Id))
                        button.Id = Guid.NewGuid().ToString("N");
                    if (string.IsNullOrWhiteSpace(button.Title))
                        button.Title = "Script";
                    if (string.IsNullOrWhiteSpace(button.IconKey))
                        button.IconKey = "ICO_DYNAMO";
                    button.LastInputOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        _ = config.GetActiveProfile();
    }
}
