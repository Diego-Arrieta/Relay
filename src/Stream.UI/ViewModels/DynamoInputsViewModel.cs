using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Stream.Core.Dynamo;
using Stream.Core.Execution;
using WpfMedia = System.Windows.Media;

namespace Stream.UI.ViewModels;

public sealed partial class DynamoInputItemViewModel : ObservableObject
{
    private readonly List<HostObjectPickResult> _selectedObjects = [];
    private readonly Action<DynamoInputItemViewModel>? _pickRequested;
    private readonly Action? _selectionEdited;
    private bool _syncingPoint;

    public DynamoInputItemViewModel(
        DynamoInputSpec spec,
        string? savedValue,
        IReadOnlyList<string>? liveChoices = null,
        IReadOnlyList<HostObjectPickResult>? validatedObjects = null,
        Action<DynamoInputItemViewModel>? pickRequested = null,
        Action? selectionEdited = null)
    {
        Spec = spec;
        Id = spec.Id;
        Name = spec.Name;
        Description = spec.Description;
        Kind = spec.Kind;
        IsInteger = spec.IsInteger;
        Minimum = spec.Minimum ?? 0;
        Maximum = spec.Maximum ?? 100;
        Step = spec.Step ?? (spec.IsInteger ? 1 : 0.1);
        _pickRequested = pickRequested;
        _selectionEdited = selectionEdited;

        PickFromHostCommand = new ActionCommand(PickFromHost);
        ClearSelectionCommand = new ActionCommand(ClearSelection);
        PickColorCommand = new ActionCommand(PickColor);
        BrowsePathCommand = new ActionCommand(BrowsePath);

        if (liveChoices is { Count: > 0 })
        {
            Choices = liveChoices;
            IsLiveDocumentChoices = true;
        }
        else if (spec.Choices is { Count: > 0 })
        {
            Choices = spec.Choices;
            IsLiveDocumentChoices = false;
        }
        else if (Kind == DynamoInputKind.Dropdown && !string.IsNullOrWhiteSpace(spec.DefaultValue))
        {
            Choices = [spec.DefaultValue];
            IsLiveDocumentChoices = false;
        }
        else
        {
            Choices = [];
            IsLiveDocumentChoices = false;
        }

        FilteredChoices = new ObservableCollection<string>(Choices);

        if (Kind is DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects)
        {
            if (validatedObjects != null)
            {
                _selectedObjects.AddRange(validatedObjects);
                if (Kind == DynamoInputKind.SelectObject && _selectedObjects.Count > 1)
                    _selectedObjects.RemoveRange(1, _selectedObjects.Count - 1);
            }
            else if (spec.InitialInstanceIds is { Count: > 0 })
            {
                IEnumerable<string> initialIds = Kind == DynamoInputKind.SelectObject
                    ? spec.InitialInstanceIds.Take(1)
                    : spec.InitialInstanceIds;
                foreach (string handle in initialIds)
                    _selectedObjects.Add(new HostObjectPickResult(handle, string.Empty));
            }
            else if (!string.IsNullOrWhiteSpace(spec.DefaultValue))
            {
                IReadOnlyList<string> parsed = DynamoSelectionFormat.ParseHandles(spec.DefaultValue);
                IEnumerable<string> initialIds = Kind == DynamoInputKind.SelectObject ? parsed.Take(1) : parsed;
                foreach (string handle in initialIds)
                    _selectedObjects.Add(new HostObjectPickResult(handle, string.Empty));
            }

            UpdateObjectSelectionState(hadStaleInitial:
                _selectedObjects.Count == 0 &&
                validatedObjects != null &&
                ((spec.InitialInstanceIds?.Count ?? 0) > 0 || !string.IsNullOrWhiteSpace(spec.DefaultValue)));
        }
        else
        {
            // Never restore entity handles from saved overrides; scalars/dropdowns/points may restore.
            string initial = spec.PersistableOverride && !string.IsNullOrEmpty(savedValue)
                ? savedValue
                : spec.DefaultValue;
            ApplyValueString(initial);
        }
    }

    public DynamoInputSpec Spec { get; }
    public ICommand PickFromHostCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand PickColorCommand { get; }
    public ICommand BrowsePathCommand { get; }
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public DynamoInputKind Kind { get; }
    public bool IsInteger { get; }
    public double Minimum { get; }
    public double Maximum { get; }
    public double Step { get; }
    public IReadOnlyList<string> Choices { get; }
    public ObservableCollection<string> FilteredChoices { get; }
    public bool IsLiveDocumentChoices { get; }
    public bool ShowChoiceFilter => Kind == DynamoInputKind.Dropdown && Choices.Count >= 10;

    public IReadOnlyList<string> SelectedHandles =>
        _selectedObjects.Select(o => o.Handle).ToList();

    public string PickButtonLabel => Kind switch
    {
        DynamoInputKind.SelectObject => "Select Object...",
        DynamoInputKind.SelectObjects => "Select Objects...",
        DynamoInputKind.PickPoint => "Pick Point...",
        _ => "Select...",
    };

    public string RangeHint =>
        Kind == DynamoInputKind.NumberSlider
            ? string.Format(CultureInfo.InvariantCulture, "Range: {0} – {1} (step {2})", Minimum, Maximum, Step)
            : string.Empty;

    public string FilterCountHint =>
        ShowChoiceFilter && !string.IsNullOrWhiteSpace(ChoiceFilter)
            ? $"{FilteredChoices.Count} / {Choices.Count}"
            : string.Empty;

    [ObservableProperty]
    private string _choiceFilter = string.Empty;

    [ObservableProperty]
    private string _stringValue = string.Empty;

    [ObservableProperty]
    private double _numericValue;

    [ObservableProperty]
    private bool _boolValue;

    [ObservableProperty]
    private string? _selectedChoice;

    [ObservableProperty]
    private WpfMedia.Brush _colorPreviewBrush = WpfMedia.Brushes.DeepSkyBlue;

    [ObservableProperty]
    private string _selectionSummary = "No selection";

    [ObservableProperty]
    private string _selectionTooltip = string.Empty;

    [ObservableProperty]
    private bool _hasSelection;

    [ObservableProperty]
    private bool _isMissingRequiredSelection;

    [ObservableProperty]
    private string _pointX = string.Empty;

    [ObservableProperty]
    private string _pointY = string.Empty;

    [ObservableProperty]
    private string _pointZ = string.Empty;

    partial void OnChoiceFilterChanged(string value)
    {
        if (Kind != DynamoInputKind.Dropdown)
            return;

        string? previous = SelectedChoice;
        string term = (value ?? string.Empty).Trim();

        FilteredChoices.Clear();
        IEnumerable<string> matches = string.IsNullOrEmpty(term)
            ? Choices
            : Choices.Where(c => c.Contains(term, StringComparison.OrdinalIgnoreCase));

        foreach (string item in matches)
            FilteredChoices.Add(item);

        if (previous != null && FilteredChoices.Contains(previous))
            SelectedChoice = previous;

        OnPropertyChanged(nameof(FilterCountHint));
    }

    partial void OnNumericValueChanged(double value)
    {
        double rounded = IsInteger ? Math.Round(value) : Math.Round(value, 6);
        string text = IsInteger
            ? ((long)rounded).ToString(CultureInfo.InvariantCulture)
            : rounded.ToString(CultureInfo.InvariantCulture);

        if (!string.Equals(_stringValue, text, StringComparison.Ordinal))
        {
            _stringValue = text;
            OnPropertyChanged(nameof(StringValue));
        }
    }

    partial void OnStringValueChanged(string value)
    {
        if (Kind is DynamoInputKind.NumberSlider or DynamoInputKind.Number)
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            {
                if (Math.Abs(_numericValue - d) > 1e-9)
                {
                    _numericValue = d;
                    OnPropertyChanged(nameof(NumericValue));
                }
            }
        }
        else if (Kind == DynamoInputKind.Color)
        {
            UpdateColorSwatch(value);
        }
        else if (Kind == DynamoInputKind.PickPoint && !_syncingPoint)
        {
            SyncPointFieldsFromString(value);
        }
    }

    partial void OnPointXChanged(string value) => SyncPointStringFromFields();
    partial void OnPointYChanged(string value) => SyncPointStringFromFields();
    partial void OnPointZChanged(string value) => SyncPointStringFromFields();

    public void ApplyHostPick(HostSelectionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Succeeded)
            return;

        if (Kind == DynamoInputKind.PickPoint)
        {
            string pt = result.PointString ?? string.Empty;
            StringValue = pt;
            SyncPointFieldsFromString(pt);
            IsMissingRequiredSelection = false;
            _selectionEdited?.Invoke();
            return;
        }

        if (Kind is DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects)
        {
            _selectedObjects.Clear();
            if (Kind == DynamoInputKind.SelectObject)
            {
                if (result.Objects.Count > 0)
                    _selectedObjects.Add(result.Objects[0]);
            }
            else
            {
                _selectedObjects.AddRange(result.Objects);
            }

            UpdateObjectSelectionState(hadStaleInitial: false);
            IsMissingRequiredSelection = false;
            _selectionEdited?.Invoke();
        }
    }

    public void ResetToDefault()
    {
        ChoiceFilter = string.Empty;
        IsMissingRequiredSelection = false;
        _selectionEdited?.Invoke();

        if (Kind is DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects)
        {
            _selectedObjects.Clear();
            UpdateObjectSelectionState(hadStaleInitial: false);
            return;
        }

        ApplyValueString(Spec.DefaultValue);
    }

    public string ToOverrideString() => Kind switch
    {
        DynamoInputKind.Boolean => BoolValue ? "true" : "false",
        DynamoInputKind.Dropdown => SelectedChoice ?? StringValue,
        DynamoInputKind.NumberSlider or DynamoInputKind.Number =>
            IsInteger && double.TryParse(StringValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double iv)
                ? ((long)Math.Round(iv)).ToString(CultureInfo.InvariantCulture)
                : StringValue,
        DynamoInputKind.SelectObject => _selectedObjects.Count > 0 ? _selectedObjects[0].Handle : string.Empty,
        DynamoInputKind.SelectObjects => DynamoSelectionFormat.FormatHandlesForOverride(_selectedObjects.Select(o => o.Handle)),
        DynamoInputKind.PickPoint => FormatCurrentPointOverride(),
        _ => StringValue,
    };

    private string FormatCurrentPointOverride()
    {
        if (string.IsNullOrWhiteSpace(PointX) && string.IsNullOrWhiteSpace(PointY) && string.IsNullOrWhiteSpace(PointZ))
            return string.Empty;

        string xs = string.IsNullOrWhiteSpace(PointX) ? "0" : PointX.Trim();
        string ys = string.IsNullOrWhiteSpace(PointY) ? "0" : PointY.Trim();
        string zs = string.IsNullOrWhiteSpace(PointZ) ? "0" : PointZ.Trim();

        if (double.TryParse(xs, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
            double.TryParse(ys, NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
            double.TryParse(zs, NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
        {
            return DynamoSelectionFormat.FormatPointForDynamo(x, y, z);
        }

        return StringValue;
    }

    private void SyncPointFieldsFromString(string raw)
    {
        _syncingPoint = true;
        try
        {
            if (DynamoSelectionFormat.TryParsePoint3D(raw, out double x, out double y, out double z))
            {
                PointX = x.ToString("0.######", CultureInfo.InvariantCulture);
                PointY = y.ToString("0.######", CultureInfo.InvariantCulture);
                PointZ = z.ToString("0.######", CultureInfo.InvariantCulture);
                HasSelection = true;
                SelectionSummary = DynamoSelectionFormat.FormatPointDisplay(x, y, z);
                SelectionTooltip = SelectionSummary;
            }
            else
            {
                PointX = string.Empty;
                PointY = string.Empty;
                PointZ = string.Empty;
                HasSelection = false;
                SelectionSummary = "No point picked";
                SelectionTooltip = string.Empty;
            }
        }
        finally
        {
            _syncingPoint = false;
        }
    }

    private void SyncPointStringFromFields()
    {
        if (_syncingPoint || Kind != DynamoInputKind.PickPoint)
            return;

        _syncingPoint = true;
        try
        {
            if (string.IsNullOrWhiteSpace(PointX) && string.IsNullOrWhiteSpace(PointY) && string.IsNullOrWhiteSpace(PointZ))
            {
                StringValue = string.Empty;
                HasSelection = false;
                SelectionSummary = "No point picked";
                SelectionTooltip = string.Empty;
                return;
            }

            string xs = string.IsNullOrWhiteSpace(PointX) ? "0" : PointX.Trim();
            string ys = string.IsNullOrWhiteSpace(PointY) ? "0" : PointY.Trim();
            string zs = string.IsNullOrWhiteSpace(PointZ) ? "0" : PointZ.Trim();

            if (double.TryParse(xs, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
                double.TryParse(ys, NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
                double.TryParse(zs, NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
            {
                StringValue = DynamoSelectionFormat.FormatPointForDynamo(x, y, z);
                HasSelection = true;
                SelectionSummary = DynamoSelectionFormat.FormatPointDisplay(x, y, z);
                SelectionTooltip = SelectionSummary;
                IsMissingRequiredSelection = false;
                _selectionEdited?.Invoke();
            }
        }
        finally
        {
            _syncingPoint = false;
        }
    }

    private void UpdateObjectSelectionState(bool hadStaleInitial)
    {
        if (_selectedObjects.Count == 0)
        {
            HasSelection = false;
            StringValue = string.Empty;
            SelectionSummary = hadStaleInitial
                ? "Previous selection not found in this drawing"
                : Kind == DynamoInputKind.SelectObject
                    ? "No object selected"
                    : "No objects selected";
            SelectionTooltip = string.Empty;
            return;
        }

        HasSelection = true;
        StringValue = DynamoSelectionFormat.FormatHandlesForOverride(_selectedObjects.Select(o => o.Handle));
        SelectionSummary = DynamoSelectionFormat.SummarizeObjects(
            _selectedObjects.Select(o => (o.Handle, o.EntityTypeName)).ToList());
        SelectionTooltip = string.Join(", ", _selectedObjects.Take(20).Select(o => o.Handle))
            + (_selectedObjects.Count > 20 ? $", … (+{_selectedObjects.Count - 20} more)" : string.Empty);
    }

    private void ApplyValueString(string raw)
    {
        switch (Kind)
        {
            case DynamoInputKind.Boolean:
                BoolValue = string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) || raw == "1";
                StringValue = BoolValue ? "true" : "false";
                break;

            case DynamoInputKind.Dropdown:
                string? matched = Choices.FirstOrDefault(c => string.Equals(c, raw, StringComparison.OrdinalIgnoreCase))
                    ?? (Spec.SelectedIndex is >= 0 && Spec.SelectedIndex.Value < Choices.Count
                        ? Choices[Spec.SelectedIndex.Value]
                        : Choices.FirstOrDefault());
                SelectedChoice = matched;
                StringValue = matched ?? raw;
                break;

            case DynamoInputKind.NumberSlider:
            case DynamoInputKind.Number:
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    NumericValue = d;
                StringValue = raw;
                break;

            case DynamoInputKind.Color:
                StringValue = string.IsNullOrWhiteSpace(raw) ? "#0696D7" : raw;
                UpdateColorSwatch(StringValue);
                break;

            case DynamoInputKind.PickPoint:
                StringValue = raw;
                SyncPointFieldsFromString(raw);
                break;

            default:
                StringValue = raw;
                break;
        }
    }

    private void UpdateColorSwatch(string hex)
    {
        if (DynamoGraphPatcher.TryParseHexColor(hex, out int r, out int g, out int b, out int a))
        {
            var brush = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb((byte)a, (byte)r, (byte)g, (byte)b));
            brush.Freeze();
            ColorPreviewBrush = brush;
        }
    }

    private void PickFromHost()
    {
        _pickRequested?.Invoke(this);
    }

    private void ClearSelection()
    {
        if (Kind is DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects)
        {
            _selectedObjects.Clear();
            UpdateObjectSelectionState(hadStaleInitial: false);
            IsMissingRequiredSelection = false;
            _selectionEdited?.Invoke();
        }
        else if (Kind == DynamoInputKind.PickPoint)
        {
            StringValue = string.Empty;
            SyncPointFieldsFromString(string.Empty);
            IsMissingRequiredSelection = false;
            _selectionEdited?.Invoke();
        }
    }

    private void PickColor()
    {
        using var dlg = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
        };

        if (DynamoGraphPatcher.TryParseHexColor(StringValue, out int r, out int g, out int b, out _))
            dlg.Color = System.Drawing.Color.FromArgb(r, g, b);

        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            System.Drawing.Color c = dlg.Color;
            StringValue = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }
    }

    private void BrowsePath()
    {
        if (Kind == DynamoInputKind.FilePath)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Select file for {Name}",
                Filter = "All files (*.*)|*.*",
                CheckFileExists = true,
            };
            if (!string.IsNullOrWhiteSpace(StringValue))
            {
                string? dir = Path.GetDirectoryName(StringValue);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    dlg.InitialDirectory = dir;
            }

            if (dlg.ShowDialog() == true)
                StringValue = dlg.FileName;
        }
        else if (Kind == DynamoInputKind.DirectoryPath)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = $"Select folder for {Name}",
                Multiselect = false,
            };
            if (!string.IsNullOrWhiteSpace(StringValue) && Directory.Exists(StringValue))
                dlg.InitialDirectory = StringValue;

            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
                StringValue = dlg.FolderName;
        }
    }
}

public sealed partial class DynamoInputsViewModel : ObservableObject
{
    private bool _confirmedRunWithMissingSelections;

    public DynamoInputsViewModel(
        string buttonTitle,
        DynamoGraphInfo graphInfo,
        IReadOnlyDictionary<string, string>? savedOverrides,
        bool saveLastValues,
        bool closeAfterRun = true,
        IDynamoHostInteractor? hostInteractor = null,
        IReadOnlyList<DynamoPreflightIssue>? preflightIssues = null)
    {
        ButtonTitle = buttonTitle.Replace('\n', ' ');
        GraphTitle = string.IsNullOrWhiteSpace(graphInfo.Name) ? ButtonTitle : graphInfo.Name;
        Description = graphInfo.Description;
        HasHostSelectionInputs = graphInfo.HasHostSelectionInputs;
        HasUnsupportedHostSelectionInputs = graphInfo.HasUnsupportedHostSelectionInputs;
        PreflightIssues = preflightIssues ?? [];
        SaveLastInputValues = saveLastValues;
        CloseAfterRun = closeAfterRun;
        ResetDefaultsCommand = new ActionCommand(ResetDefaults);

        Inputs = new ObservableCollection<DynamoInputItemViewModel>(
            graphInfo.Inputs.Select(spec =>
            {
                string? saved = null;
                savedOverrides?.TryGetValue(spec.Id, out saved);

                IReadOnlyList<string>? liveChoices = null;
                IReadOnlyList<HostObjectPickResult>? validatedObjects = null;

                if (hostInteractor != null)
                {
                    if (spec.Kind == DynamoInputKind.Dropdown && !string.IsNullOrWhiteSpace(spec.ConcreteType))
                        liveChoices = hostInteractor.QueryLiveChoices(spec.ConcreteType);

                    if (spec.Kind is DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects)
                    {
                        IReadOnlyList<string> handles = spec.InitialInstanceIds is { Count: > 0 }
                            ? spec.InitialInstanceIds
                            : DynamoSelectionFormat.ParseHandles(spec.DefaultValue);
                        validatedObjects = handles.Count > 0
                            ? hostInteractor.ValidateHandles(handles)
                            : [];
                    }
                }

                return new DynamoInputItemViewModel(
                    spec,
                    saved,
                    liveChoices,
                    validatedObjects,
                    item => PickRequested?.Invoke(item),
                    ClearValidationWarning);
            }));
    }

    public event Action<DynamoInputItemViewModel>? PickRequested;

    public string ButtonTitle { get; }
    public string GraphTitle { get; }
    public string Description { get; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool HasHostSelectionInputs { get; }
    public bool HasUnsupportedHostSelectionInputs { get; }
    public IReadOnlyList<DynamoPreflightIssue> PreflightIssues { get; }
    public bool HasPreflightIssues => PreflightIssues.Count > 0;
    public string PreflightSummaryText =>
        PreflightIssues.Count == 0
            ? string.Empty
            : string.Join(Environment.NewLine, PreflightIssues.Select(i => $"• {i.Title} — {i.Detail}"));

    public ObservableCollection<DynamoInputItemViewModel> Inputs { get; }

    [ObservableProperty]
    private bool _saveLastInputValues;

    /// <summary>When true (default) the dialog closes after clicking Run; when false it stays open so the script can be run again with other values.</summary>
    [ObservableProperty]
    private bool _closeAfterRun;

    [ObservableProperty]
    private string _validationMessage = string.Empty;

    public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);

    public string RunButtonLabel => _confirmedRunWithMissingSelections ? "Run Anyway" : "Run Script";

    partial void OnValidationMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasValidationMessage));

    public bool ValidateBeforeRun()
    {
        var missing = new List<DynamoInputItemViewModel>();
        foreach (DynamoInputItemViewModel item in Inputs)
        {
            bool isEmpty = item.Spec.IsInteractiveHostSelection && !item.HasSelection;
            item.IsMissingRequiredSelection = isEmpty;
            if (isEmpty)
                missing.Add(item);
        }

        if (missing.Count == 0)
        {
            ClearValidationWarning();
            return true;
        }

        if (_confirmedRunWithMissingSelections)
            return true;

        string names = string.Join(", ", missing.Take(3).Select(i => $"'{i.Name}'"));
        if (missing.Count > 3)
            names += $" (+{missing.Count - 3} more)";

        ValidationMessage = $"Missing selection input(s): {names}. Select them in the model or click 'Run Anyway' to continue.";
        _confirmedRunWithMissingSelections = true;
        OnPropertyChanged(nameof(RunButtonLabel));
        return false;
    }

    public void ClearValidationWarning()
    {
        if (!_confirmedRunWithMissingSelections && string.IsNullOrEmpty(ValidationMessage))
            return;

        _confirmedRunWithMissingSelections = false;
        ValidationMessage = string.Empty;
        OnPropertyChanged(nameof(RunButtonLabel));
    }

    public Dictionary<string, string> CollectOverrides()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DynamoInputItemViewModel item in Inputs)
        {
            if (item.Spec.IsEditable)
                result[item.Id] = item.ToOverrideString();
        }

        return result;
    }

    /// <summary>
    /// Collects overrides safe to persist across drawings (excludes entity handles bound to the active DWG).
    /// </summary>
    public Dictionary<string, string> CollectPersistableOverrides()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DynamoInputItemViewModel item in Inputs)
        {
            if (item.Spec.PersistableOverride)
                result[item.Id] = item.ToOverrideString();
        }

        return result;
    }

    public Dictionary<string, IReadOnlyList<string>> CollectRefreshedChoices()
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (DynamoInputItemViewModel item in Inputs)
        {
            if (item.IsLiveDocumentChoices && item.Choices.Count > 0)
                result[item.Id] = item.Choices;
        }

        return result;
    }

    public ICommand ResetDefaultsCommand { get; }

    private void ResetDefaults()
    {
        foreach (DynamoInputItemViewModel item in Inputs)
            item.ResetToDefault();
    }
}

public sealed class DynamoInputTemplateSelector : DataTemplateSelector
{
    public DataTemplate? NumberSliderTemplate { get; set; }
    public DataTemplate? NumberTemplate { get; set; }
    public DataTemplate? StringTemplate { get; set; }
    public DataTemplate? BooleanTemplate { get; set; }
    public DataTemplate? PathTemplate { get; set; }
    public DataTemplate? DropdownTemplate { get; set; }
    public DataTemplate? ColorTemplate { get; set; }
    public DataTemplate? SelectObjectTemplate { get; set; }
    public DataTemplate? PickPointTemplate { get; set; }
    public DataTemplate? HostSelectionTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        if (item is not DynamoInputItemViewModel vm)
            return base.SelectTemplate(item, container);

        return vm.Kind switch
        {
            DynamoInputKind.NumberSlider => NumberSliderTemplate,
            DynamoInputKind.Number => NumberTemplate,
            DynamoInputKind.Boolean => BooleanTemplate,
            DynamoInputKind.FilePath or DynamoInputKind.DirectoryPath => PathTemplate,
            DynamoInputKind.Dropdown => DropdownTemplate,
            DynamoInputKind.Color => ColorTemplate,
            DynamoInputKind.SelectObject or DynamoInputKind.SelectObjects => SelectObjectTemplate,
            DynamoInputKind.PickPoint => PickPointTemplate,
            DynamoInputKind.HostSelection or DynamoInputKind.Unsupported => HostSelectionTemplate,
            _ => StringTemplate,
        };
    }
}
