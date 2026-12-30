using Stream.Core.Dynamo;
using Stream.Core.Execution;
using Stream.Core.Models;
using Stream.Core.Storage;
using Stream.UI.ViewModels;
using Xunit;

namespace Stream.Core.Tests;

public sealed class DynamoInteractiveSelectionTests
{
    private sealed class FakeHostInteractor : IDynamoHostInteractor
    {
        public Dictionary<string, IReadOnlyList<string>> LiveChoices { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> KnownHandles { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HostSelectionResult PickSingleObject(string promptMessage) => HostSelectionResult.Empty;
        public HostSelectionResult PickMultipleObjects(string promptMessage) => HostSelectionResult.Empty;
        public HostSelectionResult PickPoint(string promptMessage) => HostSelectionResult.Empty;

        public IReadOnlyList<HostObjectPickResult> ValidateHandles(IReadOnlyList<string> handles) =>
            handles
                .Where(h => KnownHandles.ContainsKey(h))
                .Select(h => new HostObjectPickResult(h, KnownHandles[h]))
                .ToList();

        public IReadOnlyList<string>? QueryLiveChoices(string concreteType) =>
            LiveChoices.TryGetValue(concreteType, out IReadOnlyList<string>? items) ? items : null;
    }

    [Fact]
    public void TryParsePoint3D_AcceptsSemicolonCommaAndParentheses()
    {
        Assert.True(DynamoSelectionFormat.TryParsePoint3D("1304.5;508.25;0", out double x, out double y, out double z));
        Assert.Equal(1304.5, x, 6);
        Assert.Equal(508.25, y, 6);
        Assert.Equal(0, z, 6);

        Assert.True(DynamoSelectionFormat.TryParsePoint3D("(12.5, -3.25, 4.75)", out x, out y, out z));
        Assert.Equal(12.5, x, 6);
        Assert.Equal(-3.25, y, 6);
        Assert.Equal(4.75, z, 6);

        Assert.True(DynamoSelectionFormat.TryParsePoint3D("5, 6", out x, out y, out z));
        Assert.Equal(5, x, 6);
        Assert.Equal(6, y, 6);
        Assert.Equal(0, z, 6);

        Assert.False(DynamoSelectionFormat.TryParsePoint3D("", out _, out _, out _));
        Assert.False(DynamoSelectionFormat.TryParsePoint3D("abc;def", out _, out _, out _));
    }

    [Fact]
    public void FormatAndSummarizeHelpers_WorkAsExpected()
    {
        Assert.Equal("1.5;2.25;0", DynamoSelectionFormat.FormatPointForDynamo(1.5, 2.25, 0));
        Assert.Equal("(1.5, 2.25, 0)", DynamoSelectionFormat.FormatPointDisplay(1.5, 2.25, 0));

        IReadOnlyList<string> handles = DynamoSelectionFormat.ParseHandles("6B2E, 7A10; 6b2e\n8C01");
        Assert.Equal(["6B2E", "7A10", "8C01"], handles);

        Assert.Equal("No selection", DynamoSelectionFormat.SummarizeObjects([]));
        Assert.Equal("Polyline [6B2E]", DynamoSelectionFormat.SummarizeObjects([("6B2E", "Polyline")]));
        Assert.Equal(
            "3 objects selected (2 Polyline, 1 Line)",
            DynamoSelectionFormat.SummarizeObjects([("1", "Polyline"), ("2", "Line"), ("3", "Polyline")]));

        Assert.Equal("Polyline", DynamoSelectionFormat.CleanEntityTypeName("LWPOLYLINE"));
        Assert.Equal("Alignment", DynamoSelectionFormat.CleanEntityTypeName("AeccDbAlignment"));
        Assert.Equal("TinSurface", DynamoSelectionFormat.CleanEntityTypeName("AECC_TIN_SURFACE"));
    }

    [Fact]
    public void DynamoInteractiveRunQueue_PreservesFifoOrder()
    {
        DynamoInteractiveRunQueue.Clear();
        string tmp = Path.Combine(Path.GetTempPath(), "stream-iq-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new StreamConfigStore(new StreamPaths(tmp));
            var cfg = new StreamConfig();
            var req1 = new DynamoInteractiveRunRequest(new StreamButton { Title = "One" }, "a.dyn", "One", store, cfg, true, "r1");
            var req2 = new DynamoInteractiveRunRequest(new StreamButton { Title = "Two" }, "b.dyn", "Two", store, cfg, false, "r2");

            DynamoInteractiveRunQueue.Enqueue(req1);
            DynamoInteractiveRunQueue.Enqueue(req2);
            Assert.Equal(2, DynamoInteractiveRunQueue.Count);

            Assert.True(DynamoInteractiveRunQueue.TryDequeue(out DynamoInteractiveRunRequest? d1));
            Assert.Equal("r1", d1!.RunId);
            Assert.True(DynamoInteractiveRunQueue.TryDequeue(out DynamoInteractiveRunRequest? d2));
            Assert.Equal("r2", d2!.RunId);
            Assert.False(DynamoInteractiveRunQueue.TryDequeue(out _));
        }
        finally
        {
            DynamoInteractiveRunQueue.Clear();
            if (Directory.Exists(tmp))
                Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void DynamoInputsViewModel_HandlesLiveChoicesValidationPickingAndPersistableFiltering()
    {
        const string layerType = "Autodesk.AutoCAD.DynamoNodes.ListLayerName, AutoCADNodesUI";
        var interactor = new FakeHostInteractor();
        interactor.LiveChoices[layerType] = ["0", "C-LIVE-A", "C-LIVE-B"];
        interactor.KnownHandles["6B2E"] = "Alignment";

        var graph = new DynamoGraphInfo("Test", "Desc", "uuid",
        [
            new DynamoInputSpec("dd", "Layer", "", DynamoInputKind.Dropdown, "0", Choices: ["0", "OLD"], SelectedIndex: 0, ConcreteType: layerType),
            new DynamoInputSpec("obj", "Valid Object", "", DynamoInputKind.SelectObject, "6B2E", InitialInstanceIds: ["6B2E"]),
            new DynamoInputSpec("stale", "Stale Object", "", DynamoInputKind.SelectObject, "DEAD", InitialInstanceIds: ["DEAD"]),
            new DynamoInputSpec("objs", "Multiple", "", DynamoInputKind.SelectObjects, ""),
            new DynamoInputSpec("pt", "Insert Point", "", DynamoInputKind.PickPoint, "1;2;3"),
        ]);

        var vm = new DynamoInputsViewModel("Btn", graph, savedOverrides: new Dictionary<string, string>
        {
            ["dd"] = "C-LIVE-B",
            ["obj"] = "SHOULD_NOT_RESTORE",
        }, saveLastValues: true, closeAfterRun: true, hostInteractor: interactor);

        // Live dropdown refresh + saved override
        Assert.True(vm.Inputs[0].IsLiveDocumentChoices);
        Assert.Equal(["0", "C-LIVE-A", "C-LIVE-B"], vm.Inputs[0].Choices);
        Assert.Equal("C-LIVE-B", vm.Inputs[0].SelectedChoice);
        Assert.Single(vm.CollectRefreshedChoices());

        // Valid handle kept, stale handle cleared with hint
        Assert.Equal("Alignment [6B2E]", vm.Inputs[1].SelectionSummary);
        Assert.False(vm.Inputs[2].HasSelection);
        Assert.Contains("not found", vm.Inputs[2].SelectionSummary, StringComparison.OrdinalIgnoreCase);

        // Apply viewport picks
        vm.Inputs[3].ApplyHostPick(new HostSelectionResult(true, false, [new("1A", "Line"), new("2B", "Polyline")]));
        Assert.Equal("2 objects selected (1 Line, 1 Polyline)", vm.Inputs[3].SelectionSummary);

        // Two-way X/Y/Z sync on PickPoint
        vm.Inputs[4].PointX = "10.5";
        vm.Inputs[4].PointY = "20.25";
        vm.Inputs[4].PointZ = "0";
        Assert.Equal("10.5;20.25;0", vm.Inputs[4].ToOverrideString());
        Assert.Equal("(10.5, 20.25, 0)", vm.Inputs[4].SelectionSummary);

        // Overrides include handles for current temp run, persistable excludes handles
        Dictionary<string, string> allOverrides = vm.CollectOverrides();
        Assert.Equal("6B2E", allOverrides["obj"]);
        Assert.Equal("1A,2B", allOverrides["objs"]);
        Assert.Equal("10.5;20.25;0", allOverrides["pt"]);

        Dictionary<string, string> persistable = vm.CollectPersistableOverrides();
        Assert.True(persistable.ContainsKey("dd"));
        Assert.True(persistable.ContainsKey("pt"));
        Assert.False(persistable.ContainsKey("obj"));
        Assert.False(persistable.ContainsKey("stale"));
        Assert.False(persistable.ContainsKey("objs"));

        // Clear command works
        vm.Inputs[3].ClearSelectionCommand.Execute(null);
        Assert.False(vm.Inputs[3].HasSelection);
        Assert.Equal(string.Empty, vm.Inputs[3].ToOverrideString());

        vm.Inputs[4].ClearSelectionCommand.Execute(null);
        Assert.False(vm.Inputs[4].HasSelection);
        Assert.Equal(string.Empty, vm.Inputs[4].ToOverrideString());
    }
}
