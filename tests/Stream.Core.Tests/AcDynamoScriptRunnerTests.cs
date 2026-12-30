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

    [Fact]
    public void RuntimeBinding_Resolve_SupportsNonVoidStartDynamoSignature()
    {
        FakeAcDynamoRuntimeWithObjectStartDynamo.Reset();

        AcDynamoScriptRunner.RuntimeBinding binding =
            AcDynamoScriptRunner.RuntimeBinding.Resolve(typeof(FakeAcDynamoRuntimeWithObjectStartDynamo));

        Assert.False(binding.IsDynamoStarted());
        binding.StartDynamo(noUI: false);
        Assert.True(FakeAcDynamoRuntimeWithObjectStartDynamo.StartDynamoCalled);
        Assert.False(FakeAcDynamoRuntimeWithObjectStartDynamo.LastNoUi);

        binding.RunDynamoScript("C:\\scripts\\sample.dyn");
        Assert.Equal("C:\\scripts\\sample.dyn", FakeAcDynamoRuntimeWithObjectStartDynamo.LastScriptPath);

        bool actionRan = false;
        binding.RunDynamoAction(() => actionRan = true, () => { }, _ => { }, () => { });
        Assert.True(actionRan);
    }

    private static class FakeAcDynamoRuntimeWithObjectStartDynamo
    {
        public static bool DynamoStarted { get; private set; }
        public static bool StartDynamoCalled { get; private set; }
        public static bool LastNoUi { get; private set; } = true;
        public static string? LastScriptPath { get; private set; }

        public static void Reset()
        {
            DynamoStarted = false;
            StartDynamoCalled = false;
            LastNoUi = true;
            LastScriptPath = null;
        }

        // Matches Civil 3D 2026 AcDynamo.dll: StartDynamo(bool) returns object, not void.
        public static object StartDynamo(bool noUI)
        {
            StartDynamoCalled = true;
            LastNoUi = noUI;
            DynamoStarted = true;
            return new object();
        }

        public static void RunDynamoScript(string path) => LastScriptPath = path;

        public static void RunDynamoAction(
            Action action,
            Action started,
            Action<IList<string>> warnings,
            Action shutdown)
        {
            started();
            action();
            warnings([]);
            shutdown();
        }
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
