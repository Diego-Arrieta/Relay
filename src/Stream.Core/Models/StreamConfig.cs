namespace Stream.Core.Models;

public sealed class StreamConfig
{
    public int SchemaVersion { get; set; } = 1;
    public string TabTitle { get; set; } = "Stream";
    public string ActiveProfileId { get; set; } = string.Empty;
    public bool ShowManagerPanel { get; set; } = true;
    public List<StreamProfile> Profiles { get; set; } = [];

    public StreamProfile GetActiveProfile()
    {
        StreamProfile? match = Profiles.FirstOrDefault(p =>
            string.Equals(p.Id, ActiveProfileId, StringComparison.OrdinalIgnoreCase));
        if (match != null)
            return match;

        if (Profiles.Count == 0)
        {
            StreamProfile fallback = StreamProfile.CreateDefault();
            Profiles.Add(fallback);
            ActiveProfileId = fallback.Id;
            return fallback;
        }

        ActiveProfileId = Profiles[0].Id;
        return Profiles[0];
    }

    public static StreamConfig CreateDefault()
    {
        StreamProfile defaultProfile = StreamProfile.CreateDefault();
        return new StreamConfig
        {
            SchemaVersion = 1,
            TabTitle = "Stream",
            ActiveProfileId = defaultProfile.Id,
            ShowManagerPanel = true,
            Profiles = [defaultProfile],
        };
    }

    public StreamConfig DeepClone() => new()
    {
        SchemaVersion = SchemaVersion,
        TabTitle = TabTitle,
        ActiveProfileId = ActiveProfileId,
        ShowManagerPanel = ShowManagerPanel,
        Profiles = Profiles.Select(p => p.DeepClone(preserveIds: true)).ToList(),
    };
}

public sealed class StreamProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Default";
    public string Description { get; set; } = string.Empty;
    public bool IsReadOnly { get; set; }
    public List<StreamPanel> Panels { get; set; } = [];

    public static StreamProfile CreateDefault() => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = "Default",
        Description = "Default Stream script profile",
        Panels =
        [
            new StreamPanel
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = "My Scripts",
                Order = 0,
                IsVisible = true,
                Buttons = [],
            },
        ],
    };

    public StreamProfile DeepClone(bool preserveIds, string? newName = null) => new()
    {
        Id = preserveIds ? Id : Guid.NewGuid().ToString("N"),
        Name = newName ?? Name,
        Description = Description,
        IsReadOnly = IsReadOnly,
        Panels = Panels.Select(p => p.DeepClone(preserveIds)).ToList(),
    };
}

public sealed class StreamPanel
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Scripts";
    public int Order { get; set; }
    public bool IsVisible { get; set; } = true;
    public string? SyncFolderPath { get; set; }
    public List<StreamButton> Buttons { get; set; } = [];

    public StreamPanel DeepClone(bool preserveIds) => new()
    {
        Id = preserveIds ? Id : Guid.NewGuid().ToString("N"),
        Title = Title,
        Order = Order,
        IsVisible = IsVisible,
        SyncFolderPath = SyncFolderPath,
        Buttons = Buttons.Select(b => b.DeepClone(preserveIds)).ToList(),
    };
}

public sealed class StreamButton
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "New Script";
    public ScriptKind ScriptType { get; set; } = ScriptKind.Dynamo;
    public string ScriptPath { get; set; } = string.Empty;
    public string? LispEntryCommand { get; set; }
    public string? DllEntryCommand { get; set; }
    public string TooltipTitle { get; set; } = string.Empty;
    public string TooltipDescription { get; set; } = string.Empty;
    public StreamButtonSize Size { get; set; } = StreamButtonSize.Large;
    public StreamIconMode IconMode { get; set; } = StreamIconMode.BuiltIn;
    public string IconKey { get; set; } = "ICO_DYNAMO";
    public string? CustomIconPath { get; set; }
    public DynamoExecutionMode DynamoExecutionMode { get; set; } = DynamoExecutionMode.AutoDetectInputs;
    public bool SaveLastInputValues { get; set; } = true;
    public bool CloseAfterRun { get; set; } = true;
    public Dictionary<string, string> LastInputOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsEnabled { get; set; } = true;
    public int RunCount { get; set; }
    public DateTime? LastRunUtc { get; set; }
    public string? LastRunStatus { get; set; }

    public StreamButton DeepClone(bool preserveIds) => new()
    {
        Id = preserveIds ? Id : Guid.NewGuid().ToString("N"),
        Title = Title,
        ScriptType = ScriptType,
        ScriptPath = ScriptPath,
        LispEntryCommand = LispEntryCommand,
        DllEntryCommand = DllEntryCommand,
        TooltipTitle = TooltipTitle,
        TooltipDescription = TooltipDescription,
        Size = Size,
        IconMode = IconMode,
        IconKey = IconKey,
        CustomIconPath = CustomIconPath,
        DynamoExecutionMode = DynamoExecutionMode,
        SaveLastInputValues = SaveLastInputValues,
        CloseAfterRun = CloseAfterRun,
        LastInputOverrides = new Dictionary<string, string>(LastInputOverrides, StringComparer.OrdinalIgnoreCase),
        IsEnabled = IsEnabled,
        RunCount = RunCount,
        LastRunUtc = LastRunUtc,
        LastRunStatus = LastRunStatus,
    };
}
