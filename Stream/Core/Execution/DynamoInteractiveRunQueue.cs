using System.Collections.Concurrent;
using Stream.Core.Models;
using Stream.Core.Storage;

namespace Stream.Core.Execution;

/// <summary>A pending interactive Dynamo input session dispatched to the STREAMRUNINPUTS command.</summary>
public sealed record DynamoInteractiveRunRequest(
    StreamButton Button,
    string SourceDynPath,
    string DisplayName,
    StreamConfigStore Store,
    StreamConfig Config,
    bool IsDarkTheme,
    string RunId);

/// <summary>
/// FIFO queue used to hand interactive Dynamo input dialogs (with viewport picking and live DWG
/// dropdown queries) from the ribbon click handler into AutoCAD Document Command Context.
/// </summary>
public static class DynamoInteractiveRunQueue
{
    private static readonly ConcurrentQueue<DynamoInteractiveRunRequest> s_queue = new();

    public static int Count => s_queue.Count;

    public static void Enqueue(DynamoInteractiveRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        s_queue.Enqueue(request);
    }

    public static bool TryDequeue(out DynamoInteractiveRunRequest? request) => s_queue.TryDequeue(out request);

    public static void Clear()
    {
        while (s_queue.TryDequeue(out _))
        {
        }
    }
}
