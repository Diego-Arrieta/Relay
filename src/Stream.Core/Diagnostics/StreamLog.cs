using System.Globalization;
using System.Text;

namespace Stream.Core.Diagnostics;

/// <summary>
/// Thread-safe, zero-dependency diagnostic logger for Stream.
/// Writes timestamped lines to <c>%LOCALAPPDATA%\Stream\logs\stream-yyyy-MM-dd.log</c>
/// with daily + size rotation, 14-day retention, <see cref="AsyncLocal{T}"/> RunId correlation,
/// immediate flush and <see cref="FileShare.ReadWrite"/>. Never throws.
/// </summary>
public static class StreamLog
{
    public const long DefaultMaxFileBytes = 10L * 1024L * 1024L;
    public const int DefaultRetentionDays = 14;
    public const int DefaultMaxFiles = 30;
    private const string FilePrefix = "stream-";
    private const string FileExtension = ".log";

    private static readonly object s_gate = new();
    private static readonly AsyncLocal<string?> s_currentRunId = new();
    private static readonly UTF8Encoding s_utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static string s_logDirectory = ResolveDefaultDirectory();
    private static Func<DateTime> s_clock = () => DateTime.Now;
    private static int s_retentionDays = DefaultRetentionDays;
    private static long s_maxFileBytes = DefaultMaxFileBytes;
    private static int s_maxFiles = DefaultMaxFiles;

    private static Func<string?>? s_drawingContextProvider;
    private static Action<string>? s_commandLineNotifier;
    private static string? s_lastDateStamp;
    private static int s_partIndex;
    private static string? s_activeFilePath;
    private static string? s_lastActiveOperation;
    private static bool s_sessionBannerWritten;

    public static string LogDirectory
    {
        get
        {
            lock (s_gate)
                return s_logDirectory;
        }
    }

    public static string CurrentLogFilePath
    {
        get
        {
            lock (s_gate)
                return ResolveActiveFilePathLocked(s_clock());
        }
    }

    public static string? CurrentRunId
    {
        get => s_currentRunId.Value;
        internal set => s_currentRunId.Value = value;
    }

    public static string? LastActiveOperation
    {
        get
        {
            lock (s_gate)
                return s_lastActiveOperation;
        }
        internal set
        {
            lock (s_gate)
                s_lastActiveOperation = value;
        }
    }

    public static void Initialize(
        string appVersion,
        Func<string?>? drawingContextProvider = null,
        Action<string>? commandLineNotifier = null,
        string? hostSubdirectory = null)
    {
        lock (s_gate)
        {
            if (!string.IsNullOrWhiteSpace(hostSubdirectory) &&
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("STREAM_LOG_DIR")) &&
                !s_sessionBannerWritten)
            {
                s_logDirectory = ResolveDefaultDirectory(hostSubdirectory);
                s_lastDateStamp = null;
                s_partIndex = 0;
                s_activeFilePath = null;
            }

            s_drawingContextProvider = drawingContextProvider;
            s_commandLineNotifier = commandLineNotifier;

            if (s_sessionBannerWritten)
                return;

            s_sessionBannerWritten = true;
            DateTime now = s_clock();
            string path = ResolveActiveFilePathLocked(now);
            PruneOldLogsLocked(now);

            string banner = string.Format(
                CultureInfo.InvariantCulture,
                "=== Stream session started | time={0:yyyy-MM-dd HH:mm:ss.fff} | version={1} | pid={2} | user={3} | machine={4} | os={5} | log={6} ===",
                now,
                appVersion,
                Environment.ProcessId,
                Environment.UserName,
                Environment.MachineName,
                Environment.OSVersion.VersionString,
                path);

            AppendRawLocked(path, banner);
        }
    }

    internal static void ConfigureForTests(
        string directory,
        Func<DateTime>? clock = null,
        int retentionDays = DefaultRetentionDays,
        long maxFileBytes = DefaultMaxFileBytes,
        int maxFiles = DefaultMaxFiles,
        Func<string?>? drawingContextProvider = null,
        Action<string>? commandLineNotifier = null)
    {
        lock (s_gate)
        {
            s_logDirectory = directory;
            s_clock = clock ?? (() => DateTime.Now);
            s_retentionDays = Math.Max(0, retentionDays);
            s_maxFileBytes = Math.Max(256, maxFileBytes);
            s_maxFiles = Math.Max(1, maxFiles);
            s_drawingContextProvider = drawingContextProvider;
            s_commandLineNotifier = commandLineNotifier;
            s_lastDateStamp = null;
            s_partIndex = 0;
            s_activeFilePath = null;
            s_lastActiveOperation = null;
            s_sessionBannerWritten = false;
        }
    }

    internal static void ResetDefaults()
    {
        lock (s_gate)
        {
            s_logDirectory = ResolveDefaultDirectory();
            s_clock = () => DateTime.Now;
            s_retentionDays = DefaultRetentionDays;
            s_maxFileBytes = DefaultMaxFileBytes;
            s_maxFiles = DefaultMaxFiles;
            s_drawingContextProvider = null;
            s_commandLineNotifier = null;
            s_lastDateStamp = null;
            s_partIndex = 0;
            s_activeFilePath = null;
            s_lastActiveOperation = null;
            s_sessionBannerWritten = false;
        }

        s_currentRunId.Value = null;
    }

    public static OperationScope BeginOperation(string module, string operation, string? context = null)
        => new(module, operation, context);

    public static void Info(string module, string message, string? runId = null)
        => Write("INFO ", module, message, exception: null, runId, notifyEditor: false);

    public static void Warn(string module, string message, Exception? exception = null, string? runId = null)
        => Write("WARN ", module, message, exception, runId, notifyEditor: false);

    public static void Error(
        string module,
        string message,
        Exception? exception = null,
        string? runId = null,
        bool notifyEditor = true)
        => Write("ERROR", module, message, exception, runId, notifyEditor);

    public static void Fatal(
        string module,
        string message,
        Exception? exception = null,
        string? runId = null,
        bool notifyEditor = true)
        => Write("FATAL", module, message, exception, runId, notifyEditor);

    internal static void NotifyCommandLine(string message)
    {
        try
        {
            Action<string>? notifier;
            lock (s_gate)
                notifier = s_commandLineNotifier;

            notifier?.Invoke(message);
        }
        catch
        {
            // Never break caller logic if editor cannot be reached.
        }
    }

    public static IReadOnlyList<string> GetRecentErrors(int maxCount = 5)
    {
        if (maxCount <= 0)
            return Array.Empty<string>();

        try
        {
            string path = CurrentLogFilePath;
            if (!File.Exists(path))
                return Array.Empty<string>();

            var errors = new List<string>();
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, s_utf8NoBom);
            while (reader.ReadLine() is { } line)
            {
                if (line.Contains("] [ERROR]", StringComparison.Ordinal) ||
                    line.Contains("] [FATAL]", StringComparison.Ordinal))
                {
                    errors.Add(line);
                }
            }

            return errors.Count <= maxCount
                ? errors
                : errors.Skip(errors.Count - maxCount).ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Returns the last <paramref name="maxCount"/> non-empty lines of the active log file, oldest first.
    /// Used by STREAMLOGS to show the full recent trace (not only errors).
    /// </summary>
    public static IReadOnlyList<string> GetRecentLines(int maxCount = 40)
    {
        if (maxCount <= 0)
            return Array.Empty<string>();

        try
        {
            string path = CurrentLogFilePath;
            if (!File.Exists(path))
                return Array.Empty<string>();

            var tail = new Queue<string>(maxCount);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, s_utf8NoBom);
            while (reader.ReadLine() is { } line)
            {
                if (line.Length == 0 || line.StartsWith("   ", StringComparison.Ordinal) || line.StartsWith("  ", StringComparison.Ordinal))
                    continue; // skip indented exception continuation lines

                if (tail.Count == maxCount)
                    tail.Dequeue();
                tail.Enqueue(line);
            }

            return tail.ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static void Write(
        string level,
        string module,
        string message,
        Exception? exception,
        string? explicitRunId,
        bool notifyEditor)
    {
        string resolvedModule = string.IsNullOrWhiteSpace(module) ? "General" : module.Trim();
        string? runId = !string.IsNullOrWhiteSpace(explicitRunId)
            ? explicitRunId
            : s_currentRunId.Value;

        try
        {
            string docName = SafeDrawingName();
            string runTag = string.IsNullOrEmpty(runId) ? "-" : runId;

            var sb = new StringBuilder();
            lock (s_gate)
            {
                DateTime now = s_clock();
                sb.Append('[').Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append("] ");
                sb.Append('[').Append(level).Append("] ");
                sb.Append("[run:").Append(runTag).Append("] ");
                sb.Append('[').Append(resolvedModule).Append("] ");
                sb.Append(message);
                if (!string.Equals(docName, "<none>", StringComparison.Ordinal) &&
                    !message.Contains("doc=\"", StringComparison.Ordinal))
                {
                    sb.Append(" | doc=\"").Append(docName).Append('"');
                }

                if (exception != null)
                {
                    sb.AppendLine();
                    AppendExceptionDetails(sb, exception, depth: 0);
                }

                string path = ResolveActiveFilePathLocked(now);
                AppendRawLocked(path, sb.ToString().TrimEnd());
            }

            if (notifyEditor)
            {
                string shortRun = string.IsNullOrEmpty(runId) ? "" : $" #{runId}";
                string errDetail = exception != null ? $": {exception.Message}" : string.Empty;
                NotifyCommandLine($"[ERROR{shortRun}] [{resolvedModule}] {message}{errDetail} (run STREAMLOGS for details)");
            }
        }
        catch
        {
            // Logging must never throw.
        }
    }

    private static string SafeDrawingName()
    {
        try
        {
            Func<string?>? provider;
            lock (s_gate)
                provider = s_drawingContextProvider;

            string? raw = provider?.Invoke();
            if (string.IsNullOrWhiteSpace(raw))
                return "<none>";

            string fileName = Path.GetFileName(raw);
            return string.IsNullOrWhiteSpace(fileName) ? raw : fileName;
        }
        catch
        {
            return "<unknown>";
        }
    }

    private static void AppendExceptionDetails(StringBuilder sb, Exception exception, int depth)
    {
        string indent = new(' ', (depth + 1) * 2);
        string prefix = depth == 0 ? string.Empty : "Caused by: ";
        sb.Append(indent)
          .Append(prefix)
          .Append(exception.GetType().FullName ?? exception.GetType().Name)
          .Append(" (HR=0x")
          .Append(exception.HResult.ToString("X8", CultureInfo.InvariantCulture))
          .Append("): ")
          .AppendLine(exception.Message);

        if (!string.IsNullOrWhiteSpace(exception.StackTrace))
        {
            foreach (string traceLine in exception.StackTrace.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
                sb.Append(indent).Append("  ").AppendLine(traceLine.TrimStart());
        }

        if (exception is AggregateException aggregate)
        {
            foreach (Exception inner in aggregate.Flatten().InnerExceptions)
                AppendExceptionDetails(sb, inner, depth + 1);
        }
        else if (exception.InnerException != null)
        {
            AppendExceptionDetails(sb, exception.InnerException, depth + 1);
        }
    }

    private static string ResolveActiveFilePathLocked(DateTime now)
    {
        Directory.CreateDirectory(s_logDirectory);
        string dateStamp = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (!string.Equals(dateStamp, s_lastDateStamp, StringComparison.Ordinal))
        {
            s_lastDateStamp = dateStamp;
            s_partIndex = 0;
            s_activeFilePath = BuildLogFilePath(s_logDirectory, dateStamp, s_partIndex);

            while (File.Exists(s_activeFilePath) && new FileInfo(s_activeFilePath).Length >= s_maxFileBytes)
            {
                s_partIndex++;
                s_activeFilePath = BuildLogFilePath(s_logDirectory, dateStamp, s_partIndex);
            }

            PruneOldLogsLocked(now);
        }
        else if (s_activeFilePath == null)
        {
            s_activeFilePath = BuildLogFilePath(s_logDirectory, dateStamp, s_partIndex);
        }
        else if (File.Exists(s_activeFilePath) && new FileInfo(s_activeFilePath).Length >= s_maxFileBytes)
        {
            s_partIndex++;
            s_activeFilePath = BuildLogFilePath(s_logDirectory, dateStamp, s_partIndex);
        }

        return s_activeFilePath;
    }

    private static void AppendRawLocked(string path, string text)
    {
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        using var writer = new StreamWriter(stream, s_utf8NoBom);
        writer.WriteLine(text);
        writer.Flush();
    }

    private static void PruneOldLogsLocked(DateTime now)
    {
        try
        {
            if (!Directory.Exists(s_logDirectory))
                return;

            DateTime cutoff = now.Date.AddDays(-s_retentionDays);
            List<FileInfo> files = new DirectoryInfo(s_logDirectory)
                .GetFiles($"{FilePrefix}*{FileExtension}")
                .OrderByDescending(f => f.LastWriteTime)
                .ToList();

            for (int i = 0; i < files.Count; i++)
            {
                FileInfo file = files[i];
                if (string.Equals(file.FullName, s_activeFilePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool expiredByAge = s_retentionDays > 0 && TryExtractDate(file.Name, out DateTime fileDate)
                    ? fileDate.Date < cutoff
                    : s_retentionDays > 0 && file.LastWriteTime < cutoff;

                if (expiredByAge || i >= s_maxFiles)
                {
                    try { file.Delete(); } catch { /* best-effort */ }
                }
            }
        }
        catch
        {
            // Ignore cleanup failures.
        }
    }

    private static bool TryExtractDate(string fileName, out DateTime date)
    {
        date = default;
        if (!fileName.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase) ||
            fileName.Length < FilePrefix.Length + 10)
            return false;

        string datePart = fileName.Substring(FilePrefix.Length, 10);
        return DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static string BuildLogFilePath(string directory, string dateStamp, int partIndex)
    {
        string fileName = partIndex == 0
            ? $"{FilePrefix}{dateStamp}{FileExtension}"
            : $"{FilePrefix}{dateStamp}.{partIndex}{FileExtension}";
        return Path.Combine(directory, fileName);
    }

    private static string ResolveDefaultDirectory(string? hostSubdirectory = null)
    {
        string? custom = Environment.GetEnvironmentVariable("STREAM_LOG_DIR");
        if (!string.IsNullOrWhiteSpace(custom))
            return custom.Trim();

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrWhiteSpace(hostSubdirectory)
            ? Path.Combine(localAppData, "Stream", "logs")
            : Path.Combine(localAppData, "Stream", hostSubdirectory, "logs");
    }
}
