using System.Diagnostics;
using System.Globalization;

namespace Stream.Core.Diagnostics;

public enum OperationOutcome
{
    Pending,
    Succeeded,
    Warning,
    Cancelled,
    Failed,
}

public sealed class OperationScope : IDisposable
{
    private readonly string _module;
    private readonly string _operation;
    private readonly string? _previousRunId;
    private readonly string? _previousActiveOp;
    private readonly Stopwatch _stopwatch;
    private bool _finished;
    private bool _disposed;

    internal OperationScope(string module, string operation, string? context)
    {
        _module = string.IsNullOrWhiteSpace(module) ? "General" : module.Trim();
        _operation = string.IsNullOrWhiteSpace(operation) ? "Operation" : operation.Trim();
        _previousRunId = StreamLog.CurrentRunId;
        _previousActiveOp = StreamLog.LastActiveOperation;

        string spanId = Guid.NewGuid().ToString("N")[..8];
        RunId = string.IsNullOrEmpty(_previousRunId) ? spanId : $"{_previousRunId}.{spanId}";

        StreamLog.CurrentRunId = RunId;
        StreamLog.LastActiveOperation = $"[{_module}] {_operation} (run:{RunId})";

        _stopwatch = Stopwatch.StartNew();
        string suffix = string.IsNullOrWhiteSpace(context) ? string.Empty : $" | {context}";
        StreamLog.Info(_module, $"START {_operation}{suffix}", RunId);
    }

    public string RunId { get; }
    public long ElapsedMilliseconds => _stopwatch.ElapsedMilliseconds;
    public OperationOutcome Outcome { get; private set; } = OperationOutcome.Pending;
    public string? OutcomeSummary { get; private set; }

    public void Complete(string? summary = null)
    {
        if (_finished)
            return;

        _finished = true;
        _stopwatch.Stop();
        Outcome = OperationOutcome.Succeeded;
        OutcomeSummary = summary;
        string suffix = string.IsNullOrWhiteSpace(summary) ? string.Empty : $" | {summary}";
        StreamLog.Info(
            _module,
            string.Format(CultureInfo.InvariantCulture, "OK {0} ({1} ms){2}", _operation, _stopwatch.ElapsedMilliseconds, suffix),
            RunId);
    }

    public void Warn(string? summary = null, Exception? exception = null)
    {
        if (_finished)
            return;

        _finished = true;
        _stopwatch.Stop();
        Outcome = OperationOutcome.Warning;
        OutcomeSummary = summary;
        string suffix = string.IsNullOrWhiteSpace(summary) ? string.Empty : $" | {summary}";
        StreamLog.Warn(
            _module,
            string.Format(CultureInfo.InvariantCulture, "WARN {0} ({1} ms){2}", _operation, _stopwatch.ElapsedMilliseconds, suffix),
            exception,
            RunId);
    }

    public void Cancel(string? reason = null)
    {
        if (_finished)
            return;

        _finished = true;
        _stopwatch.Stop();
        Outcome = OperationOutcome.Cancelled;
        OutcomeSummary = reason;
        string suffix = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" | {reason}";
        StreamLog.Info(
            _module,
            string.Format(CultureInfo.InvariantCulture, "CANCEL {0} ({1} ms){2}", _operation, _stopwatch.ElapsedMilliseconds, suffix),
            RunId);
    }

    public void Fail(Exception exception, string? context = null, bool notifyEditor = true)
    {
        _finished = true;
        _stopwatch.Stop();
        Outcome = OperationOutcome.Failed;
        OutcomeSummary = context ?? exception.Message;
        string suffix = string.IsNullOrWhiteSpace(context) ? string.Empty : $" | {context}";
        StreamLog.Error(
            _module,
            string.Format(CultureInfo.InvariantCulture, "FAIL {0} ({1} ms){2}", _operation, _stopwatch.ElapsedMilliseconds, suffix),
            exception,
            RunId,
            notifyEditor);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (!_finished)
        {
            _stopwatch.Stop();
            StreamLog.Info(
                _module,
                string.Format(CultureInfo.InvariantCulture, "END {0} ({1} ms)", _operation, _stopwatch.ElapsedMilliseconds),
                RunId);
        }

        StreamLog.CurrentRunId = _previousRunId;
        StreamLog.LastActiveOperation = _previousActiveOp;
    }
}
