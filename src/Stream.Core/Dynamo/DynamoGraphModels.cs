namespace Stream.Core.Dynamo;

public enum DynamoInputKind
{
    NumberSlider,
    Number,
    String,
    Boolean,
    FilePath,
    DirectoryPath,
    Dropdown,
    Color,
    SelectObject,
    SelectObjects,
    PickPoint,
    HostSelection,
    Unsupported,
}

public sealed record DynamoInputSpec(
    string Id,
    string Name,
    string Description,
    DynamoInputKind Kind,
    string DefaultValue,
    bool IsInteger = false,
    double? Minimum = null,
    double? Maximum = null,
    double? Step = null,
    IReadOnlyList<string>? Choices = null,
    int? SelectedIndex = null,
    string ConcreteType = "",
    IReadOnlyList<string>? InitialInstanceIds = null)
{
    public bool IsInteractiveHostSelection =>
        Kind is DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects or DynamoInputKind.PickPoint;

    public bool IsEditable =>
        Kind is not DynamoInputKind.HostSelection and not DynamoInputKind.Unsupported;

    public bool PersistableOverride =>
        IsEditable && Kind is not DynamoInputKind.SelectObject and not DynamoInputKind.SelectObjects;
}

public sealed record DynamoOutputSpec(
    string Id,
    string Name,
    string Description,
    string Type);

public sealed record DynamoPackageDependency(
    string Name,
    string Version,
    string ReferenceType);

public sealed record DynamoPythonEngineUsage(
    string EngineName,
    int NodeCount);

public sealed record DynamoGraphInfo(
    string Name,
    string Description,
    string Uuid,
    IReadOnlyList<DynamoInputSpec> Inputs,
    IReadOnlyList<DynamoOutputSpec>? Outputs = null,
    IReadOnlyList<DynamoPackageDependency>? PackageDependencies = null,
    IReadOnlyList<DynamoPythonEngineUsage>? PythonEngines = null)
{
    public bool HasEditableInputs => Inputs.Any(i => i.IsEditable);

    public bool HasHostSelectionInputs =>
        Inputs.Any(i => i.Kind is DynamoInputKind.SelectObject
            or DynamoInputKind.SelectObjects
            or DynamoInputKind.PickPoint
            or DynamoInputKind.HostSelection);

    public bool HasUnsupportedHostSelectionInputs =>
        Inputs.Any(i => i.Kind is DynamoInputKind.HostSelection or DynamoInputKind.Unsupported);

    public bool HasInteractiveHostInputs => Inputs.Any(i => i.IsInteractiveHostSelection);

    public bool HasOutputs => (Outputs?.Count ?? 0) > 0;

    public bool HasPythonNodes => (PythonEngines?.Count ?? 0) > 0;
}
