namespace Stream.Core.Execution;

public sealed record HostObjectPickResult(string Handle, string EntityTypeName);

public sealed record HostSelectionResult(
    bool Succeeded,
    bool Cancelled,
    IReadOnlyList<HostObjectPickResult> Objects,
    string? PointString = null,
    string? PointDisplay = null)
{
    public static HostSelectionResult Cancel { get; } = new(false, true, []);
    public static HostSelectionResult Empty { get; } = new(false, false, []);
}

/// <summary>
/// Abstraction for interactive Civil 3D / AutoCAD selection, handle validation,
/// and live drawing dropdown queries used by the Dynamo input dialog.
/// </summary>
public interface IDynamoHostInteractor
{
    HostSelectionResult PickSingleObject(string promptMessage);
    HostSelectionResult PickMultipleObjects(string promptMessage);
    HostSelectionResult PickPoint(string promptMessage);
    IReadOnlyList<HostObjectPickResult> ValidateHandles(IReadOnlyList<string> handles);
    IReadOnlyList<string>? QueryLiveChoices(string concreteType);
}
