using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;

namespace Stream.Core.Execution;

/// <summary>
/// Runs a Dynamo graph through the same public API Civil 3D uses inside its native
/// AECCRUNDYNAMOSCRIPT command: <c>AcDynamoRuntime.RunDynamoAction</c> +
/// <c>AcDynamoRuntime.RunDynamoScript(path)</c>. This bypasses the interactive file prompt
/// that the native command always shows (it never reads a command-line path argument).
/// </summary>
/// <remarks>
/// The runtime is bound late through cached reflection instead of referencing AcDynamo.dll at
/// compile time, so one source tree stays compatible with every Civil 3D series (2025/2026/2027)
/// and plain AutoCAD hosts. When the AcDynamo runtime type cannot be resolved, <see cref="TryRun"/>
/// throws <see cref="InvalidOperationException"/> so the caller can fall back to dispatching
/// through the command queue.
/// </remarks>
internal static class AcDynamoScriptRunner
{
    private const string Module = "Dynamo";
    private const string RuntimeTypeName = "Autodesk.AutoCAD.DynamoApp.AcDynamoRuntime";
    private const string RuntimeAssemblyName = "AcDynamo";

    private static readonly object s_bindingLock = new();
    private static RuntimeBinding? s_binding;

    public static string? TryGetDynamoVersion()
    {
        try
        {
            RuntimeBinding binding = GetBinding();
            string ver = binding.SafeGetVersion();
            return string.IsNullOrWhiteSpace(ver) || ver == "?" ? null : ver;
        }
        catch
        {
            return null;
        }
    }

    public static bool TryRun(string scriptPath, string displayName, string runId, out string message)
    {
        DynamoRunResult result = RunDetailed(scriptPath, displayName, runId);
        message = result.ToEditorMessage();
        return result.Succeeded;
    }

    public static DynamoRunResult RunDetailed(
        string scriptPath,
        string displayName,
        string runId,
        IReadOnlyList<DynamoOutputSpec>? declaredOutputs = null,
        IReadOnlyList<DynamoPreflightIssue>? preflightIssues = null)
    {
        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            string missing = $"Dynamo script not found: '{scriptPath}'.";
            StreamLog.Warn(Module, missing, null, runId);
            return new DynamoRunResult(false, displayName, TimeSpan.Zero, [], [], missing, preflightIssues);
        }

        RuntimeBinding binding = GetBinding();

        if (binding.IsDynamoStarted())
        {
            // Same guard as the native command: the runtime cannot run a script while the
            // Dynamo editor window is open.
            string editorOpen = "The Dynamo editor window is open. Close it and run the script again.";
            StreamLog.Warn(Module, $"Dynamo editor is open (DynamoStarted=true) | '{displayName}' | {editorOpen}", null, runId);
            return new DynamoRunResult(false, displayName, TimeSpan.Zero, [], [], editorOpen, preflightIssues);
        }

        var stopwatch = Stopwatch.StartNew();
        var rawWarnings = new List<string>();
        IReadOnlyList<DynamoEvaluatedOutput> capturedOutputs = [];

        StreamLog.Info(
            Module,
            $"Dynamo run starting | '{displayName}' | path=\"{scriptPath}\" | DynamoVersion={binding.SafeGetVersion()} | HostVersion={binding.SafeGetHostVersion()}",
            runId);

        try
        {
            binding.RunDynamoAction(
                () => binding.RunDynamoScript(scriptPath),
                () => StreamLog.Info(Module, $"Dynamo evaluation started | '{displayName}'", runId),
                warnings =>
                {
                    if (warnings != null)
                    {
                        foreach (string? warning in warnings)
                        {
                            if (string.IsNullOrWhiteSpace(warning))
                                continue;

                            rawWarnings.Add(warning);
                            StreamLog.Warn(Module, $"Dynamo graph warning | '{displayName}' | {warning}", null, runId);
                        }
                    }

                    // Capture evaluated output values before DynamoModel shuts down.
                    capturedOutputs = DynamoOutputFormatter.CaptureEvaluatedOutputs(binding.GetDynamoModel(), declaredOutputs, runId);
                },
                () => StreamLog.Info(Module, $"Dynamo model shutdown | '{displayName}'", runId));
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            Exception root = Unwrap(ex);
            StreamLog.Error(
                Module,
                string.Format(CultureInfo.InvariantCulture, "Dynamo execution failed | '{0}' ({1} ms)", displayName, stopwatch.ElapsedMilliseconds),
                root,
                runId,
                notifyEditor: false);
            return new DynamoRunResult(
                succeeded: false,
                displayName,
                stopwatch.Elapsed,
                capturedOutputs,
                DynamoRunResult.GroupWarnings(rawWarnings),
                errorMessage: $"Dynamo failed for '{displayName}': {root.Message}",
                preflightIssues: preflightIssues);
        }

        stopwatch.Stop();
        IReadOnlyList<DynamoWarningGroup> warningGroups = DynamoRunResult.GroupWarnings(rawWarnings);
        string elapsed = stopwatch.Elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture);
        StreamLog.Info(
            Module,
            string.Format(CultureInfo.InvariantCulture, "Dynamo run finished | '{0}' | {1}s | warnings={2} | outputs={3}",
                displayName, elapsed, rawWarnings.Count, capturedOutputs.Count),
            runId);

        return new DynamoRunResult(
            succeeded: true,
            displayName,
            stopwatch.Elapsed,
            capturedOutputs,
            warningGroups,
            errorMessage: null,
            preflightIssues: preflightIssues);
    }

    private static IReadOnlyList<DynamoEvaluatedOutput> CaptureEvaluatedOutputs(
        object? dynamoModel,
        IReadOnlyList<DynamoOutputSpec>? declaredOutputs,
        string runId)
    {
        if (dynamoModel == null)
            return [];

        try
        {
            object? workspace = dynamoModel.GetType()
                .GetProperty("CurrentWorkspace", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(dynamoModel);
            if (workspace == null)
                return [];

            if (workspace.GetType()
                .GetProperty("Nodes", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(workspace) is not IEnumerable nodes)
            {
                return [];
            }

            var declaredById = new Dictionary<string, DynamoOutputSpec>(StringComparer.OrdinalIgnoreCase);
            if (declaredOutputs != null)
            {
                foreach (DynamoOutputSpec spec in declaredOutputs)
                    declaredById[NormalizeGuid(spec.Id)] = spec;
            }

            var results = new List<DynamoEvaluatedOutput>();
            foreach (object? node in nodes)
            {
                if (node == null)
                    continue;

                Type nodeType = node.GetType();
                bool isSetAsOutput = nodeType
                    .GetProperty("IsSetAsOutput", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node) is true;

                object? guidObj = nodeType
                    .GetProperty("GUID", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node);
                string normalizedId = guidObj is Guid g
                    ? g.ToString("N")
                    : NormalizeGuid(guidObj?.ToString());

                DynamoOutputSpec? declared = null;
                bool matchesDeclared = !string.IsNullOrEmpty(normalizedId) &&
                                       declaredById.TryGetValue(normalizedId, out declared);

                if (!isSetAsOutput && !matchesDeclared)
                    continue;

                string name = !string.IsNullOrWhiteSpace(declared?.Name)
                    ? declared!.Name
                    : (nodeType.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(node) as string)
                      ?? "Output";

                object? cachedValue = nodeType
                    .GetProperty("CachedValue", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(node);

                string formatted = FormatMirrorData(cachedValue, depth: 0);
                results.Add(new DynamoEvaluatedOutput(normalizedId, name, formatted));
            }

            return results;
        }
        catch (Exception ex)
        {
            StreamLog.Warn(Module, "Could not capture evaluated Dynamo outputs.", ex, runId);
            return [];
        }
    }

    private static string FormatMirrorData(object? mirrorData, int depth)
    {
        if (mirrorData == null)
            return "null";

        try
        {
            Type type = mirrorData.GetType();
            bool isNull = type.GetProperty("IsNull", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData) is true;
            if (isNull)
                return "null";

            bool isCollection = type.GetProperty("IsCollection", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData) is true;
            if (isCollection && depth < 2)
            {
                MethodInfo? getElements = type.GetMethod("GetElements", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
                if (getElements?.Invoke(mirrorData, null) is IEnumerable elements)
                {
                    var items = new List<string>();
                    int total = 0;
                    foreach (object? elem in elements)
                    {
                        total++;
                        if (items.Count < 20)
                            items.Add(FormatMirrorData(elem, depth + 1));
                    }

                    if (total > 20)
                        items.Add($"… (+{total - 20} more)");

                    return "[" + string.Join(", ", items) + "]";
                }
            }

            string? stringData = type.GetProperty("StringData", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData) as string;
            if (!string.IsNullOrEmpty(stringData))
                return stringData;

            object? data = type.GetProperty("Data", BindingFlags.Public | BindingFlags.Instance)?.GetValue(mirrorData);
            if (data != null)
                return Convert.ToString(data, CultureInfo.InvariantCulture) ?? string.Empty;

            return mirrorData.ToString() ?? string.Empty;
        }
        catch
        {
            return mirrorData.ToString() ?? string.Empty;
        }
    }

    private static string NormalizeGuid(string? raw)
        => string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Trim().Replace("-", string.Empty);

    /// <summary>
    /// Opens the Dynamo editor window (starting it if not yet open) and loads the specified
    /// .dyn graph directly in Manual execution mode so it can be inspected or edited.
    /// </summary>
    public static bool TryOpenInEditor(string scriptPath, string displayName, string runId, out string message)
    {
        message = string.Empty;

        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            message = $"Dynamo script not found: '{scriptPath}'.";
            StreamLog.Warn(Module, message, null, runId);
            return false;
        }

        RuntimeBinding binding = GetBinding();

        try
        {
            bool startedNow = false;
            if (!binding.IsDynamoStarted())
            {
                binding.StartDynamo(noUI: false);
                startedNow = true;
            }

            object? dynamoModel = binding.GetDynamoModel();
            if (dynamoModel == null)
            {
                message = "Dynamo editor started, but DynamoModel was not available to open the graph automatically.";
                StreamLog.Warn(Module, message, null, runId);
                return false;
            }

            object? view = binding.GetView();
            Window? window = view as Window;

            void OpenFileAndFocus()
            {
                try
                {
                    InvokeOpenFileFromPath(dynamoModel, scriptPath, forceManualExecutionMode: true);
                    if (window != null)
                    {
                        if (window.WindowState == WindowState.Minimized)
                            window.WindowState = WindowState.Normal;
                        window.Activate();
                    }

                    StreamLog.Info(
                        Module,
                        $"Opened '{displayName}' in Dynamo editor | startedNow={startedNow} | path=\"{scriptPath}\"",
                        runId);
                }
                catch (Exception ex)
                {
                    Exception root = Unwrap(ex);
                    StreamLog.Error(Module, $"Failed to open '{displayName}' in Dynamo editor.", root, runId, notifyEditor: false);
                }
            }

            if (window != null && !window.IsLoaded)
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, OpenFileAndFocus);
            }
            else if (window != null && !window.Dispatcher.CheckAccess())
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, OpenFileAndFocus);
            }
            else
            {
                OpenFileAndFocus();
            }

            message = $"Opening '{Path.GetFileName(scriptPath)}' in Dynamo...";
            return true;
        }
        catch (Exception ex)
        {
            Exception root = Unwrap(ex);
            StreamLog.Error(Module, $"Failed to launch Dynamo editor for '{displayName}'.", root, runId, notifyEditor: false);
            message = $"Could not open '{displayName}' in Dynamo: {root.Message}";
            return false;
        }
    }

    private static void InvokeOpenFileFromPath(object dynamoModel, string scriptPath, bool forceManualExecutionMode)
    {
        Type modelType = dynamoModel.GetType();
        MethodInfo? twoArg = modelType.GetMethod(
            "OpenFileFromPath",
            BindingFlags.Public | BindingFlags.Instance,
            binder: null,
            types: [typeof(string), typeof(bool)],
            modifiers: null);
        if (twoArg != null)
        {
            twoArg.Invoke(dynamoModel, [scriptPath, forceManualExecutionMode]);
            return;
        }

        MethodInfo? oneArg = modelType.GetMethod(
            "OpenFileFromPath",
            BindingFlags.Public | BindingFlags.Instance,
            binder: null,
            types: [typeof(string)],
            modifiers: null);
        if (oneArg != null)
        {
            oneArg.Invoke(dynamoModel, [scriptPath]);
            return;
        }

        throw new InvalidOperationException("DynamoModel.OpenFileFromPath was not found.");
    }

    private static RuntimeBinding GetBinding()
    {
        RuntimeBinding? binding = Volatile.Read(ref s_binding);
        if (binding != null)
            return binding;

        lock (s_bindingLock)
        {
            binding = s_binding;
            if (binding != null)
                return binding;

            binding = RuntimeBinding.Resolve();
            Volatile.Write(ref s_binding, binding);
            return binding;
        }
    }

    private static Exception Unwrap(Exception ex)
        => ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;

    private sealed class RuntimeBinding
    {
        private readonly PropertyInfo _dynamoStarted;
        private readonly PropertyInfo? _dynamoModel;
        private readonly PropertyInfo? _view;
        private readonly PropertyInfo? _version;
        private readonly PropertyInfo? _hostVersion;
        private readonly Action<bool>? _startDynamo;
        private readonly Action<string> _runDynamoScript;
        private readonly Action<Action, Action, Action<IList<string>>, Action> _runDynamoAction;

        private RuntimeBinding(
            PropertyInfo dynamoStarted,
            PropertyInfo? dynamoModel,
            PropertyInfo? view,
            PropertyInfo? version,
            PropertyInfo? hostVersion,
            Action<bool>? startDynamo,
            Action<string> runDynamoScript,
            Action<Action, Action, Action<IList<string>>, Action> runDynamoAction)
        {
            _dynamoStarted = dynamoStarted;
            _dynamoModel = dynamoModel;
            _view = view;
            _version = version;
            _hostVersion = hostVersion;
            _startDynamo = startDynamo;
            _runDynamoScript = runDynamoScript;
            _runDynamoAction = runDynamoAction;
        }

        public static RuntimeBinding Resolve()
        {
            Type type = ResolveRuntimeType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

            PropertyInfo started = type.GetProperty("DynamoStarted", flags)
                ?? throw new InvalidOperationException(
                    $"{RuntimeTypeName}.DynamoStarted was not found; cannot run Dynamo graphs through the AcDynamo runtime API.");

            MethodInfo runScript = type.GetMethod(
                    "RunDynamoScript",
                    flags,
                    binder: null,
                    types: [typeof(string)],
                    modifiers: null)
                ?? throw new InvalidOperationException(
                    $"{RuntimeTypeName}.RunDynamoScript(string) was not found; cannot run Dynamo graphs through the AcDynamo runtime API.");

            MethodInfo runAction = type.GetMethod(
                    "RunDynamoAction",
                    flags,
                    binder: null,
                    types: [typeof(Action), typeof(Action), typeof(Action<IList<string>>), typeof(Action)],
                    modifiers: null)
                ?? throw new InvalidOperationException(
                    $"{RuntimeTypeName}.RunDynamoAction(Action, Action, Action<IList<string>>, Action) was not found; the AcDynamo runtime API differs in this Civil 3D version.");

            MethodInfo? startDynamoMethod = type.GetMethod(
                "StartDynamo",
                flags,
                binder: null,
                types: [typeof(bool)],
                modifiers: null);
            Action<bool>? startDynamo = startDynamoMethod != null
                ? (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), startDynamoMethod)
                : null;

            return new RuntimeBinding(
                started,
                type.GetProperty("DynamoModel", flags),
                type.GetProperty("View", flags),
                type.GetProperty("Version", flags),
                type.GetProperty("HostVersion", flags),
                startDynamo,
                (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), runScript),
                (Action<Action, Action, Action<IList<string>>, Action>)Delegate.CreateDelegate(
                    typeof(Action<Action, Action, Action<IList<string>>, Action>),
                    runAction));
        }

        private static Type ResolveRuntimeType()
        {
            Type? type = Type.GetType($"{RuntimeTypeName}, {RuntimeAssemblyName}", throwOnError: false);
            if (type != null)
                return type;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(RuntimeTypeName, throwOnError: false, ignoreCase: false);
                if (type != null)
                    return type;
            }

            throw new InvalidOperationException(
                $"AcDynamo runtime type '{RuntimeTypeName}' is not available in this host ({RuntimeAssemblyName}.dll not loaded).");
        }

        public bool IsDynamoStarted()
        {
            object? value;
            try
            {
                value = _dynamoStarted.GetValue(null);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                throw ex.InnerException;
            }

            return value is true;
        }

        public void StartDynamo(bool noUI)
        {
            if (_startDynamo == null)
                throw new InvalidOperationException($"{RuntimeTypeName}.StartDynamo(bool) was not found.");

            _startDynamo(noUI);
        }

        public object? GetDynamoModel() => _dynamoModel?.GetValue(null);

        public object? GetView() => _view?.GetValue(null);

        public string SafeGetVersion() => SafeGetString(_version);

        public string SafeGetHostVersion() => SafeGetString(_hostVersion);

        private static string SafeGetString(PropertyInfo? property)
        {
            if (property == null)
                return "?";

            try
            {
                return property.GetValue(null) as string ?? string.Empty;
            }
            catch
            {
                return "?";
            }
        }

        public void RunDynamoScript(string scriptPath) => _runDynamoScript(scriptPath);

        public void RunDynamoAction(
            Action action,
            Action startedCallback,
            Action<IList<string>> warningsCallback,
            Action shutdownCallback)
            => _runDynamoAction(action, startedCallback, warningsCallback, shutdownCallback);
    }
}
