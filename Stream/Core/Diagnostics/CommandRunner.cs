namespace Stream.Core.Diagnostics;

public static class CommandRunner
{
    public static void Run(string module, string commandName, Action action, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(action);

        using OperationScope scope = StreamLog.BeginOperation(module, $"Command:{commandName}", context);
        try
        {
            action();
            scope.Complete();
        }
        catch (OperationCanceledException)
        {
            scope.Cancel("cancelled");
        }
        catch (Exception ex)
        {
            scope.Fail(ex, notifyEditor: true);
        }
    }
}
