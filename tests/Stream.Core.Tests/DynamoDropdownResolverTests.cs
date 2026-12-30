using System.Collections;
using System.Collections.ObjectModel;
using Stream.Core.Dynamo;
using Stream.UI.ViewModels;
using Xunit;

namespace Stream.Core.Tests;

public sealed class DynamoDropdownResolverTests
{
    private sealed class FakeDropDownItem(string name)
    {
        public string Name { get; } = name;
    }

    private sealed class FakeAcObjectTypesNode
    {
        public ObservableCollection<FakeDropDownItem> Items { get; } = [];

        public void PopulateItems()
        {
            Items.Clear();
            // Deliberately unsorted order to verify original Dynamo index order is preserved.
            Items.Add(new FakeDropDownItem("Alignment"));
            Items.Add(new FakeDropDownItem("Alignment Station Offset Label"));
            Items.Add(new FakeDropDownItem("Assembly"));
            Items.Add(new FakeDropDownItem("Block Reference"));
        }
    }

    private sealed class FakeEnumDropdownNode
    {
        public ObservableCollection<FakeDropDownItem> Items { get; } = [];
        public IDictionary EnumDictionary { get; } = new Hashtable
        {
            ["OptionA"] = "At Increment",
        };
    }

    [Fact]
    public void TryQueryItemsFromType_PopulatesAndPreservesDynamoOrder()
    {
        IReadOnlyList<string>? items = DynamoDropdownResolver.TryQueryItemsFromType(typeof(FakeAcObjectTypesNode));

        Assert.NotNull(items);
        Assert.Equal(["Alignment", "Alignment Station Offset Label", "Assembly", "Block Reference"], items);
    }

    [Fact]
    public void TryQueryItemsFromType_FallsBackToEnumDictionary()
    {
        IReadOnlyList<string>? items = DynamoDropdownResolver.TryQueryItemsFromType(typeof(FakeEnumDropdownNode));

        Assert.NotNull(items);
        Assert.Equal(["At Increment"], items);
    }

    [Fact]
    public void Parser_ParsesAcObjectTypesWithoutItemListAsDropdown()
    {
        const string json = """
        {
          "Name": "AlignmentLabelToShapefile",
          "Nodes": [
            {
              "Id": "3015550a97b74486acdda1074e0bb56a",
              "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.AcObjectTypes, AutoCADNodesUI",
              "SelectedIndex": 1,
              "SelectedString": "Alignment Station Offset Label",
              "NodeType": "ExtensionNode"
            }
          ],
          "Inputs": [
            {
              "Id": "3015550a97b74486acdda1074e0bb56a",
              "Name": "Choose Object Type",
              "Type": "selection",
              "Type2": "dropdownSelection",
              "Value": "Alignment Station Offset Label",
              "Description": "Choose an object type",
              "SelectedIndex": 1
            }
          ],
          "Outputs": []
        }
        """;

        DynamoGraphInfo info = DynamoGraphParser.ParseJson(json);

        DynamoInputSpec input = Assert.Single(info.Inputs);
        Assert.Equal(DynamoInputKind.Dropdown, input.Kind);
        Assert.Equal("Alignment Station Offset Label", input.DefaultValue);
        Assert.Equal(1, input.SelectedIndex);
        Assert.NotNull(input.Choices);
        Assert.Empty(input.Choices);
    }

    [Fact]
    public void DynamoInputItemViewModel_WithoutChoices_FallsBackToDefaultValue()
    {
        var spec = new DynamoInputSpec(
            "id1",
            "Choose Object Type",
            "Choose an object type",
            DynamoInputKind.Dropdown,
            DefaultValue: "Alignment Station Offset Label",
            Choices: null,
            SelectedIndex: 1,
            ConcreteType: "Autodesk.AutoCAD.DynamoNodes.AcObjectTypes, AutoCADNodesUI");

        var vm = new DynamoInputItemViewModel(spec, savedValue: null, liveChoices: null);

        Assert.Equal(["Alignment Station Offset Label"], vm.Choices);
        Assert.Equal("Alignment Station Offset Label", vm.SelectedChoice);
    }

    [Fact]
    public void DynamoInputItemViewModel_WithLiveChoices_EnablesFilterForLongListsAndSelectsDefault()
    {
        var spec = new DynamoInputSpec(
            "id1",
            "Choose Object Type",
            "Choose an object type",
            DynamoInputKind.Dropdown,
            DefaultValue: "Alignment Station Offset Label",
            Choices: null,
            SelectedIndex: 1,
            ConcreteType: "Autodesk.AutoCAD.DynamoNodes.AcObjectTypes, AutoCADNodesUI");

        string[] live =
        [
            "Alignment",
            "Alignment Station Offset Label",
            "Assembly",
            "Block Reference",
            "Corridor",
            "Feature Line",
            "Layer",
            "Layout",
            "Parcel",
            "Pipe",
            "TIN Surface",
        ];

        var vm = new DynamoInputItemViewModel(spec, savedValue: null, liveChoices: live);

        Assert.True(vm.ShowChoiceFilter);
        Assert.Equal("Alignment Station Offset Label", vm.SelectedChoice);
        Assert.Equal(11, vm.Choices.Count);
    }
}
