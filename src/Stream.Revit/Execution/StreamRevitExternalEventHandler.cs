using System.Collections.Concurrent;
using Autodesk.Revit.UI;
using Stream.Core.Diagnostics;

namespace Stream.Revit.Execution;

/// <summary>
/// Thread-safe action queue executed inside a valid Revit API context via ExternalEvent.
/// </summary>
public sealed class StreamRevitExternalEventHandler : IExternalEventHandler
{
    private readonly ConcurrentQueue<Action<UIApplication>> _queue = new();
    private ExternalEvent? _externalEvent;

    public void Initialize()
    {
        _externalEvent ??= ExternalEvent.Create(this);
    }

    public void Enqueue(Action<UIApplication> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _queue.Enqueue(action);
        _externalEvent?.Raise();
    }

    public void Execute(UIApplication app)
    {
        while (_queue.TryDequeue(out Action<UIApplication>? action))
        {
            try
            {
                action(app);
            }
            catch (Exception ex)
            {
                StreamLog.Error("RevitEvent", "Unhandled error inside Stream ExternalEvent callback.", ex);
            }
        }
    }

    public string GetName() => "Stream.Revit.ExternalEventHandler";
}
