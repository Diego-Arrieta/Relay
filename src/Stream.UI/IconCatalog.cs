using System.Reflection;
using System.Windows.Media.Imaging;
using Stream.Core.Models;

namespace Stream.Core.Ui;

public sealed record BuiltInIconEntry(string Key, string DisplayName, string Category);

public static class IconCatalog
{
    public const string DefaultIconKey = "ICO_DYNAMO";

    public static IReadOnlyList<BuiltInIconEntry> ScriptIcons { get; } =
    [
        new("ICO_DYNAMO", "Dynamo Graph", "General"),
        new("ICO_PLAY", "Run / Play", "General"),
        new("ICO_BOLT", "Quick Action", "General"),
        new("ICO_BATCH", "Batch Run", "General"),
        new("ICO_LISP", "AutoLISP", "General"),
        new("ICO_SCRIPT", "Script / Console", "General"),
        new("ICO_DLL", ".NET DLL", "General"),
        new("ICO_STAR", "Favorite", "General"),
        new("ICO_ALIGNMENT", "Alignment", "Civil 3D"),
        new("ICO_PROFILE", "Profile", "Civil 3D"),
        new("ICO_CORRIDOR", "Corridor", "Civil 3D"),
        new("ICO_SURFACE", "Surface", "Civil 3D"),
        new("ICO_SECTION", "Section", "Civil 3D"),
        new("ICO_PIPE", "Pipe Network", "Civil 3D"),
        new("ICO_POINTS", "COGO Points", "Civil 3D"),
        new("ICO_GRADING", "Grading", "Civil 3D"),
        new("ICO_WALL", "Walls", "Revit"),
        new("ICO_VIEW", "Views", "Revit"),
        new("ICO_SHEET", "Sheets", "Revit"),
        new("ICO_FAMILY", "Families", "Revit"),
        new("ICO_PARAM", "Parameters", "Revit"),
        new("ICO_MEP", "MEP Systems", "Revit"),
        new("ICO_STRUCT", "Structural", "Revit"),
        new("ICO_ROOM", "Rooms", "Revit"),
        new("ICO_BLOCKS", "Blocks", "AutoCAD"),
        new("ICO_LAYERS", "Layers", "AutoCAD"),
        new("ICO_LAYOUT", "Layouts", "AutoCAD"),
        new("ICO_TABLE", "Table / Excel", "Data"),
        new("ICO_EXPORT", "Export", "Data"),
        new("ICO_IMPORT", "Import", "Data"),
        new("ICO_AUDIT", "Audit / Check", "Tools"),
        new("ICO_CLEAN", "Clean / Purge", "Tools"),
        new("ICO_GIS", "GIS / Map", "Tools"),
    ];

    public static BitmapImage? LoadBuiltInIcon(string iconKey, int size = 32)
    {
        if (string.IsNullOrWhiteSpace(iconKey))
            return null;

        int suffix = size <= 16 ? 16 : 32;
        string fileName = $"{iconKey}_{suffix}.png";

        Assembly assembly = typeof(IconCatalog).Assembly;
        string? resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(".Icons." + fileName, StringComparison.OrdinalIgnoreCase));

        if (resourceName == null)
            return null;

        try
        {
            using System.IO.Stream? stream = assembly.GetManifestResourceStream(resourceName);
            if (stream == null)
                return null;

            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = stream;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public static BitmapImage? LoadCustomIcon(string? filePath, int size = 32)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        try
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            using var ms = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = ms;
            image.DecodePixelWidth = size <= 16 ? 16 : 32;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public static BitmapImage? LoadButtonIcon(StreamButton button, int size = 32)
    {
        ArgumentNullException.ThrowIfNull(button);

        if (button.IconMode == StreamIconMode.CustomFile && !string.IsNullOrWhiteSpace(button.CustomIconPath))
        {
            BitmapImage? custom = LoadCustomIcon(button.CustomIconPath, size);
            if (custom != null)
                return custom;
        }

        return LoadBuiltInIcon(button.IconKey, size) ?? LoadBuiltInIcon(DefaultIconKey, size);
    }

    public static string ImportCustomIcon(string sourceFilePath, string iconsDirectory)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            throw new FileNotFoundException("Custom icon image not found.", sourceFilePath);

        Directory.CreateDirectory(iconsDirectory);
        string ext = Path.GetExtension(sourceFilePath);
        string baseName = Path.GetFileNameWithoutExtension(sourceFilePath);
        string safeBase = new(baseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        string targetPath = Path.Combine(iconsDirectory, $"{safeBase}{ext}");

        if (!string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(targetPath))
                targetPath = Path.Combine(iconsDirectory, $"{safeBase}_{Guid.NewGuid().ToString("N")[..6]}{ext}");

            File.Copy(sourceFilePath, targetPath, overwrite: true);
        }

        return targetPath;
    }
}
