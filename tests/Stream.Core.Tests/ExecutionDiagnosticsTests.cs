using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Execution;
using Xunit;

namespace Stream.Core.Tests;

[Collection("StreamLog")]
public sealed class ExecutionDiagnosticsTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-execdiag-{Guid.NewGuid():N}");

    [Fact]
    public void GetRecentLines_ReturnsTailInChronologicalOrder()
    {
        StreamLog.ConfigureForTests(_tempDir);
        try
        {
            for (int i = 1; i <= 10; i++)
                StreamLog.Info("Tests", $"line-{i}");

            IReadOnlyList<string> all = StreamLog.GetRecentLines(30);
            Assert.Equal(10, all.Count);
            Assert.Contains("line-1", all[0]);
            Assert.Contains("line-10", all[9]);

            IReadOnlyList<string> tail = StreamLog.GetRecentLines(3);
            Assert.Equal(3, tail.Count);
            Assert.Contains("line-8", tail[0]);
            Assert.Contains("line-9", tail[1]);
            Assert.Contains("line-10", tail[2]);
        }
        finally
        {
            StreamLog.ResetDefaults();
        }
    }

    [Fact]
    public void GetRecentLines_HandlesNonPositiveCountAndMissingFile()
    {
        StreamLog.ConfigureForTests(Path.Combine(_tempDir, "does-not-exist"));
        try
        {
            Assert.Empty(StreamLog.GetRecentLines(0));
            Assert.Empty(StreamLog.GetRecentLines(-5));
            Assert.Empty(StreamLog.GetRecentLines(10));
        }
        finally
        {
            StreamLog.ResetDefaults();
        }
    }

    [Fact]
    public void GetRecentLines_SkipsExceptionContinuationLines()
    {
        StreamLog.ConfigureForTests(_tempDir);
        try
        {
            StreamLog.Error("Tests", "Boom", new InvalidOperationException("bad"), notifyEditor: false);
            StreamLog.Info("Tests", "after-error");

            IReadOnlyList<string> lines = StreamLog.GetRecentLines(10);
            Assert.Equal(2, lines.Count);
            Assert.Contains("Boom", lines[0]);
            Assert.Contains("after-error", lines[1]);
        }
        finally
        {
            StreamLog.ResetDefaults();
        }
    }

    [Theory]
    [InlineData("AECCRUNDYNAMOSCRIPT", "AECCRUNDYNAMOSCRIPT", true)]
    [InlineData("_.AECCRUNDYNAMOSCRIPT", "AECCRUNDYNAMOSCRIPT", true)]
    [InlineData("aeccrundynamoscript", "AECCRUNDYNAMOSCRIPT", true)]
    [InlineData("SCRIPT", "SCRIPT", true)]
    [InlineData("FILEDIA", "AECCRUNDYNAMOSCRIPT", false)]
    [InlineData("AECCLAUNCHDYNAMO", "AECCRUNDYNAMOSCRIPT", false)]
    [InlineData("", "AECCRUNDYNAMOSCRIPT", false)]
    [InlineData(null, "AECCRUNDYNAMOSCRIPT", false)]
    [InlineData("SCRIPT", "", false)]
    public void MatchesCommandName_IsCaseInsensitiveContains(string? eventName, string expected, bool shouldMatch)
    {
        Assert.Equal(shouldMatch, ExecutionDiagnosticsFormat.MatchesCommandName(eventName, expected));
    }

    [Fact]
    public void FormatOverrides_UsesInputNamesAndTruncatesLongValues()
    {
        var info = new DynamoGraphInfo(
            "Graph",
            "desc",
            "uuid",
            new[]
            {
                new DynamoInputSpec("id-1", "Radius", "", DynamoInputKind.Number, "10"),
                new DynamoInputSpec("id-2", "Layer", "", DynamoInputKind.String, "0"),
            });

        var overrides = new Dictionary<string, string>
        {
            ["id-1"] = "25.5",
            ["id-2"] = new string('x', 200),
            ["unknown"] = "raw",
        };

        string formatted = ExecutionDiagnosticsFormat.FormatOverrides(info, overrides);

        Assert.Contains("Radius=25.5", formatted);
        Assert.Contains("Layer=" + new string('x', 80) + "…", formatted);
        Assert.Contains("unknown=raw", formatted);
        Assert.DoesNotContain(new string('x', 81), formatted);
    }

    [Fact]
    public void FormatOverrides_EmptyReturnsNone()
    {
        var info = new DynamoGraphInfo("Graph", "desc", "uuid", Array.Empty<DynamoInputSpec>());
        Assert.Equal("(none)", ExecutionDiagnosticsFormat.FormatOverrides(info, new Dictionary<string, string>()));
    }

    [Fact]
    public void EscapeForLog_FlattensNewlines()
    {
        Assert.Equal("_.FILEDIA 0 _.AECCRUNDYNAMOSCRIPT \"x.dyn\" \\n", ExecutionDiagnosticsFormat.EscapeForLog("_.FILEDIA 0 _.AECCRUNDYNAMOSCRIPT \"x.dyn\" \n"));
        Assert.Equal(string.Empty, ExecutionDiagnosticsFormat.EscapeForLog(null));
    }

    [Theory]
    [InlineData("AutoDetectInputs", "Auto-detect inputs")]
    [InlineData("SilentRun", "Silent run")]
    [InlineData("OpenInPlayer", "Open in Dynamo Player")]
    [InlineData("OpenInDynamo", "Open in Dynamo editor")]
    public void FormatDynamoExecutionMode_ReturnsFriendlyLabel(string modeName, string expectedFragment)
    {
        // The enum is passed by name: putting a Stream.dll enum in InlineData makes xunit resolve
        // Stream's assembly-level AutoCAD attributes during discovery, which fails outside Civil 3D.
        var mode = (Stream.Core.Models.DynamoExecutionMode)Enum.Parse(
            typeof(Stream.Core.Models.DynamoExecutionMode), modeName);
        string label = ExecutionDiagnosticsFormat.FormatDynamoExecutionMode(mode);
        Assert.Contains(expectedFragment, label);
    }

    [Fact]
    public void DynamoRuntimeProbe_DoesNotThrow()
    {
        IReadOnlyList<string> loaded = DynamoRuntimeProbe.GetLoadedDynamoAssemblies();
        Assert.NotNull(loaded);
        Assert.False(string.IsNullOrWhiteSpace(DynamoRuntimeProbe.DescribeLoaded()));
    }

    public void Dispose()
    {
        StreamLog.ResetDefaults();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
