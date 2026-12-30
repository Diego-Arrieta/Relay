using System.Collections;
using System.Globalization;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Stream.Core.Diagnostics;
using Stream.Core.Dynamo;

namespace Stream.Core.Execution;

/// <summary>
/// AutoCAD / Civil 3D implementation of <see cref="IDynamoHostInteractor"/>.
/// Must be called in AutoCAD Document Command Context so viewport prompts work reliably.
/// Uses pure AutoCAD.NET APIs and cached reflection for Civil 3D document collections.
/// </summary>
public sealed class AutoCadDynamoHostInteractor : IDynamoHostInteractor
{
    private const string LogModule = "DynamoHost";

    private readonly Document _doc;

    public AutoCadDynamoHostInteractor(Document doc)
    {
        _doc = doc ?? throw new ArgumentNullException(nameof(doc));
    }

    public HostSelectionResult PickSingleObject(string promptMessage)
    {
        Editor ed = _doc.Editor;
        string prompt = string.IsNullOrWhiteSpace(promptMessage)
            ? "\n[Stream] Select an object: "
            : $"\n[Stream] {promptMessage.Trim()}: ";

        var options = new PromptEntityOptions(prompt)
        {
            AllowNone = false,
        };

        PromptEntityResult result = ed.GetEntity(options);
        if (result.Status == PromptStatus.Cancel)
            return HostSelectionResult.Cancel;
        if (result.Status != PromptStatus.OK || result.ObjectId.IsNull)
            return HostSelectionResult.Empty;

        HostObjectPickResult? info = DescribeObjectIds([result.ObjectId]).FirstOrDefault();
        return info == null
            ? HostSelectionResult.Empty
            : new HostSelectionResult(true, false, [info]);
    }

    public HostSelectionResult PickMultipleObjects(string promptMessage)
    {
        Editor ed = _doc.Editor;
        string prompt = string.IsNullOrWhiteSpace(promptMessage)
            ? "\n[Stream] Select objects: "
            : $"\n[Stream] {promptMessage.Trim()}: ";

        var options = new PromptSelectionOptions
        {
            MessageForAdding = prompt,
        };

        PromptSelectionResult result = ed.GetSelection(options);
        if (result.Status == PromptStatus.Cancel)
            return HostSelectionResult.Cancel;
        if (result.Status != PromptStatus.OK || result.Value == null)
            return HostSelectionResult.Empty;

        ObjectId[] ids = result.Value.GetObjectIds();
        if (ids.Length == 0)
            return HostSelectionResult.Empty;

        IReadOnlyList<HostObjectPickResult> items = DescribeObjectIds(ids);
        return items.Count == 0
            ? HostSelectionResult.Empty
            : new HostSelectionResult(true, false, items);
    }

    public HostSelectionResult PickPoint(string promptMessage)
    {
        Editor ed = _doc.Editor;
        string prompt = string.IsNullOrWhiteSpace(promptMessage)
            ? "\n[Stream] Pick a point: "
            : $"\n[Stream] {promptMessage.Trim()}: ";

        var options = new PromptPointOptions(prompt)
        {
            AllowNone = false,
        };

        PromptPointResult result = ed.GetPoint(options);
        if (result.Status == PromptStatus.Cancel)
            return HostSelectionResult.Cancel;
        if (result.Status != PromptStatus.OK)
            return HostSelectionResult.Empty;

        double x = result.Value.X;
        double y = result.Value.Y;
        double z = result.Value.Z;
        return new HostSelectionResult(
            Succeeded: true,
            Cancelled: false,
            Objects: [],
            PointString: DynamoSelectionFormat.FormatPointForDynamo(x, y, z),
            PointDisplay: DynamoSelectionFormat.FormatPointDisplay(x, y, z));
    }

    public IReadOnlyList<HostObjectPickResult> ValidateHandles(IReadOnlyList<string> handles)
    {
        if (handles == null || handles.Count == 0)
            return [];

        Database db = _doc.Database;
        var results = new List<HostObjectPickResult>(handles.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            foreach (string raw in handles)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                if (!long.TryParse(raw.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long handleVal))
                    continue;

                if (!db.TryGetObjectId(new Handle(handleVal), out ObjectId id) || id.IsNull || id.IsErased)
                    continue;

                if (tr.GetObject(id, OpenMode.ForRead, openErased: false) is DBObject obj)
                {
                    string handle = obj.Handle.ToString();
                    if (seen.Add(handle))
                    {
                        string? rawType = obj.GetRXClass()?.DxfName;
                        if (string.IsNullOrWhiteSpace(rawType))
                            rawType = obj.GetType().Name;
                        results.Add(new HostObjectPickResult(handle, DynamoSelectionFormat.CleanEntityTypeName(rawType)));
                    }
                }
            }

            tr.Commit();
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, "Failed to validate existing entity handles against active drawing.", ex);
        }

        return results;
    }

    public IReadOnlyList<string>? QueryLiveChoices(string concreteType)
    {
        string shortName = ExtractShortClassName(concreteType);
        if (string.IsNullOrEmpty(shortName))
            return null;

        try
        {
            IReadOnlyList<string>? items = shortName.StartsWith("List", StringComparison.Ordinal)
                ? shortName switch
                {
                    "ListLayerName" => ReadSymbolTableNames(_doc.Database.LayerTableId),
                    "ListBlockName" => ReadBlockNames(_doc.Database.BlockTableId),
                    "ListLayoutName" => ReadDictionaryKeys(_doc.Database.LayoutDictionaryId),
                    "ListLinetype" => ReadSymbolTableNames(_doc.Database.LinetypeTableId),
                    "ListTextStyle" => ReadSymbolTableNames(_doc.Database.TextStyleTableId),
                    "ListTableStyle" => ReadDictionaryKeys(_doc.Database.TableStyleDictionaryId),
                    "ListMultileaderStyle" => ReadDictionaryKeys(_doc.Database.MLeaderStyleDictionaryId),
                    "ListNamedPageSetup" => ReadDictionaryKeys(_doc.Database.PlotSettingsDictionaryId),
                    "ListRenderMaterial" => ReadDictionaryKeys(_doc.Database.MaterialDictionaryId),
                    "ListAnnotationScale" => ReadAnnotationScales(_doc.Database),
                    "ListPropertySetDefinition" => ReadNamedSubDictionaryKeys(_doc.Database, "AEC_PROPERTY_SET_DEFS"),
                    "ListListDefinitionName" => ReadNamedSubDictionaryKeys(_doc.Database, "AEC_LIST_DEFINITIONS"),

                    "ListAlignmentName" => QueryCivilObjectIdMethodNames("GetAlignmentIds"),
                    "ListTinSurfaceName" => QueryCivilObjectIdMethodNames("GetSurfaceIds", typeFilterContains: "TinSurface"),
                    "ListCorridorName" => QueryCivilCollectionPropertyNames("CorridorCollection"),
                    "ListAssemblyName" => QueryCivilCollectionPropertyNames("AssemblyCollection"),
                    "ListPipeNetworkName" => QueryCivilObjectIdMethodNames("GetPipeNetworkIds"),
                    "ListPressureNetworkName" => QueryCivilPressureNetworkNames(),
                    "ListCogoPointGroupName" => QueryCivilCollectionPropertyNames("PointGroups"),
                    "ListSiteName" => QueryCivilObjectIdMethodNames("GetSiteIds"),
                    "ListFeatureLineName" => QueryCivilFeatureLineNames(),
                    "ListCatchmentGroupName" => QueryCivilObjectIdMethodNames("GetCatchmentGroupIds"),

                    _ => null,
                }
                : null;

            if (items != null && items.Count > 0)
            {
                return items
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            // Fallback for DSDropDownBase nodes without serialized ItemList (e.g. AcObjectTypes, Enum*, Drainage).
            // Preserve exact Dynamo order so SelectedIndex matches.
            IReadOnlyList<string>? reflected = DynamoDropdownResolver.TryQueryItems(
                concreteType,
                GetCivil3DDynamoProbeDirectories());
            return reflected is { Count: > 0 } ? reflected : null;
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, $"Could not refresh live choices for '{shortName}'; falling back to .dyn list.", ex);
            return null;
        }
    }

    private static IReadOnlyList<string> GetCivil3DDynamoProbeDirectories()
    {
        var candidates = new List<string>();

        try
        {
            Assembly? acDynamo = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "AcDynamo", StringComparison.OrdinalIgnoreCase));
            string? acDynDir = acDynamo != null && !string.IsNullOrEmpty(acDynamo.Location)
                ? Path.GetDirectoryName(acDynamo.Location)
                : null;
            if (!string.IsNullOrEmpty(acDynDir))
            {
                candidates.Add(Path.Combine(acDynDir, "nodes"));
                candidates.Add(Path.Combine(acDynDir, "Core", "nodes"));
                candidates.Add(Path.Combine(acDynDir, "Core"));
                candidates.Add(acDynDir);
            }
        }
        catch { }

        try
        {
            string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
            if (!string.IsNullOrEmpty(exeDir))
            {
                string dynRoot = Path.Combine(exeDir, "C3D", "Dynamo");
                candidates.Add(Path.Combine(dynRoot, "nodes"));
                candidates.Add(Path.Combine(dynRoot, "Core", "nodes"));
                candidates.Add(Path.Combine(dynRoot, "Core"));
                candidates.Add(dynRoot);
            }
        }
        catch { }

        return candidates.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private IReadOnlyList<HostObjectPickResult> DescribeObjectIds(IReadOnlyList<ObjectId> ids)
    {
        var results = new List<HostObjectPickResult>(ids.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
            foreach (ObjectId id in ids)
            {
                if (id.IsNull || id.IsErased)
                    continue;

                if (tr.GetObject(id, OpenMode.ForRead, openErased: false) is DBObject obj)
                {
                    string handle = obj.Handle.ToString();
                    if (seen.Add(handle))
                    {
                        string? rawType = obj.GetRXClass()?.DxfName;
                        if (string.IsNullOrWhiteSpace(rawType))
                            rawType = obj.GetType().Name;
                        results.Add(new HostObjectPickResult(handle, DynamoSelectionFormat.CleanEntityTypeName(rawType)));
                    }
                }
            }

            tr.Commit();
        }
        catch (Exception ex)
        {
            StreamLog.Warn(LogModule, "Failed to inspect picked AutoCAD objects.", ex);
        }

        return results;
    }

    private IReadOnlyList<string> ReadSymbolTableNames(ObjectId tableId)
    {
        var names = new List<string>();
        using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
        if (tr.GetObject(tableId, OpenMode.ForRead) is SymbolTable table)
        {
            foreach (ObjectId id in table)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is SymbolTableRecord rec && !string.IsNullOrWhiteSpace(rec.Name))
                    names.Add(rec.Name);
            }
        }

        tr.Commit();
        return names;
    }

    private IReadOnlyList<string> ReadBlockNames(ObjectId blockTableId)
    {
        var names = new List<string>();
        using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
        if (tr.GetObject(blockTableId, OpenMode.ForRead) is BlockTable table)
        {
            foreach (ObjectId id in table)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is BlockTableRecord btr &&
                    !btr.IsLayout &&
                    !btr.IsAnonymous &&
                    !string.IsNullOrWhiteSpace(btr.Name) &&
                    !btr.Name.StartsWith('*'))
                {
                    names.Add(btr.Name);
                }
            }
        }

        tr.Commit();
        return names;
    }

    private IReadOnlyList<string> ReadDictionaryKeys(ObjectId dictId)
    {
        var names = new List<string>();
        if (dictId.IsNull)
            return names;

        using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
        if (tr.GetObject(dictId, OpenMode.ForRead) is DBDictionary dict)
        {
            foreach (DBDictionaryEntry entry in dict)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key))
                    names.Add(entry.Key);
            }
        }

        tr.Commit();
        return names;
    }

    private IReadOnlyList<string> ReadNamedSubDictionaryKeys(Database db, string subDictName)
    {
        using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        if (tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead) is DBDictionary nod &&
            nod.Contains(subDictName))
        {
            ObjectId subId = nod.GetAt(subDictName);
            if (tr.GetObject(subId, OpenMode.ForRead) is DBDictionary subDict)
            {
                var names = new List<string>();
                foreach (DBDictionaryEntry entry in subDict)
                {
                    if (!string.IsNullOrWhiteSpace(entry.Key))
                        names.Add(entry.Key);
                }

                tr.Commit();
                return names;
            }
        }

        tr.Commit();
        return [];
    }

    private static IReadOnlyList<string> ReadAnnotationScales(Database db)
    {
        ObjectContextManager? mgr = db.ObjectContextManager;
        ObjectContextCollection? col = mgr?.GetContextCollection("ACDB_ANNOTATIONSCALES");
        if (col == null)
            return [];

        var names = new List<string>();
        foreach (ObjectContext ctx in col)
        {
            if (!string.IsNullOrWhiteSpace(ctx.Name))
                names.Add(ctx.Name);
        }

        return names;
    }

    private IReadOnlyList<string>? QueryCivilObjectIdMethodNames(string methodName, string? typeFilterContains = null)
    {
        object? civilDoc = GetCivilActiveDocument();
        if (civilDoc == null)
            return null;

        MethodInfo? method = civilDoc.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        if (method == null)
            return null;

        if (method.Invoke(civilDoc, null) is not ObjectIdCollection ids)
            return null;

        return ReadObjectNames(ids, typeFilterContains);
    }

    private IReadOnlyList<string>? QueryCivilCollectionPropertyNames(string propertyName)
    {
        object? civilDoc = GetCivilActiveDocument();
        if (civilDoc == null)
            return null;

        PropertyInfo? prop = civilDoc.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (prop?.GetValue(civilDoc) is not IEnumerable collection)
            return null;

        var names = new List<string>();
        using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
        foreach (object? item in collection)
        {
            if (item is ObjectId id)
            {
                if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is DBObject obj)
                {
                    string? name = ReadNameProperty(obj);
                    if (!string.IsNullOrWhiteSpace(name))
                        names.Add(name);
                }
            }
            else if (item != null)
            {
                string? name = ReadNameProperty(item);
                if (!string.IsNullOrWhiteSpace(name))
                    names.Add(name);
            }
        }

        tr.Commit();
        return names;
    }

    private IReadOnlyList<string>? QueryCivilPressureNetworkNames()
    {
        object? civilDoc = GetCivilActiveDocument();
        if (civilDoc == null)
            return null;

        MethodInfo? instanceMethod = civilDoc.GetType().GetMethod("GetPressurePipeNetworkIds", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        if (instanceMethod?.Invoke(civilDoc, null) is ObjectIdCollection directIds)
            return ReadObjectNames(directIds);

        Type? extType = FindLoadedType("Autodesk.Civil.ApplicationServices.CivilDocumentPressurePipesExtension");
        MethodInfo? extMethod = extType?.GetMethod("GetPressurePipeNetworkIds", BindingFlags.Public | BindingFlags.Static, [civilDoc.GetType()]);
        if (extMethod?.Invoke(null, [civilDoc]) is ObjectIdCollection extIds)
            return ReadObjectNames(extIds);

        return null;
    }

    private IReadOnlyList<string>? QueryCivilFeatureLineNames()
    {
        object? civilDoc = GetCivilActiveDocument();
        if (civilDoc == null)
            return null;

        MethodInfo? getSites = civilDoc.GetType().GetMethod("GetSiteIds", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        if (getSites?.Invoke(civilDoc, null) is not ObjectIdCollection siteIds)
            return null;

        var names = new List<string>();
        using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
        foreach (ObjectId siteId in siteIds)
        {
            if (siteId.IsNull || siteId.IsErased)
                continue;

            DBObject site = tr.GetObject(siteId, OpenMode.ForRead);
            MethodInfo? getFeatureLines = site.GetType().GetMethod("GetFeatureLineIds", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
            if (getFeatureLines?.Invoke(site, null) is not ObjectIdCollection flIds)
                continue;

            foreach (ObjectId flId in flIds)
            {
                if (flId.IsNull || flId.IsErased)
                    continue;

                DBObject fl = tr.GetObject(flId, OpenMode.ForRead);
                string? name = ReadNameProperty(fl);
                if (!string.IsNullOrWhiteSpace(name))
                    names.Add(name);
            }
        }

        tr.Commit();
        return names;
    }

    private IReadOnlyList<string> ReadObjectNames(ObjectIdCollection ids, string? typeFilterContains = null)
    {
        var names = new List<string>();
        using Transaction tr = _doc.Database.TransactionManager.StartOpenCloseTransaction();
        foreach (ObjectId id in ids)
        {
            if (id.IsNull || id.IsErased)
                continue;

            DBObject obj = tr.GetObject(id, OpenMode.ForRead);
            if (!string.IsNullOrEmpty(typeFilterContains) &&
                !obj.GetType().Name.Contains(typeFilterContains, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? name = ReadNameProperty(obj);
            if (!string.IsNullOrWhiteSpace(name))
                names.Add(name);
        }

        tr.Commit();
        return names;
    }

    private static string? ReadNameProperty(object obj)
    {
        PropertyInfo? prop = obj.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.Instance);
        return prop?.GetValue(obj) as string;
    }

    private static object? GetCivilActiveDocument()
    {
        Type? civilAppType = FindLoadedType("Autodesk.Civil.ApplicationServices.CivilApplication");
        PropertyInfo? activeDocProp = civilAppType?.GetProperty("ActiveDocument", BindingFlags.Public | BindingFlags.Static);
        return activeDocProp?.GetValue(null);
    }

    private static Type? FindLoadedType(string fullName)
    {
        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? type = asm.GetType(fullName, throwOnError: false, ignoreCase: false);
            if (type != null)
                return type;
        }

        return null;
    }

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
