using Stream.Core.Diagnostics;
using Stream.Core.Execution;
using Xunit;

namespace Stream.Core.Tests;

[Collection("StreamLog")]
public sealed class AcDynamoScriptRunnerTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-acdynamo-{Guid.NewGuid():N}");

    [Fact]
    public void TryRun_MissingScript_ReturnsFalseWithoutTouchingRuntime()
    {
        StreamLog.ConfigureForTests(_tempDir);
        try
        {
            bool ok = AcDynamoScriptRunner.TryRun(
                Path.Combine(_tempDir, "missing.dyn"),
                "Missing",
                "run-missing",
                out string message);

            Assert.False(ok);
            Assert.Contains("not found", message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            StreamLog.ResetDefaults();
        }
    }

    [Fact]
    public void TryRun_WithoutAcDynamoRuntime_ThrowsSoCallerCanFallBackToCommandQueue()
    {
        Directory.CreateDirectory(_tempDir);
        string script = Path.Combine(_tempDir, "graph.dyn");
        File.WriteAllText(script, "{}");

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => AcDynamoScriptRunner.TryRun(script, "Graph", "run-nodynamo", out _));

        Assert.Contains("AcDynamo", ex.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }
}
