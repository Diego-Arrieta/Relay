using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Stream.Core.Dynamo;

public static class DynamoGraphPatcher
{
    public static string WritePatchedTempCopy(
        string originalDynPath,
        IReadOnlyDictionary<string, string> overrides,
        string tempDirectory,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? updatedChoices = null)
    {
        if (string.IsNullOrWhiteSpace(originalDynPath) || !File.Exists(originalDynPath))
            throw new FileNotFoundException("Dynamo graph (.dyn) not found.", originalDynPath);

        string json = File.ReadAllText(originalDynPath);
        string patched = PatchJson(json, overrides, updatedChoices);

        Directory.CreateDirectory(tempDirectory);
        string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(originalDynPath));
        string outPath = Path.Combine(tempDirectory, $"{baseName}_{Guid.NewGuid():N}.dyn");
        File.WriteAllText(outPath, patched);
        return outPath;
    }

    public static string PatchJson(
        string json,
        IReadOnlyDictionary<string, string> overrides,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? updatedChoices = null)
    {
        ArgumentNullException.ThrowIfNull(overrides);

        DynamoGraphInfo parsedInfo = DynamoGraphParser.ParseJson(json);
        var specsById = parsedInfo.Inputs.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

        JsonObject root = JsonNode.Parse(json)?.AsObject()
            ?? throw new InvalidDataException("Invalid Dynamo graph JSON root.");

        var inputsById = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        if (root["Inputs"] is JsonArray inputsArray)
        {
            foreach (JsonNode? n in inputsArray)
            {
                if (n is JsonObject obj && obj["Id"]?.GetValue<string>() is { } id)
                    inputsById[id] = obj;
            }
        }

        var nodesById = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        if (root["Nodes"] is JsonArray nodesArray)
        {
            foreach (JsonNode? n in nodesArray)
            {
                if (n is JsonObject obj && obj["Id"]?.GetValue<string>() is { } id)
                    nodesById[id] = obj;
            }
        }

        foreach ((string id, string rawValue) in overrides)
        {
            if (!specsById.TryGetValue(id, out DynamoInputSpec? spec) || !spec.IsEditable)
                continue;

            inputsById.TryGetValue(id, out JsonObject? inputObj);
            nodesById.TryGetValue(id, out JsonObject? nodeObj);

            switch (spec.Kind)
            {
                case DynamoInputKind.NumberSlider:
                case DynamoInputKind.Number:
                    ApplyNumber(inputObj, nodeObj, spec.IsInteger, rawValue);
                    break;

                case DynamoInputKind.Boolean:
                    ApplyBoolean(inputObj, nodeObj, rawValue);
                    break;

                case DynamoInputKind.Dropdown:
                    IReadOnlyList<string>? refreshed = null;
                    updatedChoices?.TryGetValue(id, out refreshed);
                    ApplyDropdown(inputObj, nodeObj, spec.Choices, refreshed, rawValue);
                    break;

                case DynamoInputKind.Color:
                    ApplyColor(inputObj, nodeObj, rawValue);
                    break;

                case DynamoInputKind.SelectObject:
                    ApplySelectObject(inputObj, nodeObj, rawValue);
                    break;

                case DynamoInputKind.SelectObjects:
                    ApplySelectObjects(inputObj, nodeObj, rawValue);
                    break;

                case DynamoInputKind.PickPoint:
                    ApplyPickPoint(inputObj, nodeObj, rawValue);
                    break;

                case DynamoInputKind.String:
                case DynamoInputKind.FilePath:
                case DynamoInputKind.DirectoryPath:
                    if (inputObj != null)
                        inputObj["Value"] = rawValue;
                    if (nodeObj != null)
                        nodeObj["InputValue"] = rawValue;
                    break;
            }
        }

        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void ApplyNumber(JsonObject? inputObj, JsonObject? nodeObj, bool isInteger, string rawValue)
    {
        if (isInteger && long.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
        {
            if (inputObj != null)
                inputObj["Value"] = l.ToString(CultureInfo.InvariantCulture);
            if (nodeObj != null)
                nodeObj["InputValue"] = l;
            return;
        }

        if (double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            if (isInteger)
            {
                long rounded = (long)Math.Round(d);
                if (inputObj != null)
                    inputObj["Value"] = rounded.ToString(CultureInfo.InvariantCulture);
                if (nodeObj != null)
                    nodeObj["InputValue"] = rounded;
            }
            else
            {
                if (inputObj != null)
                    inputObj["Value"] = d.ToString(CultureInfo.InvariantCulture);
                if (nodeObj != null)
                    nodeObj["InputValue"] = d;
            }
        }
    }

    private static void ApplyBoolean(JsonObject? inputObj, JsonObject? nodeObj, string rawValue)
    {
        bool b = string.Equals(rawValue, "true", StringComparison.OrdinalIgnoreCase) || rawValue == "1";
        if (inputObj != null)
            inputObj["Value"] = b ? "true" : "false";
        if (nodeObj != null)
            nodeObj["InputValue"] = b;
    }

    private static void ApplyDropdown(
        JsonObject? inputObj,
        JsonObject? nodeObj,
        IReadOnlyList<string>? originalChoices,
        IReadOnlyList<string>? refreshedChoices,
        string rawValue)
    {
        IReadOnlyList<string>? choices = refreshedChoices is { Count: > 0 }
            ? refreshedChoices
            : originalChoices;

        if (refreshedChoices is { Count: > 0 } && nodeObj != null && nodeObj["ItemList"] is JsonArray)
        {
            var newArr = new JsonArray();
            foreach (string item in refreshedChoices)
                newArr.Add(JsonValue.Create(item));
            nodeObj["ItemList"] = newArr;
        }

        int index = -1;
        string selectedString = rawValue;

        if (choices != null && choices.Count > 0)
        {
            for (int i = 0; i < choices.Count; i++)
            {
                if (string.Equals(choices[i], rawValue, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    selectedString = choices[i];
                    break;
                }
            }

            if (index < 0 && int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedIdx) &&
                parsedIdx >= 0 && parsedIdx < choices.Count)
            {
                index = parsedIdx;
                selectedString = choices[parsedIdx];
            }
        }

        if (inputObj != null)
        {
            inputObj["Value"] = selectedString;
            if (index >= 0)
                inputObj["SelectedIndex"] = index;
        }

        if (nodeObj != null)
        {
            nodeObj["SelectedString"] = selectedString;
            if (index >= 0)
                nodeObj["SelectedIndex"] = index;
        }
    }

    private static void ApplySelectObject(JsonObject? inputObj, JsonObject? nodeObj, string rawValue)
    {
        IReadOnlyList<string> handles = DynamoSelectionFormat.ParseHandles(rawValue);
        string? first = handles.Count > 0 ? handles[0] : null;

        if (nodeObj != null)
        {
            var arr = new JsonArray();
            if (first != null)
                arr.Add(JsonValue.Create(first));
            nodeObj["InstanceId"] = arr;
        }

        if (inputObj != null)
            inputObj["Value"] = first ?? string.Empty;
    }

    private static void ApplySelectObjects(JsonObject? inputObj, JsonObject? nodeObj, string rawValue)
    {
        IReadOnlyList<string> handles = DynamoSelectionFormat.ParseHandles(rawValue);

        if (nodeObj != null)
        {
            var arr = new JsonArray();
            foreach (string handle in handles)
                arr.Add(JsonValue.Create(handle));
            nodeObj["InstanceId"] = arr;
        }

        if (inputObj != null)
            inputObj["Value"] = DynamoSelectionFormat.FormatHandlesForOverride(handles);
    }

    private static void ApplyPickPoint(JsonObject? inputObj, JsonObject? nodeObj, string rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            if (nodeObj != null)
                nodeObj["InstanceId"] = new JsonArray();
            if (inputObj != null)
                inputObj["Value"] = string.Empty;
            return;
        }

        if (!DynamoSelectionFormat.TryParsePoint3D(rawValue, out double x, out double y, out double z))
            return;

        string formatted = DynamoSelectionFormat.FormatPointForDynamo(x, y, z);
        if (nodeObj != null)
            nodeObj["InstanceId"] = new JsonArray(JsonValue.Create(formatted));
        if (inputObj != null)
            inputObj["Value"] = formatted;
    }

    private static void ApplyColor(JsonObject? inputObj, JsonObject? nodeObj, string rawHex)
    {
        if (!TryParseHexColor(rawHex, out int r, out int g, out int b, out int a))
            return;

        if (nodeObj != null)
        {
            nodeObj["InputValue"] = new JsonObject
            {
                ["R"] = r,
                ["G"] = g,
                ["B"] = b,
                ["A"] = a,
            };
        }

        if (inputObj != null)
        {
            inputObj["Value"] = $"{{\"Red\":{r},\"Blue\":{b},\"Green\":{g},\"Alpha\":{a}}}";
        }
    }

    public static bool TryParseHexColor(string? text, out int r, out int g, out int b, out int a)
    {
        r = g = b = 0;
        a = 255;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string hex = text.Trim().TrimStart('#');
        if (hex.Length == 6)
        {
            if (int.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                int.TryParse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                int.TryParse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
            {
                a = 255;
                return true;
            }
        }
        else if (hex.Length == 8)
        {
            if (int.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a) &&
                int.TryParse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                int.TryParse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                int.TryParse(hex[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
            {
                return true;
            }
        }

        return false;
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "graph" : cleaned;
    }
}
