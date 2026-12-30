using Stream.Core.Models;
using Stream.Core.Storage;
using Xunit;

namespace Stream.Core.Tests;

public sealed class FolderSyncServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-sync-{Guid.NewGuid():N}");

    [Fact]
    public void SyncPanel_AddsNewScriptsAndPreservesCustomizations()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(Path.Combine(_tempDir, "Alpha_Tool.dyn"), """{"Name":"Alpha Tool","Description":"Runs alpha","Inputs":[],"Nodes":[]}""");
        File.WriteAllText(Path.Combine(_tempDir, "Helper.lsp"), "(defun c:HELPME () (princ))");
        File.WriteAllText(Path.Combine(_tempDir, "Batch.scr"), "ZOOM E\n");
        File.WriteAllText(Path.Combine(_tempDir, "Notes.txt"), "ignored");

        var panel = new StreamPanel { Title = "Sync" };
        FolderSyncResult first = FolderSyncService.SyncPanel(panel, _tempDir, includeLispAndScripts: true);
        Assert.Equal(3, first.AddedCount);
        Assert.Equal(3, panel.Buttons.Count);

        StreamButton alpha = panel.Buttons.First(b => b.ScriptType == ScriptKind.Dynamo);
        alpha.Title = "My Custom Alpha";
        alpha.IconKey = "ICO_STAR";

        FolderSyncResult second = FolderSyncService.SyncPanel(panel, _tempDir, includeLispAndScripts: true);
        Assert.Equal(0, second.AddedCount);
        Assert.Equal(3, second.SkippedCount);
        Assert.Equal("My Custom Alpha", alpha.Title);
        Assert.Equal("ICO_STAR", alpha.IconKey);
    }

    [Fact]
    public void AddScriptsToPanel_AddsSingleAndMultipleDynFilesWithMetadata()
    {
        Directory.CreateDirectory(_tempDir);
        string dyn1 = Path.Combine(_tempDir, "One.dyn");
        string dyn2 = Path.Combine(_tempDir, "Two.dyn");
        File.WriteAllText(dyn1, """{"Name":"First Graph","Description":"Does one","Inputs":[],"Nodes":[]}""");
        File.WriteAllText(dyn2, """{"Name":"Second Graph","Description":"Does two","Inputs":[],"Nodes":[]}""");

        var store = new StreamConfigStore(new StreamPaths(Path.Combine(_tempDir, "data")));
        var config = StreamConfig.CreateDefault();
        var vm = new Stream.UI.ViewModels.StreamManagerViewModel(store, config, _ => { }, _ => { });

        var panel = vm.EnsureTargetPanel();
        Assert.NotNull(panel);

        int existingCount = panel!.Buttons.Count;
        int added = vm.AddScriptsToPanel(panel, [dyn1, dyn2]);

        Assert.Equal(2, added);
        Assert.Equal(existingCount + 2, panel.Buttons.Count);
        Assert.Equal("First Graph", panel.Buttons[0].TooltipTitle);
        Assert.Equal("Does one", panel.Buttons[0].TooltipDescription);
        Assert.Equal("Second Graph", panel.Buttons[1].TooltipTitle);
        Assert.Equal("Does two", panel.Buttons[1].TooltipDescription);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
