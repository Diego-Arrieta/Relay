using System.Windows.Input;
using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Core.Storage;
using Xunit;

namespace Stream.Core.Tests;

public sealed class DotNetDllSupportTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-dll-tests-{Guid.NewGuid():N}");

    [Fact]
    public void BuildNetLoadCommand_NotLoaded_WithoutEntryCommand_LoadsAssemblyAndRestoresFiledia()
    {
        string cmd = ScriptCommandBuilder.BuildNetLoadCommand(@"C:\Tools\MyPlugin.dll", entryCommand: null, restoreFiledia: 1, alreadyLoaded: false);

        Assert.Equal("_.FILEDIA 0 _.NETLOAD \"C:/Tools/MyPlugin.dll\" _.FILEDIA 1 \n", cmd);
    }

    [Fact]
    public void BuildNetLoadCommand_NotLoaded_WithEntryCommand_LoadsAndRunsCommand()
    {
        string cmd = ScriptCommandBuilder.BuildNetLoadCommand(@"C:\Tools\MyPlugin.dll", entryCommand: "MYCMD", restoreFiledia: 1, alreadyLoaded: false);

        Assert.Equal("_.FILEDIA 0 _.NETLOAD \"C:/Tools/MyPlugin.dll\" _.FILEDIA 1 MYCMD \n", cmd);
    }

    [Fact]
    public void BuildNetLoadCommand_AlreadyLoaded_WithEntryCommand_RunsCommandDirectly()
    {
        string cmd = ScriptCommandBuilder.BuildNetLoadCommand(@"C:\Tools\MyPlugin.dll", entryCommand: "MYCMD", restoreFiledia: 1, alreadyLoaded: true);

        Assert.Equal("MYCMD ", cmd);
    }

    [Fact]
    public void FolderSyncService_InfersDotNetDllAndUsesIcoDll()
    {
        Directory.CreateDirectory(_tempDir);
        string dllPath = Path.Combine(_tempDir, "MyTool.dll");
        File.WriteAllText(dllPath, "binary");

        Assert.Equal(ScriptKind.DotNetDll, FolderSyncService.InferScriptKind(dllPath));

        var panel = new StreamPanel { Title = "Plugins" };
        FolderSyncResult result = FolderSyncService.SyncPanel(panel, _tempDir, includeLispAndScripts: true);

        Assert.Equal(1, result.AddedCount);
        StreamButton btn = Assert.Single(panel.Buttons);
        Assert.Equal(ScriptKind.DotNetDll, btn.ScriptType);
        Assert.Equal("ICO_DLL", btn.IconKey);
    }

    [Fact]
    public void RibbonClickResolver_DotNetDll_ShiftExecutes_CtrlOpensFolder()
    {
        Assert.Equal(RibbonClickAction.Execute, RibbonClickResolver.Resolve(ModifierKeys.Shift, ScriptKind.DotNetDll));
        Assert.Equal(RibbonClickAction.OpenFolder, RibbonClickResolver.Resolve(ModifierKeys.Control, ScriptKind.DotNetDll));
    }

    [Fact]
    public void StreamButton_DeepClone_PreservesDllEntryCommand()
    {
        var original = new StreamButton
        {
            Title = "My Tool",
            ScriptType = ScriptKind.DotNetDll,
            ScriptPath = @"C:\Tools\MyTool.dll",
            DllEntryCommand = "MyNamespace.MyCommand",
        };

        StreamButton clone = original.DeepClone(preserveIds: false);
        Assert.Equal(ScriptKind.DotNetDll, clone.ScriptType);
        Assert.Equal("MyNamespace.MyCommand", clone.DllEntryCommand);
    }

    [Fact]
    public void HostDescriptor_IncludesDotNetDllInBothCivil3DAndRevit()
    {
        HostDescriptor c3d = HostDescriptor.CreateCivil3D("2026");
        HostDescriptor rvt = HostDescriptor.CreateRevit("2026");

        Assert.Contains(ScriptKind.DotNetDll, c3d.SupportedScriptKinds);
        Assert.Contains(".dll", c3d.SupportedExtensions);
        Assert.Contains("*.dll", c3d.ScriptFileDialogFilter, StringComparison.OrdinalIgnoreCase);

        Assert.Contains(ScriptKind.DotNetDll, rvt.SupportedScriptKinds);
        Assert.Contains(".dll", rvt.SupportedExtensions);
        Assert.Contains("*.dll", rvt.ScriptFileDialogFilter, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }
}
