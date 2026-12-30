using System.Collections.Concurrent;

namespace Stream.Core.Execution;

/// <summary>A pending request to open a Dynamo graph directly in the Dynamo editor window.</summary>
public sealed record DynamoOpenRequest(string ScriptPath, string DisplayName, string RunId);

/// <summary>
/// FIFO queue used to hand open-in-Dynamo requests from the Ribbon click handler into
/// the STREAMOPENDYN registered command in AutoCAD Document Command Context.
/// </summary>
public static class DynamoOpenRequestQueue
{
    private static readonly ConcurrentQueue<DynamoOpenRequest> s_queue = new();

    public static int Count => s_queue.Count;

    public static void Enqueue(DynamoOpenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        s_queue.Enqueue(request);
    }

    public static bool TryDequeue(out DynamoOpenRequest? request) => s_queue.TryDequeue(out request);

    public static void Clear()
    {
        while (s_queue.TryDequeue(out _))
        {
        }
    }
}
