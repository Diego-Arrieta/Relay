using System.Collections.Concurrent;

namespace Stream.Core.Execution;

/// <summary>A pending silent Dynamo run dispatched to the STREAMRUNDYN command.</summary>
public sealed record DynamoRunRequest(string ScriptPath, string DisplayName, string RunId);

/// <summary>
/// FIFO queue used to hand a Dynamo run from the ribbon click handler to the STREAMRUNDYN
/// registered command, which executes in AutoCAD command context (same context as the native
/// AECCRUNDYNAMOSCRIPT command).
/// </summary>
public static class DynamoRunRequestQueue
{
    private static readonly ConcurrentQueue<DynamoRunRequest> s_queue = new();

    public static int Count => s_queue.Count;

    public static void Enqueue(DynamoRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        s_queue.Enqueue(request);
    }

    public static bool TryDequeue(out DynamoRunRequest? request) => s_queue.TryDequeue(out request);

    public static void Clear()
    {
        while (s_queue.TryDequeue(out _))
        {
        }
    }
}
