using Stream.Core.Dynamo;
using Stream.Core.Models;
using Stream.Core.Storage;
using Xunit;

namespace Stream.Core.Tests;

public sealed class RevitHostSupportTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-revit-tests-{Guid.NewGuid():N}");

    [Fact]
    public void HostDescriptor_Revit_RestrictsSupportedScriptKindsAndDataSubdir()
    {
        HostDescriptor rvt = HostDescriptor.CreateRevit("2026");

        Assert.Equal(StreamHostKind.Revit, rvt.Kind);
        Assert.Equal("Revit", rvt.DataSubdirectory);
        Assert.False(rvt.SupportsLispAndScripts);
        Assert.Equal([ScriptKind.Dynamo, ScriptKind.DotNetDll, ScriptKind.Command], rvt.SupportedScriptKinds);
        Assert.Equal([".dyn", ".dll"], rvt.SupportedExtensions);
        Assert.Contains("Revit 2026", rvt.Subtitle, StringComparison.Ordinal);
    }

    [Fact]
    public void StreamPaths_Revit_UsesIsolatedRevitSubdirectory()
    {
        string? prev = Environment.GetEnvironmentVariable("STREAM_DATA_DIR");
        Environment.SetEnvironmentVariable("STREAM_DATA_DIR", null);
        try
        {
            var c3dPaths = new StreamPaths(hostKind: StreamHostKind.Civil3D);
            var rvtPaths = new StreamPaths(hostKind: StreamHostKind.Revit);

            Assert.EndsWith(Path.Combine("Stream"), c3dPaths.BaseDirectory, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith(Path.Combine("Stream", "Revit"), rvtPaths.BaseDirectory, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith(Path.Combine("Stream", "Revit", "runs"), rvtPaths.TempRunsDirectory, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable("STREAM_DATA_DIR", prev);
        }
    }

    [Fact]
    public void DynamoGraphParser_ParsesRevitSelectionNodesAndDropdowns()
    {
        const string json = """
        {
          "Name": "Revit Sample",
          "Description": "Select elements and category",
          "Nodes": [
            {
              "Id": "n1",
              "ConcreteType": "Dynamo.Nodes.DSModelElementSelection, DSRevitNodesUI",
              "InstanceId": ["abc-123-def"]
            },
            {
              "Id": "n2",
              "ConcreteType": "Dynamo.Nodes.DSModelElementsSelection, DSRevitNodesUI",
              "InstanceId": ["uid-1", "uid-2"]
            },
            {
              "Id": "n3",
              "ConcreteType": "DSRevitNodesUI.Categories, DSRevitNodesUI",
              "SelectedIndex": 1,
              "SelectedString": "Walls",
              "ItemList": ["Doors", "Walls", "Windows"]
            }
          ],
          "Inputs": [
            { "Id": "n1", "Name": "Target Element", "Type": "selection" },
            { "Id": "n2", "Name": "Target Elements", "Type": "selection" },
            { "Id": "n3", "Name": "Category", "Type": "dropdownSelection", "Type2": "dropdownSelection", "SelectedIndex": 1, "Value": "Walls" }
          ],
          "Outputs": []
        }
        """;

        DynamoGraphInfo info = DynamoGraphParser.ParseJson(json);

        Assert.Equal(3, info.Inputs.Count);
        Assert.Equal(DynamoInputKind.SelectObject, info.Inputs[0].Kind);
        Assert.Equal(["abc-123-def"], info.Inputs[0].InitialInstanceIds);
        Assert.Equal(DynamoInputKind.SelectObjects, info.Inputs[1].Kind);
        Assert.Equal(["uid-1", "uid-2"], info.Inputs[1].InitialInstanceIds);
        Assert.Equal(DynamoInputKind.Dropdown, info.Inputs[2].Kind);
        Assert.Equal("Walls", info.Inputs[2].DefaultValue);
    }

    [Fact]
    public void DynamoGraphPatcher_PatchesRevitUniqueIdsAndDropdowns()
    {
        const string json = """
        {
          "Name": "Patch Revit",
          "Nodes": [
            {
              "Id": "n1",
              "ConcreteType": "DSRevitNodesUI.SelectModelElement, DSRevitNodesUI",
              "InstanceId": []
            },
            {
              "Id": "n2",
              "ConcreteType": "DSRevitNodesUI.Levels, DSRevitNodesUI",
              "SelectedIndex": 0,
              "SelectedString": "Level 1",
              "ItemList": ["Level 1", "Level 2", "Roof"]
            }
          ],
          "Inputs": [
            { "Id": "n1", "Name": "Element", "Type": "hostSelection" },
            { "Id": "n2", "Name": "Level", "Type": "dropdownSelection", "Type2": "dropdownSelection", "SelectedIndex": 0, "Value": "Level 1" }
          ],
          "Outputs": []
        }
        """;

        string patched = DynamoGraphPatcher.PatchJson(
            json,
            new Dictionary<string, string>
            {
                ["n1"] = "f8d2c1b0-1234-4a5b-8c9d-0123456789ab-00001234",
                ["n2"] = "Level 2",
            });

        DynamoGraphInfo reParsed = DynamoGraphParser.ParseJson(patched);
        Assert.Equal(["f8d2c1b0-1234-4a5b-8c9d-0123456789ab-00001234"], reParsed.Inputs[0].InitialInstanceIds);
        Assert.Equal("Level 2", reParsed.Inputs[1].DefaultValue);
        Assert.Equal(1, reParsed.Inputs[1].SelectedIndex);
    }

    [Fact]
    public void DynamoPreflightAnalyzer_RevitHost_ScansDynamoRevitPackages()
    {
        string pkgDir = Path.Combine(_tempDir, "Dynamo", "Dynamo Revit", "3.6", "packages", "Clockwork for Dynamo 2.x");
        Directory.CreateDirectory(pkgDir);

        DynamoEnvironmentSnapshot env = DynamoPreflightAnalyzer.ProbeLocalEnvironment(
            dynamoVersion: "3.6.0",
            appDataRoot: _tempDir,
            includeLoadedAssemblies: false,
            hostKind: StreamHostKind.Revit);

        Assert.Contains("Clockwork for Dynamo 2.x", env.InstalledPackages);
    }

    [Fact]
    public void StreamPackageService_RoundTripsTargetHost()
    {
        Directory.CreateDirectory(_tempDir);
        string pkgPath = Path.Combine(_tempDir, "revit-pack.stream");
        StreamProfile profile = StreamProfile.CreateDefault();
        profile.Name = "Revit QA";

        StreamPackageService.ExportProfile(
            profile,
            pkgPath,
            new StreamExportOptions(IncludeScripts: false, MarkReadOnly: true, TargetHost: "Revit"));

        Assert.Equal("Revit", StreamPackageService.InspectPackageHost(pkgPath));

        StreamProfile imported = StreamPackageService.ImportProfile(pkgPath, new StreamPaths(Path.Combine(_tempDir, "data")));
        Assert.Equal("Revit QA", imported.Name);
        Assert.True(imported.IsReadOnly);
    }

    [Fact]
    public void FolderSyncService_RevitMode_ImportsOnlyDynFiles()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(Path.Combine(_tempDir, "a.dyn"), "{}");
        File.WriteAllText(Path.Combine(_tempDir, "b.lsp"), "(defun c:test ())");
        File.WriteAllText(Path.Combine(_tempDir, "c.scr"), "ZOOM E");
        File.WriteAllText(Path.Combine(_tempDir, "d.dll"), "dll");

        var panel = new StreamPanel { Title = "Revit Scripts" };
        FolderSyncResult result = FolderSyncService.SyncPanel(panel, _tempDir, includeLispAndScripts: false);

        Assert.Equal(2, result.AddedCount);
        Assert.Equal(2, panel.Buttons.Count);
        Assert.Contains(panel.Buttons, b => b.ScriptType == ScriptKind.Dynamo);
        Assert.Contains(panel.Buttons, b => b.ScriptType == ScriptKind.DotNetDll && b.IconKey == "ICO_DLL");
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
