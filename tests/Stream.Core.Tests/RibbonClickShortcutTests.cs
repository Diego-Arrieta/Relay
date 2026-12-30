using System.Windows.Input;
using Stream.Core.Diagnostics;
using Stream.Core.Execution;
using Stream.Core.Models;
using Xunit;

namespace Stream.Core.Tests;

[Collection("StreamLog")]
public sealed class RibbonClickShortcutTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-shortcut-{Guid.NewGuid():N}");

    [Fact]
    public void Resolve_MapsModifiersAndScriptKind()
    {
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.None, ScriptKind.Dynamo));
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.None, ScriptKind.AutoLisp));
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.None, ScriptKind.AutoCadScript));
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.None, ScriptKind.Command));

        Assert.Equal(RibbonClickAction.OpenInDynamo, RibbonClickResolver.Resolve(ModifierKeys.Shift, ScriptKind.Dynamo));
        Assert.Equal(RibbonClickAction.OpenScriptFile, RibbonClickResolver.Resolve(ModifierKeys.Shift, ScriptKind.AutoLisp));
        Assert.Equal(RibbonClickAction.OpenScriptFile, RibbonClickResolver.Resolve(ModifierKeys.Shift, ScriptKind.AutoCadScript));
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.Shift, ScriptKind.Command));

        Assert.Equal(RibbonClickAction.OpenFolder, RibbonClickResolver.Resolve(ModifierKeys.Control, ScriptKind.Dynamo));
        Assert.Equal(RibbonClickAction.OpenFolder, RibbonClickResolver.Resolve(ModifierKeys.Control, ScriptKind.AutoLisp));
        Assert.Equal(RibbonClickAction.OpenFolder, RibbonClickResolver.Resolve(ModifierKeys.Control, ScriptKind.AutoCadScript));
        Assert.Equal(RibbonClickAction.OpenFolder, RibbonClickResolver.Resolve(ModifierKeys.Control, ScriptKind.Command));

        Assert.Equal(RibbonClickAction.OpenFolder, RibbonClickResolver.Resolve(ModifierKeys.Control | ModifierKeys.Shift, ScriptKind.Dynamo));
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.Alt, ScriptKind.Dynamo));
    }

    [Fact]
    public void BuildExplorerArguments_HandlesFileDirectoryAndMissing()
    {
        string? fileArgs = RibbonClickResolver.BuildExplorerArguments(
            @"C:\Scripts\My Graph.dyn",
            fileExists: true,
            directoryExists: true,
            out string? fileDir);
        Assert.Equal("/select,\"C:\\Scripts\\My Graph.dyn\"", fileArgs);
        Assert.Equal(@"C:\Scripts", fileDir);

        string? dirArgs = RibbonClickResolver.BuildExplorerArguments(
            @"C:\Scripts",
            fileExists: false,
            directoryExists: true,
            out string? onlyDir);
        Assert.Equal("\"C:\\Scripts\"", dirArgs);
        Assert.Equal(@"C:\Scripts", onlyDir);

        string? missingArgs = RibbonClickResolver.BuildExplorerArguments(
            @"C:\Missing\file.dyn",
            fileExists: false,
            directoryExists: false,
            out string? missingDir);
        Assert.Null(missingArgs);
        Assert.Null(missingDir);
    }

    [Fact]
    public void DynamoOpenRequestQueue_PreservesFifoOrder()
    {
        DynamoOpenRequestQueue.Clear();
        DynamoOpenRequestQueue.Enqueue(new DynamoOpenRequest("a.dyn", "A", "r1"));
        DynamoOpenRequestQueue.Enqueue(new DynamoOpenRequest("b.dyn", "B", "r2"));
        Assert.Equal(2, DynamoOpenRequestQueue.Count);

        Assert.True(DynamoOpenRequestQueue.TryDequeue(out DynamoOpenRequest? first));
        Assert.Equal("r1", first!.RunId);
        Assert.True(DynamoOpenRequestQueue.TryDequeue(out DynamoOpenRequest? second));
        Assert.Equal("r2", second!.RunId);
        Assert.False(DynamoOpenRequestQueue.TryDequeue(out _));
        DynamoOpenRequestQueue.Clear();
    }

    [Fact]
    public void TryOpenInEditor_MissingFile_ReturnsFalse()
    {
        StreamLog.ConfigureForTests(_tempDir);
        try
        {
            bool ok = AcDynamoScriptRunner.TryOpenInEditor(
                Path.Combine(_tempDir, "missing.dyn"),
                "Missing",
                "run-1",
                out string msg);

            Assert.False(ok);
            Assert.Contains("not found", msg, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            StreamLog.ResetDefaults();
        }
    }

    [Fact]
    public void TryOpenInEditor_WithoutAcDynamoRuntime_ThrowsInvalidOperation()
    {
        Directory.CreateDirectory(_tempDir);
        string tempFile = Path.Combine(_tempDir, "graph.dyn");
        File.WriteAllText(tempFile, "{}");

        Assert.Throws<InvalidOperationException>(() =>
            AcDynamoScriptRunner.TryOpenInEditor(tempFile, "Test", "run-2", out _));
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
