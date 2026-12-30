using System.Diagnostics;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Stream.Core.Diagnostics;
using AcadUiApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Stream.Core.Execution;

/// <summary>
/// Watches the AutoCAD command queue after Stream dispatches a command string and logs the real
/// outcome (ended / failed / cancelled / no confirmation within the timeout) with the originating
/// run id. Also restores FILEDIA when a command leaves it changed.
/// </summary>
/// <remarks>
/// "Dispatched" only means the string was queued with SendStringToExecute. This monitor closes
/// the gap: it subscribes to Document.CommandEnded / CommandFailed / CommandCancelled and to
/// Application.Idle for the timeout. An unknown command (e.g. AECCRUNDYNAMOSCRIPT when Dynamo is
/// not registered) never fires command events, so the Idle timeout is the only signal in that case.
/// All events run on AutoCAD's main thread.
/// </remarks>
internal sealed class CommandExecutionMonitor
{
    private const string Module = "Execute";

    private readonly Document _doc;
    private readonly string _commandName;
    private readonly string _displayName;
    private readonly string _runId;
    private readonly int _originalFiledia;
    private readonly int _timeoutSeconds;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    private EventHandler? _idleHandler;
    private CommandEventHandler? _endedHandler;
    private CommandEventHandler? _failedHandler;
    private CommandEventHandler? _cancelledHandler;
    private int _finished;

    private CommandExecutionMonitor(
        Document doc,
        string commandName,
        string displayName,
        string runId,
        int originalFiledia,
        int timeoutSeconds)
    {
        _doc = doc;
        _commandName = commandName;
        _displayName = displayName;
        _runId = runId;
        _originalFiledia = originalFiledia;
        _timeoutSeconds = timeoutSeconds;
    }

    /// <summary>
    /// Starts watching the command queue. Call this BEFORE <c>Document.SendStringToExecute</c>.
    /// </summary>
    public static CommandExecutionMonitor Watch(
        Document doc,
        string commandName,
        string displayName,
        string runId,
        int originalFiledia = 1,
        int timeoutSeconds = 20)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (string.IsNullOrWhiteSpace(commandName))
            throw new ArgumentException("Command name is required.", nameof(commandName));

        var monitor = new CommandExecutionMonitor(
            doc,
            commandName.Trim(),
            displayName ?? string.Empty,
            runId ?? string.Empty,
            originalFiledia,
            Math.Max(1, timeoutSeconds));

        monitor.Attach();
        return monitor;
    }

    private void Attach()
    {
        _endedHandler = (_, e) => OnCommandEvent(e.GlobalCommandName, CommandOutcome.Ended);
        _failedHandler = (_, e) => OnCommandEvent(e.GlobalCommandName, CommandOutcome.Failed);
        _cancelledHandler = (_, e) => OnCommandEvent(e.GlobalCommandName, CommandOutcome.Cancelled);

        _doc.CommandEnded += _endedHandler;
        _doc.CommandFailed += _failedHandler;
        _doc.CommandCancelled += _cancelledHandler;

        _idleHandler = (_, _) =>
        {
            if (_stopwatch.Elapsed >= TimeSpan.FromSeconds(_timeoutSeconds))
                Finish(CommandOutcome.NoConfirmation);
        };
        AcadUiApp.Idle += _idleHandler;
    }

    private void OnCommandEvent(string? eventCommandName, CommandOutcome outcome)
    {
        if (!ExecutionDiagnosticsFormat.MatchesCommandName(eventCommandName, _commandName))
            return;

        Finish(outcome);
    }

    private void Finish(CommandOutcome outcome)
    {
        if (Interlocked.Exchange(ref _finished, 1) != 0)
            return;

        Detach();
        int elapsedSeconds = (int)Math.Round(_stopwatch.Elapsed.TotalSeconds);

        try
        {
            switch (outcome)
            {
                case CommandOutcome.Ended:
                    StreamLog.Info(
                        Module,
                        $"Command {_commandName} finished | '{_displayName}' ({elapsedSeconds}s)",
                        _runId);
                    break;

                case CommandOutcome.Cancelled:
                    StreamLog.Warn(
                        Module,
                        $"Command {_commandName} was cancelled or aborted | '{_displayName}' ({elapsedSeconds}s)",
                        null,
                        _runId);
                    break;

                case CommandOutcome.Failed:
                    StreamLog.Warn(
                        Module,
                        $"Command {_commandName} failed | '{_displayName}' ({elapsedSeconds}s) | check the Civil 3D command line for the underlying message",
                        null,
                        _runId);
                    StreamLog.NotifyCommandLine(
                        $"[Stream] Command {_commandName} failed for '{_displayName}'. See {StreamLog.CurrentLogFilePath}");
                    break;

                case CommandOutcome.NoConfirmation:
                    StreamLog.Warn(
                        Module,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "No completion event for {0} after {1}s | '{2}' | the command may not be registered (is Dynamo for Civil 3D loaded?) or is still running; check the Civil 3D command line",
                            _commandName,
                            _timeoutSeconds,
                            _displayName),
                        null,
                        _runId);
                    StreamLog.NotifyCommandLine(
                        $"[Stream] No response from {_commandName} after {_timeoutSeconds}s for '{_displayName}'. It may not be registered; see {StreamLog.CurrentLogFilePath}");
                    break;
            }
        }
        catch
        {
            // Diagnostics must never break AutoCAD.
        }

        RestoreFiledia();
    }

    private void RestoreFiledia()
    {
        try
        {
            int current = ReadFiledia();
            if (current != _originalFiledia)
            {
                AcadUiApp.SetSystemVariable("FILEDIA", _originalFiledia);
                StreamLog.Info(Module, $"FILEDIA restored from {current} to {_originalFiledia}", _runId);
            }
        }
        catch
        {
            // Ignore if the document/editor closed mid-command.
        }
    }

    private void Detach()
    {
        try
        {
            _doc.CommandEnded -= _endedHandler;
            _doc.CommandFailed -= _failedHandler;
            _doc.CommandCancelled -= _cancelledHandler;
        }
        catch
        {
            // Ignore: document may already be closing.
        }

        try
        {
            if (_idleHandler != null)
                AcadUiApp.Idle -= _idleHandler;
        }
        catch
        {
            // Ignore.
        }

        _idleHandler = null;
    }

    private static int ReadFiledia()
    {
        try
        {
            object? val = AcadUiApp.GetSystemVariable("FILEDIA");
            if (val != null && int.TryParse(val.ToString(), out int parsed))
                return parsed == 0 ? 0 : 1;
        }
        catch
        {
            // Default to 1.
        }

        return 1;
    }

    private enum CommandOutcome
    {
        Ended,
        Failed,
        Cancelled,
        NoConfirmation,
    }
}
