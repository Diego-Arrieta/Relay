using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;
using Stream.Core.Execution;

namespace Stream.Revit.Execution;

/// <summary>
/// Revit implementation of <see cref="IDynamoHostInteractor"/>.
/// Must be called inside a valid Revit API context (ExternalEvent or IExternalCommand).
/// </summary>
public sealed class RevitDynamoHostInteractor : IDynamoHostInteractor
{
    private const string LogModule = "RevitDynamoHost";
    private readonly UIDocument _uiDoc;

    public RevitDynamoHostInteractor(UIDocument uiDoc)
    {
        _uiDoc = uiDoc ?? throw new ArgumentNullException(nameof(uiDoc));
    }

    public HostSelectionResult PickSingleObject(string promptMessage)
    {
        string prompt = string.IsNullOrWhiteSpace(promptMessage)
            ? "Select an element in Revit"
            : promptMessage.Trim();
        try
        {
            Reference? reference = _uiDoc.Selection.PickObject(ObjectType.Element, prompt);
            if (reference == null)
                return HostSelectionResult.Empty;

            Element? el = _uiDoc.Document.GetElement(reference);
            if (el == null)
                return HostSelectionResult.Empty;

            return new HostSelectionResult(true, false, [DescribeElement(el)]);
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return HostSelectionResult.Cancel;
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, "Failed to pick single element in Revit.", ex);
            return HostSelectionResult.Empty;
        }
    }

    public HostSelectionResult PickMultipleObjects(string promptMessage)
    {
        string prompt = string.IsNullOrWhiteSpace(promptMessage)
            ? "Select elements in Revit (click Finish when done)"
            : promptMessage.Trim();
        try
        {
            IList<Reference> refs = _uiDoc.Selection.PickObjects(ObjectType.Element, prompt);
            if (refs == null || refs.Count == 0)
                return HostSelectionResult.Empty;

            var items = new List<HostObjectPickResult>(refs.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Reference r in refs)
            {
                Element? el = _uiDoc.Document.GetElement(r);
                if (el != null && seen.Add(el.UniqueId))
                    items.Add(DescribeElement(el));
            }

            return items.Count == 0
                ? HostSelectionResult.Empty
                : new HostSelectionResult(true, false, items);
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return HostSelectionResult.Cancel;
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, "Failed to pick multiple elements in Revit.", ex);
            return HostSelectionResult.Empty;
        }
    }

    public HostSelectionResult PickPoint(string promptMessage)
    {
        string prompt = string.IsNullOrWhiteSpace(promptMessage)
            ? "Pick a point in Revit"
            : promptMessage.Trim();
        try
        {
            XYZ pt = _uiDoc.Selection.PickPoint(prompt);
            return new HostSelectionResult(
                Succeeded: true,
                Cancelled: false,
                Objects: [],
                PointString: DynamoSelectionFormat.FormatPointForDynamo(pt.X, pt.Y, pt.Z),
                PointDisplay: DynamoSelectionFormat.FormatPointDisplay(pt.X, pt.Y, pt.Z));
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return HostSelectionResult.Cancel;
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, "Failed to pick point in Revit.", ex);
            return HostSelectionResult.Empty;
        }
    }

    public IReadOnlyList<HostObjectPickResult> ValidateHandles(IReadOnlyList<string> handles)
    {
        if (handles == null || handles.Count == 0)
            return [];

        Document doc = _uiDoc.Document;
        var results = new List<HostObjectPickResult>(handles.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string raw in handles)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string uid = raw.Trim();
            if (!seen.Add(uid))
                continue;

            try
            {
                Element? el = doc.GetElement(uid);
                if (el != null)
                    results.Add(DescribeElement(el));
            }
            catch
            {
                // Ignore invalid UniqueIds.
            }
        }

        return results;
    }

    public IReadOnlyList<string>? QueryLiveChoices(string concreteType)
    {
        string shortName = ExtractShortClassName(concreteType);
        if (string.IsNullOrEmpty(shortName))
            return null;

        Document doc = _uiDoc.Document;
        try
        {
            IReadOnlyList<string>? items = shortName switch
            {
                "Categories" => doc.Settings.Categories
                    .Cast<Category>()
                    .Select(c => c.Name)
                    .ToList(),

                "Levels" => CollectNames(doc, BuiltInCategory.OST_Levels, elementTypes: false),
                "Views" => CollectNamesOfClass<Autodesk.Revit.DB.View>(doc),
                "ViewTypes" or "ViewFamilyTypes" => CollectNamesOfClass<ViewFamilyType>(doc),
                "Sheets" => CollectNamesOfClass<ViewSheet>(doc),
                "Phases" => CollectNamesOfClass<Phase>(doc),
                "WallTypes" => CollectNamesOfClass<WallType>(doc),
                "FloorTypes" => CollectNamesOfClass<FloorType>(doc),
                "CeilingTypes" => CollectNamesOfClass<CeilingType>(doc),
                "RoofTypes" => CollectNamesOfClass<RoofType>(doc),
                "TextNoteTypes" => CollectNamesOfClass<TextNoteType>(doc),
                "Families" or "FamilySelection" => CollectNamesOfClass<Family>(doc),
                "FamilyTypes" => CollectFamilyTypeNames(doc),
                "StructuralFramingTypes" => CollectNames(doc, BuiltInCategory.OST_StructuralFraming, elementTypes: true),
                "Worksets" => doc.IsWorkshared
                    ? new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).Select(w => w.Name).ToList()
                    : null,

                _ => null,
            };

            if (items != null && items.Count > 0)
            {
                return items
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            IReadOnlyList<string>? reflected = DynamoDropdownResolver.TryQueryItems(
                concreteType,
                GetRevitDynamoProbeDirectories());
            return reflected is { Count: > 0 } ? reflected : null;
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, $"Could not refresh live Revit choices for '{shortName}'; falling back to .dyn list.", ex);
            return null;
        }
    }

    private IReadOnlyList<string> GetRevitDynamoProbeDirectories()
    {
        var candidates = new List<string>();
        try
        {
            string version = _uiDoc.Document.Application.VersionNumber;
            string dynRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Autodesk",
                $"Revit {version}",
                "AddIns",
                "DynamoForRevit");

            candidates.Add(Path.Combine(dynRoot, "Revit", "nodes"));
            candidates.Add(Path.Combine(dynRoot, "Revit"));
            candidates.Add(Path.Combine(dynRoot, "nodes"));
            candidates.Add(dynRoot);
        }
        catch { }

        return candidates.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static HostObjectPickResult DescribeElement(Element el)
    {
        string typeName = !string.IsNullOrWhiteSpace(el.Category?.Name)
            ? el.Category.Name
            : el.GetType().Name;
        return new HostObjectPickResult(el.UniqueId, typeName);
    }

    private static IReadOnlyList<string> CollectNames(Document doc, BuiltInCategory category, bool elementTypes)
    {
        FilteredElementCollector col = new FilteredElementCollector(doc).OfCategory(category);
        col = elementTypes ? col.WhereElementIsElementType() : col.WhereElementIsNotElementType();
        return col.Select(e => e.Name).ToList();
    }

    private static IReadOnlyList<string> CollectNamesOfClass<T>(Document doc) where T : Element
        => new FilteredElementCollector(doc).OfClass(typeof(T)).Select(e => e.Name).ToList();

    private static IReadOnlyList<string> CollectFamilyTypeNames(Document doc)
        => new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfType<FamilySymbol>()
            .Select(fs => $"{fs.FamilyName}: {fs.Name}")
            .ToList();

    private static string ExtractShortClassName(string concreteType)
    {
        if (string.IsNullOrWhiteSpace(concreteType))
            return string.Empty;

        int comma = concreteType.IndexOf(',');
        string typeName = (comma >= 0 ? concreteType[..comma] : concreteType).Trim();
        int dot = typeName.LastIndexOf('.');
        return dot >= 0 ? typeName[(dot + 1)..] : typeName;
    }
}
