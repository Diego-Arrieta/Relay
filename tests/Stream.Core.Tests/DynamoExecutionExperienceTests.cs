using Stream.Core.Dynamo;
using Stream.Core.Execution;
using Stream.UI.ViewModels;
using Xunit;

namespace Stream.Core.Tests;

public sealed class DynamoExecutionExperienceTests
{
    [Fact]
    public void ParseJson_ExtractsOutputsPackagesAndPythonEngines()
    {
        const string json = """
            {
              "Name": "Analytics Graph",
              "Inputs": [],
              "Outputs": [
                { "Id": "out-1", "Name": "Total Length", "Type": "unknown", "Description": "Sum of lengths" },
                { "Id": "out-2", "Name": "Count", "Type": "number", "Description": "Object count" }
              ],
              "NodeLibraryDependencies": [
                { "Name": "Civil3DToolkit", "Version": "1.1.32", "ReferenceType": "Package" },
                { "Name": "Civil3DToolkit", "Version": "1.1.32", "ReferenceType": "Package" },
                { "Name": "DSCoreNodes", "Version": "3.7.0", "ReferenceType": "ZeroTouch" }
              ],
              "Nodes": [
                { "Id": "py1", "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels", "NodeType": "PythonScriptNode", "Engine": "IronPython2" },
                { "Id": "py2", "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels", "NodeType": "PythonScriptNode", "EngineName": "IronPython2" },
                { "Id": "py3", "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels", "NodeType": "PythonScriptNode", "Engine": "CPython3" },
                { "Id": "py4", "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels", "NodeType": "PythonScriptNode" }
              ]
            }
            """;

        DynamoGraphInfo info = DynamoGraphParser.ParseJson(json);

        Assert.True(info.HasOutputs);
        Assert.Equal(2, info.Outputs!.Count);
        Assert.Equal("Total Length", info.Outputs[0].Name);
        Assert.Equal("out-1", info.Outputs[0].Id);

        Assert.Single(info.PackageDependencies!);
        Assert.Equal("Civil3DToolkit", info.PackageDependencies![0].Name);
        Assert.Equal("1.1.32", info.PackageDependencies[0].Version);

        Assert.True(info.HasPythonNodes);
        Assert.Equal(2, info.PythonEngines!.Count);
        Assert.Equal("IronPython2", info.PythonEngines[0].EngineName);
        Assert.Equal(3, info.PythonEngines[0].NodeCount);
        Assert.Equal("CPython3", info.PythonEngines[1].EngineName);
        Assert.Equal(1, info.PythonEngines[1].NodeCount);
    }

    [Fact]
    public void PreflightAnalyzer_FlagsMissingEnginesAndPackages()
    {
        var graph = new DynamoGraphInfo(
            "Test", "", "id",
            Inputs: [],
            Outputs: [],
            PackageDependencies: [new DynamoPackageDependency("Clockwork", "2.6.0", "Package"), new DynamoPackageDependency("Civil3DToolkit", "1.1.32", "Package")],
            PythonEngines: [new DynamoPythonEngineUsage("IronPython2", 4), new DynamoPythonEngineUsage("CPython3", 1)]);

        var env = new DynamoEnvironmentSnapshot(
            AvailablePythonEngines: ["CPython3"],
            InstalledPackages: ["Civil3DToolkit"]);

        IReadOnlyList<DynamoPreflightIssue> issues = DynamoPreflightAnalyzer.Analyze(graph, env);
        Assert.Equal(2, issues.Count);
        Assert.Contains(issues, i => i.Kind == DynamoPreflightAnalyzer.PythonEngineIssueKind && i.Title.Contains("IronPython2", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Kind == DynamoPreflightAnalyzer.PackageIssueKind && i.Title.Contains("Clockwork", StringComparison.Ordinal));
    }

    [Fact]
    public void PreflightAnalyzer_ProbeLocalEnvironment_FindsPackagesAndCoreEngines()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"stream-preflight-{Guid.NewGuid():N}");
        try
        {
            string pkgDir = Path.Combine(tempRoot, "Dynamo", "Dynamo Core", "3.7", "packages", "DynamoIronPython2.7");
            string coreDir = Path.Combine(tempRoot, "Core");
            Directory.CreateDirectory(pkgDir);
            Directory.CreateDirectory(coreDir);
            File.WriteAllText(Path.Combine(coreDir, "DSCPython.dll"), string.Empty);

            DynamoEnvironmentSnapshot snap = DynamoPreflightAnalyzer.ProbeLocalEnvironment(
                dynamoVersion: "3.7.0.11777",
                appDataRoot: tempRoot,
                dynamoCoreDir: coreDir,
                includeLoadedAssemblies: false);

            Assert.Contains("DynamoIronPython2.7", snap.InstalledPackages);
            Assert.Contains("IronPython2", snap.AvailablePythonEngines);
            Assert.Contains("CPython3", snap.AvailablePythonEngines);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void DynamoRunResult_GroupsWarningsAndBuildsReport()
    {
        IReadOnlyList<DynamoWarningGroup> groups = DynamoRunResult.GroupWarnings(
        [
            "The selected Python engine could not be found",
            "  The selected Python engine could not be found  ",
            "Null value cannot be cast to Double\nhref=FailedToCastFromNull.html",
            "Null value cannot be cast to Double href=FailedToCastFromNull.html",
            "",
        ]);

        Assert.Equal(2, groups.Count);
        Assert.Equal("The selected Python engine could not be found", groups[0].Message);
        Assert.Equal(2, groups[0].Count);
        Assert.Equal("Null value cannot be cast to Double", groups[1].Message);
        Assert.Equal(2, groups[1].Count);

        var result = new DynamoRunResult(
            succeeded: true,
            displayName: "Poligonal",
            elapsed: TimeSpan.FromSeconds(1.25),
            outputs: [new DynamoEvaluatedOutput("o1", "Total Area", "145.2")],
            warningGroups: groups,
            preflightIssues: [new DynamoPreflightIssue("PythonEngine", "Missing Python engine: IronPython2", "Install package")]);

        Assert.True(result.ShouldShowSummaryDialog);
        Assert.Equal(4, result.TotalWarningCount);

        string report = result.BuildClipboardReport();
        Assert.Contains("Poligonal", report);
        Assert.Contains("Total Area: 145.2", report);
        Assert.Contains("[x2] The selected Python engine could not be found", report);
        Assert.Contains("Missing Python engine: IronPython2", report);

        var silentClean = new DynamoRunResult(true, "Clean", TimeSpan.FromMilliseconds(250), [], []);
        Assert.False(silentClean.ShouldShowSummaryDialog);
    }

    [Fact]
    public void DynamoInputsViewModel_ValidatesMissingSelectionsAndFiltersLongDropdowns()
    {
        var choices = Enumerable.Range(1, 15).Select(i => $"Layer-{i:00}").ToList();
        var graph = new DynamoGraphInfo(
            "Validation Test", "", "id",
            [
                new DynamoInputSpec("obj", "Select Alignment", "", DynamoInputKind.SelectObject, ""),
                new DynamoInputSpec("dd", "Target Layer", "", DynamoInputKind.Dropdown, "Layer-01", Choices: choices, SelectedIndex: 0),
            ]);

        var issues = new[] { new DynamoPreflightIssue("PythonEngine", "Missing Python engine: IronPython2", "Migrate to CPython3") };
        var vm = new DynamoInputsViewModel("Btn", graph, savedOverrides: null, saveLastValues: true, closeAfterRun: true, hostInteractor: null, preflightIssues: issues);

        // Preflight surfaced
        Assert.True(vm.HasPreflightIssues);
        Assert.Contains("IronPython2", vm.PreflightSummaryText);

        // Validation blocks first run on empty selection
        Assert.False(vm.ValidateBeforeRun());
        Assert.True(vm.Inputs[0].IsMissingRequiredSelection);
        Assert.True(vm.HasValidationMessage);
        Assert.Equal("Run Anyway", vm.RunButtonLabel);

        // Second click proceeds when confirmed
        Assert.True(vm.ValidateBeforeRun());

        // Picking clears missing state and resets button label
        vm.Inputs[0].ApplyHostPick(new HostSelectionResult(true, false, [new("1A", "Alignment")]));
        Assert.False(vm.Inputs[0].IsMissingRequiredSelection);
        Assert.False(vm.HasValidationMessage);
        Assert.Equal("Run Script", vm.RunButtonLabel);
        Assert.True(vm.ValidateBeforeRun());

        // Long dropdown shows filter and filters live
        Assert.True(vm.Inputs[1].ShowChoiceFilter);
        Assert.Equal(15, vm.Inputs[1].FilteredChoices.Count);
        vm.Inputs[1].ChoiceFilter = "12";
        Assert.Single(vm.Inputs[1].FilteredChoices);
        Assert.Equal("Layer-12", vm.Inputs[1].FilteredChoices[0]);
        Assert.Equal("1 / 15", vm.Inputs[1].FilterCountHint);
    }

    [Fact]
    public void ParseFile_RealCivil3D2026OutputsAndPython_IfAvailable()
    {
        string linework = @"C:\ProgramData\Autodesk\C3D 2026\Dynamo\samples\en-US\Civil 3D\DynamoPlayer\Calculate Total Length of Selected Linework.dyn";
        if (File.Exists(linework))
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(linework);
            Assert.True(info.HasOutputs);
            Assert.Contains(info.Outputs!, o => o.Name.Contains("Calculation", StringComparison.OrdinalIgnoreCase));
        }

        string pySample = @"C:\ProgramData\Autodesk\C3D 2026\Dynamo\samples\en-US\AutoCAD\Python_DumpPropertySetValuesToCSV.dyn";
        if (File.Exists(pySample))
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(pySample);
            Assert.True(info.HasPythonNodes);
            Assert.Contains(info.PythonEngines!, e => string.Equals(e.EngineName, "CPython3", StringComparison.OrdinalIgnoreCase));
        }
    }
}
