using Stream.Core.Models;
using Stream.Core.Storage;
using Xunit;

namespace Stream.Core.Tests;

public sealed class StreamConfigStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Load_WhenMissing_CreatesDefaultConfig()
    {
        var store = new StreamConfigStore(new StreamPaths(_tempDir));
        StreamConfig cfg = store.Load();

        Assert.Equal("Stream", cfg.TabTitle);
        Assert.Single(cfg.Profiles);
        Assert.True(File.Exists(store.Paths.ConfigFilePath));
    }

    [Fact]
    public void SaveAndLoad_RoundTripsProfilesAndOverrides()
    {
        var store = new StreamConfigStore(new StreamPaths(_tempDir));
        StreamConfig cfg = StreamConfig.CreateDefault();
        cfg.TabTitle = "MyBIM";
        cfg.Profiles[0].Panels[0].Buttons.Add(new StreamButton
        {
            Title = "Run\nScript",
            ScriptType = ScriptKind.Dynamo,
            ScriptPath = @"C:\Scripts\Test.dyn",
            Size = StreamButtonSize.Standard,
            CloseAfterRun = false,
            LastInputOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["abc"] = "42.5",
            },
        });

        store.Save(cfg);
        StreamConfig loaded = store.Load();

        Assert.Equal("MyBIM", loaded.TabTitle);
        StreamButton btn = loaded.Profiles[0].Panels[0].Buttons[0];
        Assert.Equal("Run\nScript", btn.Title);
        Assert.Equal(StreamButtonSize.Standard, btn.Size);
        Assert.False(btn.CloseAfterRun);
        Assert.Equal("42.5", btn.LastInputOverrides["abc"]);
    }

    [Fact]
    public void StreamButton_DefaultsAndDeepClone_PreserveCloseAfterRun()
    {
        var defaults = new StreamButton();
        Assert.True(defaults.CloseAfterRun);

        defaults.CloseAfterRun = false;
        StreamButton clone = defaults.DeepClone(preserveIds: true);
        Assert.False(clone.CloseAfterRun);
    }

    [Fact]
    public void Load_WhenPrimaryCorrupted_FallsBackToBackup()
    {
        var store = new StreamConfigStore(new StreamPaths(_tempDir));
        StreamConfig first = StreamConfig.CreateDefault();
        first.TabTitle = "BackedUpTab";
        store.Save(first);

        // Save again so backup file is populated with "BackedUpTab"
        StreamConfig second = first.DeepClone();
        second.TabTitle = "SecondTab";
        store.Save(second);

        File.WriteAllText(store.Paths.ConfigFilePath, "{ not valid json !!!");
        StreamConfig recovered = store.Load();

        Assert.Equal("BackedUpTab", recovered.TabTitle);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
