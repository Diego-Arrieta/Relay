using System.Globalization;
using System.Text.Json.Nodes;

namespace Stream.Core.Dynamo;

public static class DynamoGraphParser
{
    public static DynamoGraphInfo ParseFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new FileNotFoundException("Dynamo graph (.dyn) not found.", filePath);

        string json = File.ReadAllText(filePath);
        return ParseJson(json, Path.GetFileNameWithoutExtension(filePath));
    }

    public static DynamoGraphInfo ParseJson(string json, string fallbackName = "Dynamo Graph")
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Dynamo graph JSON is empty.", nameof(json));

        JsonObject root = JsonNode.Parse(json)?.AsObject()
            ?? throw new InvalidDataException("Invalid Dynamo graph JSON root.");

        string name = GetString(root, "Name") ?? fallbackName;
        string description = GetString(root, "Description") ?? string.Empty;
        string uuid = GetString(root, "Uuid") ?? string.Empty;

        var nodesById = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        var pythonEngineCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (root["Nodes"] is JsonArray nodesArray)
        {
            foreach (JsonNode? n in nodesArray)
            {
                if (n is JsonObject nodeObj)
                {
                    string? nodeId = GetString(nodeObj, "Id");
                    if (!string.IsNullOrEmpty(nodeId))
                        nodesById[nodeId] = nodeObj;

                    string? nodeType = GetString(nodeObj, "NodeType");
                    string? concreteType = GetString(nodeObj, "ConcreteType");
                    if (string.Equals(nodeType, "PythonScriptNode", StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(concreteType) && concreteType.Contains("PythonNode", StringComparison.OrdinalIgnoreCase)))
                    {
                        string engineName = GetString(nodeObj, "EngineName")?.Trim() ?? string.Empty;
                        if (string.IsNullOrEmpty(engineName))
                            engineName = GetString(nodeObj, "Engine")?.Trim() ?? string.Empty;
                        if (string.IsNullOrEmpty(engineName))
                            engineName = "IronPython2";

                        pythonEngineCounts[engineName] = pythonEngineCounts.TryGetValue(engineName, out int c) ? c + 1 : 1;
                    }
                }
            }
        }

        var inputs = new List<DynamoInputSpec>();
        if (root["Inputs"] is JsonArray inputsArray)
        {
            foreach (JsonNode? item in inputsArray)
            {
                if (item is not JsonObject inputObj)
                    continue;

                string? id = GetString(inputObj, "Id");
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                nodesById.TryGetValue(id, out JsonObject? nodeObj);
                inputs.Add(ParseInput(inputObj, nodeObj, id));
            }
        }

        var outputs = new List<DynamoOutputSpec>();
        if (root["Outputs"] is JsonArray outputsArray)
        {
            foreach (JsonNode? item in outputsArray)
            {
                if (item is not JsonObject outObj)
                    continue;

                string? id = GetString(outObj, "Id");
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                outputs.Add(new DynamoOutputSpec(
                    id,
                    GetString(outObj, "Name") ?? "Output",
                    GetString(outObj, "Description") ?? string.Empty,
                    GetString(outObj, "Type") ?? "unknown"));
            }
        }

        var packageDeps = new List<DynamoPackageDependency>();
        if (root["NodeLibraryDependencies"] is JsonArray depsArray)
        {
            var seenPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonNode? item in depsArray)
            {
                if (item is not JsonObject depObj)
                    continue;

                string refType = GetString(depObj, "ReferenceType") ?? string.Empty;
                if (!string.Equals(refType, "Package", StringComparison.OrdinalIgnoreCase))
                    continue;

                string depName = GetString(depObj, "Name")?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(depName) || !seenPackages.Add(depName))
                    continue;

                packageDeps.Add(new DynamoPackageDependency(
                    depName,
                    GetString(depObj, "Version")?.Trim() ?? string.Empty,
                    refType));
            }
        }

        IReadOnlyList<DynamoPythonEngineUsage> pythonEngines = pythonEngineCounts
            .Select(kv => new DynamoPythonEngineUsage(kv.Key, kv.Value))
            .OrderByDescending(u => u.NodeCount)
            .ThenBy(u => u.EngineName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DynamoGraphInfo(name, description, uuid, inputs, outputs, packageDeps, pythonEngines);
    }

    private static DynamoInputSpec ParseInput(JsonObject inputObj, JsonObject? nodeObj, string id)
    {
        string name = GetString(inputObj, "Name") ?? GetString(nodeObj, "Name") ?? "Input";
        string description = GetString(inputObj, "Description") ?? GetString(nodeObj, "Description") ?? string.Empty;
        string type = (GetString(inputObj, "Type") ?? string.Empty).ToLowerInvariant();
        string type2 = (GetString(inputObj, "Type2") ?? string.Empty).ToLowerInvariant();
        string concreteType = GetString(nodeObj, "ConcreteType") ?? string.Empty;
        string nodeType = GetString(nodeObj, "NodeType") ?? string.Empty;

        IReadOnlyList<string>? choices = ReadChoices(nodeObj);
        int? selectedIndex = GetInt(inputObj, "SelectedIndex") ?? GetInt(nodeObj, "SelectedIndex");

        // Dropdown selection (e.g. AutoCADNodesUI ListHatchPattern, Layers, Styles)
        if (string.Equals(type2, "dropdownselection", StringComparison.OrdinalIgnoreCase) ||
            (choices != null && choices.Count > 0))
        {
            string val = GetString(inputObj, "Value")
                ?? GetString(nodeObj, "SelectedString")
                ?? (choices != null && selectedIndex is >= 0 && selectedIndex.Value < choices.Count
                    ? choices[selectedIndex.Value]
                    : string.Empty);

            if (selectedIndex == null && choices != null && !string.IsNullOrEmpty(val))
            {
                for (int i = 0; i < choices.Count; i++)
                {
                    if (string.Equals(choices[i], val, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }
            }

            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.Dropdown, val,
                Choices: choices ?? [],
                SelectedIndex: selectedIndex,
                ConcreteType: concreteType);
        }

        // Host selection nodes (Pick Point / Select Object / Select Objects in Civil 3D)
        if (type is "hostselection" or "selection" ||
            type2.Contains("selection", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("PickPoint", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("PointSelection", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("SelectObject", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("Selection", StringComparison.OrdinalIgnoreCase))
        {
            IReadOnlyList<string> instanceIds = ReadInstanceIds(nodeObj);
            string scalar = ReadScalarValueAsString(inputObj, nodeObj);

            if (concreteType.Contains("PickPoint", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("PointSelection", StringComparison.OrdinalIgnoreCase))
            {
                string current = instanceIds.Count > 0 ? instanceIds[0] : scalar;
                return new DynamoInputSpec(
                    id, name, description, DynamoInputKind.PickPoint, current,
                    ConcreteType: concreteType,
                    InitialInstanceIds: instanceIds);
            }

            if (concreteType.Contains("ObjectsSelection", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectObjects", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("MultipleElementSelection", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("ModelElementsSelection", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectModelElements", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectFaces", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectEdges", StringComparison.OrdinalIgnoreCase))
            {
                string current = instanceIds.Count > 0
                    ? DynamoSelectionFormat.FormatHandlesForOverride(instanceIds)
                    : scalar;
                return new DynamoInputSpec(
                    id, name, description, DynamoInputKind.SelectObjects, current,
                    ConcreteType: concreteType,
                    InitialInstanceIds: instanceIds);
            }

            if (concreteType.Contains("ObjectSelection", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectObject", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("ElementSelection", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("ModelElementSelection", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectModelElement", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectFace", StringComparison.OrdinalIgnoreCase) ||
                concreteType.Contains("SelectEdge", StringComparison.OrdinalIgnoreCase))
            {
                string current = instanceIds.Count > 0 ? instanceIds[0] : scalar;
                return new DynamoInputSpec(
                    id, name, description, DynamoInputKind.SelectObject, current,
                    ConcreteType: concreteType,
                    InitialInstanceIds: instanceIds);
            }

            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.HostSelection, scalar,
                ConcreteType: concreteType,
                InitialInstanceIds: instanceIds);
        }

        // Color input
        if (type == "color" ||
            string.Equals(nodeType, "ColorInputNode", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("ColorPalette", StringComparison.OrdinalIgnoreCase))
        {
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.Color, ReadColorHex(inputObj, nodeObj),
                ConcreteType: concreteType);
        }

        // Boolean input
        if (type is "bool" or "boolean" ||
            string.Equals(nodeType, "BooleanInputNode", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("BoolSelector", StringComparison.OrdinalIgnoreCase))
        {
            string raw = ReadScalarValueAsString(inputObj, nodeObj);
            bool b = string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) || raw == "1";
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.Boolean, b ? "true" : "false",
                ConcreteType: concreteType);
        }

        // File / Directory inputs
        if (type == "file" || concreteType.Contains("Filename", StringComparison.OrdinalIgnoreCase))
        {
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.FilePath, ReadScalarValueAsString(inputObj, nodeObj),
                ConcreteType: concreteType);
        }

        if (type == "directory" || concreteType.Contains("Directory", StringComparison.OrdinalIgnoreCase))
        {
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.DirectoryPath, ReadScalarValueAsString(inputObj, nodeObj),
                ConcreteType: concreteType);
        }

        // Number / Slider inputs
        double? min = GetDouble(inputObj, "MinimumValue") ?? GetDouble(nodeObj, "MinimumValue");
        double? max = GetDouble(inputObj, "MaximumValue") ?? GetDouble(nodeObj, "MaximumValue");
        double? step = GetDouble(inputObj, "StepValue") ?? GetDouble(nodeObj, "StepValue");
        string numberType = GetString(inputObj, "NumberType") ?? GetString(nodeObj, "NumberType") ?? string.Empty;
        bool isInteger = string.Equals(numberType, "Integer", StringComparison.OrdinalIgnoreCase) ||
                         concreteType.Contains("IntegerSlider", StringComparison.OrdinalIgnoreCase);

        if ((min.HasValue && max.HasValue) || concreteType.Contains("Slider", StringComparison.OrdinalIgnoreCase))
        {
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.NumberSlider,
                ReadScalarValueAsString(inputObj, nodeObj),
                IsInteger: isInteger,
                Minimum: min ?? 0,
                Maximum: max ?? 100,
                Step: step ?? (isInteger ? 1 : 0.1),
                ConcreteType: concreteType);
        }

        if (type is "number" or "double" or "int" or "integer" ||
            string.Equals(nodeType, "NumberInputNode", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("DoubleInput", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("IntegerInput", StringComparison.OrdinalIgnoreCase))
        {
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.Number,
                ReadScalarValueAsString(inputObj, nodeObj),
                IsInteger: isInteger,
                ConcreteType: concreteType);
        }

        // String / fallback
        if (type == "string" ||
            string.Equals(nodeType, "StringInputNode", StringComparison.OrdinalIgnoreCase) ||
            concreteType.Contains("StringInput", StringComparison.OrdinalIgnoreCase))
        {
            return new DynamoInputSpec(
                id, name, description, DynamoInputKind.String, ReadScalarValueAsString(inputObj, nodeObj),
                ConcreteType: concreteType);
        }

        return new DynamoInputSpec(
            id, name, description, DynamoInputKind.Unsupported, ReadScalarValueAsString(inputObj, nodeObj),
            ConcreteType: concreteType);
    }

    private static IReadOnlyList<string>? ReadChoices(JsonObject? nodeObj)
    {
        if (nodeObj == null)
            return null;

        if (nodeObj["ItemList"] is JsonArray itemArr)
        {
            var list = new List<string>(itemArr.Count);
            foreach (JsonNode? entry in itemArr)
                list.Add(entry?.ToString() ?? string.Empty);

            return list;
        }

        // CoreNodeModels.Input.CustomSelection stores { "Name": "Right", "Item": "1" } entries
        if (nodeObj["SerializedItems"] is JsonArray serializedArr)
        {
            var list = new List<string>(serializedArr.Count);
            foreach (JsonNode? entry in serializedArr)
            {
                if (entry is JsonObject obj)
                {
                    string label = GetString(obj, "Name") ?? GetString(obj, "Item") ?? string.Empty;
                    list.Add(label);
                }
                else if (entry != null)
                {
                    list.Add(entry.ToString());
                }
            }

            return list;
        }

        // EnumBase subclasses (AutoCAD / Civil 3D / Drainage) store { "Key": "Display Label" }
        if (nodeObj["EnumDictionary"] is JsonObject enumDict)
        {
            var list = new List<string>(enumDict.Count);
            foreach (KeyValuePair<string, JsonNode?> kv in enumDict)
                list.Add(kv.Value?.ToString() ?? kv.Key);

            return list;
        }

        return null;
    }

    private static IReadOnlyList<string> ReadInstanceIds(JsonObject? nodeObj)
    {
        if (nodeObj?["InstanceId"] is not JsonArray arr || arr.Count == 0)
            return [];

        var list = new List<string>(arr.Count);
        foreach (JsonNode? entry in arr)
        {
            string? val = entry?.ToString()?.Trim();
            if (!string.IsNullOrEmpty(val))
                list.Add(val);
        }

        return list;
    }

    private static string ReadScalarValueAsString(JsonObject inputObj, JsonObject? nodeObj)
    {
        JsonNode? valueNode = inputObj["Value"] ?? nodeObj?["InputValue"];
        if (valueNode == null)
            return string.Empty;

        if (valueNode is JsonValue jv)
        {
            if (jv.TryGetValue(out bool b))
                return b ? "true" : "false";
            if (jv.TryGetValue(out string? s))
                return s ?? string.Empty;
            if (jv.TryGetValue(out long l))
                return l.ToString(CultureInfo.InvariantCulture);
            if (jv.TryGetValue(out double d))
                return d.ToString(CultureInfo.InvariantCulture);
        }

        return valueNode.ToJsonString();
    }

    private static string ReadColorHex(JsonObject inputObj, JsonObject? nodeObj)
    {
        // Preferred: Node.InputValue = { "R": 127, "G": 255, "B": 0, "A": 255 }
        if (nodeObj?["InputValue"] is JsonObject colorObj)
        {
            int r = ClampByte(GetInt(colorObj, "R") ?? GetInt(colorObj, "Red") ?? 0);
            int g = ClampByte(GetInt(colorObj, "G") ?? GetInt(colorObj, "Green") ?? 0);
            int b = ClampByte(GetInt(colorObj, "B") ?? GetInt(colorObj, "Blue") ?? 0);
            int a = ClampByte(GetInt(colorObj, "A") ?? GetInt(colorObj, "Alpha") ?? 255);
            return a == 255 ? $"#{r:X2}{g:X2}{b:X2}" : $"#{a:X2}{r:X2}{g:X2}{b:X2}";
        }

        // Fallback: Input.Value = "{\"Red\":127,\"Blue\":0,\"Green\":255,\"Alpha\":255}"
        string? raw = GetString(inputObj, "Value");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                if (JsonNode.Parse(raw) is JsonObject parsed)
                {
                    int r = ClampByte(GetInt(parsed, "Red") ?? GetInt(parsed, "R") ?? 0);
                    int g = ClampByte(GetInt(parsed, "Green") ?? GetInt(parsed, "G") ?? 0);
                    int b = ClampByte(GetInt(parsed, "Blue") ?? GetInt(parsed, "B") ?? 0);
                    int a = ClampByte(GetInt(parsed, "Alpha") ?? GetInt(parsed, "A") ?? 255);
                    return a == 255 ? $"#{r:X2}{g:X2}{b:X2}" : $"#{a:X2}{r:X2}{g:X2}{b:X2}";
                }
            }
            catch
            {
                // Ignore malformed color JSON.
            }
        }

        return "#0696D7";
    }

    private static int ClampByte(int value) => Math.Clamp(value, 0, 255);

    private static string? GetString(JsonObject? obj, string propertyName)
    {
        if (obj == null || !obj.TryGetPropertyValue(propertyName, out JsonNode? node) || node == null)
            return null;

        if (node is JsonValue jv && jv.TryGetValue(out string? s))
            return s;

        return node.ToString();
    }

    private static int? GetInt(JsonObject? obj, string propertyName)
    {
        if (obj == null || !obj.TryGetPropertyValue(propertyName, out JsonNode? node) || node == null)
            return null;

        if (node is JsonValue jv)
        {
            if (jv.TryGetValue(out int i))
                return i;
            if (jv.TryGetValue(out long l))
                return (int)l;
            if (jv.TryGetValue(out double d))
                return (int)Math.Round(d);
            if (jv.TryGetValue(out string? s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                return parsed;
        }

        return null;
    }

    private static double? GetDouble(JsonObject? obj, string propertyName)
    {
        if (obj == null || !obj.TryGetPropertyValue(propertyName, out JsonNode? node) || node == null)
            return null;

        if (node is JsonValue jv)
        {
            if (jv.TryGetValue(out double d))
                return d;
            if (jv.TryGetValue(out long l))
                return l;
            if (jv.TryGetValue(out int i))
                return i;
            if (jv.TryGetValue(out string? s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                return parsed;
        }

        return null;
    }
}
