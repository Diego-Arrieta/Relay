using System.Text.Json.Nodes;
using Stream.Core.Dynamo;
using Xunit;

namespace Stream.Core.Tests;

public sealed class DynamoGraphTests
{
    private const string SampleDynJson = """
        {
          "Uuid": "11111111-2222-3333-4444-555555555555",
          "Name": "Test Graph",
          "Description": "Sample graph with all input kinds",
          "Inputs": [
            {
              "Id": "slider1",
              "Name": "Width",
              "Type": "number",
              "Value": "10",
              "MinimumValue": 1.0,
              "MaximumValue": 50.0,
              "StepValue": 0.5,
              "NumberType": "Double",
              "Description": "Buffer width"
            },
            {
              "Id": "int1",
              "Name": "Count",
              "Type": "number",
              "Value": "3",
              "NumberType": "Integer",
              "Description": "Number of items"
            },
            {
              "Id": "str1",
              "Name": "Layer",
              "Type": "string",
              "Value": "C-ROAD",
              "Description": "Target layer"
            },
            {
              "Id": "bool1",
              "Name": "Explode",
              "Type": "bool",
              "Value": "false",
              "Description": "Explode output"
            },
            {
              "Id": "dd1",
              "Name": "Pattern",
              "Type": "selection",
              "Type2": "dropdownSelection",
              "Value": "ANSI31",
              "SelectedIndex": 1,
              "Description": "Hatch pattern"
            },
            {
              "Id": "col1",
              "Name": "Color",
              "Type": "color",
              "Value": "{\"Red\":10,\"Blue\":30,\"Green\":20,\"Alpha\":255}",
              "Description": "Output color"
            },
            {
              "Id": "sel1",
              "Name": "Pick Object",
              "Type": "hostSelection",
              "Type2": "hostSelection",
              "Value": "",
              "Description": "Select a polyline"
            }
          ],
          "Nodes": [
            {
              "Id": "slider1",
              "ConcreteType": "CoreNodeModels.Input.DoubleSlider, CoreNodeModels",
              "NodeType": "NumberInputNode",
              "MinimumValue": 1.0,
              "MaximumValue": 50.0,
              "StepValue": 0.5,
              "NumberType": "Double",
              "InputValue": 10.0
            },
            {
              "Id": "int1",
              "ConcreteType": "CoreNodeModels.Input.IntegerSlider, CoreNodeModels",
              "NodeType": "NumberInputNode",
              "NumberType": "Integer",
              "InputValue": 3
            },
            {
              "Id": "str1",
              "ConcreteType": "CoreNodeModels.Input.StringInput, CoreNodeModels",
              "NodeType": "StringInputNode",
              "InputValue": "C-ROAD"
            },
            {
              "Id": "bool1",
              "ConcreteType": "CoreNodeModels.Input.BoolSelector, CoreNodeModels",
              "NodeType": "BooleanInputNode",
              "InputValue": false
            },
            {
              "Id": "dd1",
              "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.ListHatchPattern, AutoCADNodesUI",
              "NodeType": "ExtensionNode",
              "ItemList": ["SOLID", "ANSI31", "ANGLE"],
              "SelectedIndex": 1,
              "SelectedString": "ANSI31"
            },
            {
              "Id": "col1",
              "ConcreteType": "CoreNodeModels.Input.ColorPalette, CoreNodeModels",
              "NodeType": "ColorInputNode",
              "InputValue": { "R": 10, "G": 20, "B": 30, "A": 255 }
            },
            {
              "Id": "sel1",
              "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.SelectObject, AutoCADNodesUI",
              "NodeType": "ExtensionNode"
            }
          ]
        }
        """;

    [Fact]
    public void ParseJson_DetectsAllInputKinds()
    {
        DynamoGraphInfo info = DynamoGraphParser.ParseJson(SampleDynJson);
        Assert.Equal("Test Graph", info.Name);
        Assert.Equal(7, info.Inputs.Count);
        Assert.True(info.HasEditableInputs);
        Assert.True(info.HasHostSelectionInputs);

        Assert.Equal(DynamoInputKind.NumberSlider, info.Inputs[0].Kind);
        Assert.Equal(DynamoInputKind.NumberSlider, info.Inputs[1].Kind);
        Assert.True(info.Inputs[1].IsInteger);
        Assert.Equal(DynamoInputKind.String, info.Inputs[2].Kind);
        Assert.Equal(DynamoInputKind.Boolean, info.Inputs[3].Kind);
        Assert.Equal(DynamoInputKind.Dropdown, info.Inputs[4].Kind);
        Assert.Equal(3, info.Inputs[4].Choices!.Count);
        Assert.Equal(DynamoInputKind.Color, info.Inputs[5].Kind);
        Assert.Equal("#0A141E", info.Inputs[5].DefaultValue);
        Assert.Equal(DynamoInputKind.SelectObject, info.Inputs[6].Kind);
        Assert.True(info.Inputs[6].IsEditable);
        Assert.True(info.Inputs[6].IsInteractiveHostSelection);
        Assert.False(info.Inputs[6].PersistableOverride);
        Assert.False(info.HasUnsupportedHostSelectionInputs);
    }

    [Fact]
    public void PatchJson_UpdatesBothInputsAndNodes()
    {
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["slider1"] = "22.5",
            ["int1"] = "7",
            ["str1"] = "C-NEW-LAYER",
            ["bool1"] = "true",
            ["dd1"] = "ANGLE",
            ["col1"] = "#F2721C",
        };

        string patched = DynamoGraphPatcher.PatchJson(SampleDynJson, overrides);
        JsonObject root = JsonNode.Parse(patched)!.AsObject();
        JsonArray inputs = root["Inputs"]!.AsArray();
        JsonArray nodes = root["Nodes"]!.AsArray();

        Assert.Equal("22.5", inputs[0]!["Value"]!.GetValue<string>());
        Assert.Equal(22.5, nodes[0]!["InputValue"]!.GetValue<double>());

        Assert.Equal("7", inputs[1]!["Value"]!.GetValue<string>());
        Assert.Equal(7, nodes[1]!["InputValue"]!.GetValue<long>());

        Assert.Equal("C-NEW-LAYER", inputs[2]!["Value"]!.GetValue<string>());
        Assert.Equal("C-NEW-LAYER", nodes[2]!["InputValue"]!.GetValue<string>());

        Assert.Equal("true", inputs[3]!["Value"]!.GetValue<string>());
        Assert.True(nodes[3]!["InputValue"]!.GetValue<bool>());

        Assert.Equal("ANGLE", inputs[4]!["Value"]!.GetValue<string>());
        Assert.Equal(2, inputs[4]!["SelectedIndex"]!.GetValue<int>());
        Assert.Equal("ANGLE", nodes[4]!["SelectedString"]!.GetValue<string>());
        Assert.Equal(2, nodes[4]!["SelectedIndex"]!.GetValue<int>());

        Assert.Equal(0xF2, nodes[5]!["InputValue"]!["R"]!.GetValue<int>());
        Assert.Equal(0x72, nodes[5]!["InputValue"]!["G"]!.GetValue<int>());
        Assert.Equal(0x1C, nodes[5]!["InputValue"]!["B"]!.GetValue<int>());
        Assert.Contains("\"Red\":242", inputs[5]!["Value"]!.GetValue<string>());
    }

    [Fact]
    public void ParseFile_RealCivil3D2026Sample_IfAvailable()
    {
        string sample = @"C:\ProgramData\Autodesk\C3D 2026\Dynamo\samples\cs-CZ\AutoCAD\AutoCAD_BufferAroundObject.dyn";
        if (!File.Exists(sample))
            return;

        DynamoGraphInfo info = DynamoGraphParser.ParseFile(sample);
        Assert.Equal("AutoCAD_BufferAroundObject", info.Name);
        Assert.True(info.Inputs.Count >= 5);
        Assert.Contains(info.Inputs, i => i.Kind == DynamoInputKind.Dropdown);
        Assert.Contains(info.Inputs, i => i.Kind == DynamoInputKind.Color);
    }

    [Fact]
    public void ParseAndPatch_InteractiveHostSelectionTypes_RoundTripCorrectly()
    {
        const string json = """
            {
              "Name": "Interactive Graph",
              "Inputs": [
                { "Id": "obj1", "Name": "Align", "Type": "selection", "Type2": "hostSelection", "Value": "6B2E" },
                { "Id": "objs1", "Name": "Lines", "Type": "selection", "Type2": "hostSelection", "Value": "" },
                { "Id": "pt1", "Name": "Insert", "Type": "selection", "Type2": "hostSelection", "Value": "10;20;0" },
                { "Id": "unk1", "Name": "Custom", "Type": "hostSelection", "Type2": "hostSelection", "Value": "" }
              ],
              "Nodes": [
                { "Id": "obj1", "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.ObjectSelection, AutoCADNodesUI", "InstanceId": ["6B2E"] },
                { "Id": "objs1", "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.ObjectsSelection, AutoCADNodesUI", "InstanceId": [] },
                { "Id": "pt1", "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.PickPoint, AutoCADNodesUI", "InstanceId": ["10;20;0"] },
                { "Id": "unk1", "ConcreteType": "ThirdParty.CustomPicker, ThirdPartyPkg" }
              ]
            }
            """;

        DynamoGraphInfo info = DynamoGraphParser.ParseJson(json);
        Assert.Equal(DynamoInputKind.SelectObject, info.Inputs[0].Kind);
        Assert.Equal(["6B2E"], info.Inputs[0].InitialInstanceIds!);
        Assert.Equal(DynamoInputKind.SelectObjects, info.Inputs[1].Kind);
        Assert.Equal(DynamoInputKind.PickPoint, info.Inputs[2].Kind);
        Assert.True(info.Inputs[2].PersistableOverride);
        Assert.Equal(DynamoInputKind.HostSelection, info.Inputs[3].Kind);
        Assert.False(info.Inputs[3].IsEditable);
        Assert.True(info.HasHostSelectionInputs);
        Assert.True(info.HasUnsupportedHostSelectionInputs);
        Assert.True(info.HasInteractiveHostInputs);

        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["obj1"] = "A1B2",
            ["objs1"] = "1F, 2E, 1f",
            ["pt1"] = "1304.4733, 508.3069, 2.5",
        };
        string patched = DynamoGraphPatcher.PatchJson(json, overrides);
        JsonObject root = JsonNode.Parse(patched)!.AsObject();
        JsonArray inputs = root["Inputs"]!.AsArray();
        JsonArray nodes = root["Nodes"]!.AsArray();

        Assert.Equal("A1B2", inputs[0]!["Value"]!.GetValue<string>());
        Assert.Equal("A1B2", nodes[0]!["InstanceId"]![0]!.GetValue<string>());

        Assert.Equal("1F,2E", inputs[1]!["Value"]!.GetValue<string>());
        Assert.Equal(2, nodes[1]!["InstanceId"]!.AsArray().Count);
        Assert.Equal("1F", nodes[1]!["InstanceId"]![0]!.GetValue<string>());
        Assert.Equal("2E", nodes[1]!["InstanceId"]![1]!.GetValue<string>());

        Assert.Equal("1304.4733;508.3069;2.5", inputs[2]!["Value"]!.GetValue<string>());
        Assert.Equal("1304.4733;508.3069;2.5", nodes[2]!["InstanceId"]![0]!.GetValue<string>());

        // Clear all three
        string cleared = DynamoGraphPatcher.PatchJson(json, new Dictionary<string, string>
        {
            ["obj1"] = "",
            ["objs1"] = "",
            ["pt1"] = "",
        });
        JsonObject clearedRoot = JsonNode.Parse(cleared)!.AsObject();
        Assert.Empty(clearedRoot["Nodes"]![0]!["InstanceId"]!.AsArray());
        Assert.Empty(clearedRoot["Nodes"]![1]!["InstanceId"]!.AsArray());
        Assert.Empty(clearedRoot["Nodes"]![2]!["InstanceId"]!.AsArray());
        Assert.Equal("", clearedRoot["Inputs"]![0]!["Value"]!.GetValue<string>());
        Assert.Equal("", clearedRoot["Inputs"]![2]!["Value"]!.GetValue<string>());
    }

    [Fact]
    public void ParseAndPatch_CustomSelectionEnumAndLiveRefreshedList_WorkCorrectly()
    {
        const string json = """
            {
              "Name": "Dropdowns",
              "Inputs": [
                { "Id": "cust", "Name": "Side", "Type": "selection", "Type2": "dropdownSelection", "Value": "Right", "SelectedIndex": 0 },
                { "Id": "enm", "Name": "Align", "Type": "selection", "Type2": "dropdownSelection", "Value": "Middle left", "SelectedIndex": 0 },
                { "Id": "lyr", "Name": "Layer", "Type": "selection", "Type2": "dropdownSelection", "Value": "0", "SelectedIndex": 0 }
              ],
              "Nodes": [
                {
                  "Id": "cust",
                  "ConcreteType": "CoreNodeModels.Input.CustomSelection, CoreNodeModels",
                  "SerializedItems": [{ "Name": "Right", "Item": "1" }, { "Name": "Left", "Item": "-1" }],
                  "SelectedIndex": 0,
                  "SelectedString": "Right"
                },
                {
                  "Id": "enm",
                  "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.EnumTextAlignment, AutoCADNodesUI",
                  "EnumDictionary": { "MiddleLeft": "Middle left", "TopRight": "Top right", "BottomCenter": "Bottom center" },
                  "SelectedIndex": 0,
                  "SelectedString": "Middle left"
                },
                {
                  "Id": "lyr",
                  "ConcreteType": "Autodesk.AutoCAD.DynamoNodes.ListLayerName, AutoCADNodesUI",
                  "ItemList": ["0", "OLD-LAYER"],
                  "SelectedIndex": 0,
                  "SelectedString": "0"
                }
              ]
            }
            """;

        DynamoGraphInfo info = DynamoGraphParser.ParseJson(json);
        Assert.Equal(["Right", "Left"], info.Inputs[0].Choices!);
        Assert.Equal(["Middle left", "Top right", "Bottom center"], info.Inputs[1].Choices!);
        Assert.Equal(["0", "OLD-LAYER"], info.Inputs[2].Choices!);

        var overrides = new Dictionary<string, string>
        {
            ["cust"] = "Left",
            ["enm"] = "Top right",
            ["lyr"] = "C-NEW",
        };
        var refreshedChoices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["lyr"] = ["0", "C-EXISTING", "C-NEW"],
        };

        string patched = DynamoGraphPatcher.PatchJson(json, overrides, refreshedChoices);
        JsonObject root = JsonNode.Parse(patched)!.AsObject();
        JsonArray inputs = root["Inputs"]!.AsArray();
        JsonArray nodes = root["Nodes"]!.AsArray();

        Assert.Equal("Left", inputs[0]!["Value"]!.GetValue<string>());
        Assert.Equal(1, inputs[0]!["SelectedIndex"]!.GetValue<int>());
        Assert.Equal("Left", nodes[0]!["SelectedString"]!.GetValue<string>());

        Assert.Equal("Top right", inputs[1]!["Value"]!.GetValue<string>());
        Assert.Equal(1, inputs[1]!["SelectedIndex"]!.GetValue<int>());
        Assert.Equal("Top right", nodes[1]!["SelectedString"]!.GetValue<string>());

        Assert.Equal("C-NEW", inputs[2]!["Value"]!.GetValue<string>());
        Assert.Equal(2, inputs[2]!["SelectedIndex"]!.GetValue<int>());
        Assert.Equal(3, nodes[2]!["ItemList"]!.AsArray().Count);
        Assert.Equal("C-NEW", nodes[2]!["ItemList"]![2]!.GetValue<string>());
    }

    [Fact]
    public void ParseFile_RealCivil3D2026DynamoPlayerSamples_IfAvailable()
    {
        string playerDir = @"C:\ProgramData\Autodesk\C3D 2026\Dynamo\samples\en-US\Civil 3D\DynamoPlayer";

        string linework = Path.Combine(playerDir, "Calculate Total Length of Selected Linework.dyn");
        if (File.Exists(linework))
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(linework);
            Assert.Contains(info.Inputs, i => i.Kind == DynamoInputKind.SelectObjects);
            Assert.False(info.HasUnsupportedHostSelectionInputs);
        }

        string offsets = Path.Combine(playerDir, "Create Multiple Offset Curves.dyn");
        if (File.Exists(offsets))
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(offsets);
            Assert.Contains(info.Inputs, i => i.Kind == DynamoInputKind.SelectObject);
            Assert.Contains(info.Inputs, i => i.Kind == DynamoInputKind.Dropdown && i.Choices!.Contains("Right"));
            Assert.False(info.HasUnsupportedHostSelectionInputs);
        }

        string hatchTable = Path.Combine(playerDir, "Hatch Areas Table.dyn");
        if (File.Exists(hatchTable))
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(hatchTable);
            Assert.Contains(info.Inputs, i => i.Kind == DynamoInputKind.PickPoint);
            Assert.False(info.HasUnsupportedHostSelectionInputs);
        }

        string textAlign = @"C:\ProgramData\Autodesk\C3D 2026\Dynamo\samples\en-US\Civil 3D\Civil3D_AddTextAndCircleAlongCorridorFeatureLine.dyn";
        if (File.Exists(textAlign))
        {
            DynamoGraphInfo info = DynamoGraphParser.ParseFile(textAlign);
            Assert.Contains(info.Inputs, i =>
                i.Kind == DynamoInputKind.Dropdown &&
                i.ConcreteType.Contains("EnumTextAlignment", StringComparison.Ordinal) &&
                i.Choices!.Count >= 10);
        }
    }
}
