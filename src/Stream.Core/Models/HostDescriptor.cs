namespace Stream.Core.Models;

public enum StreamHostKind
{
    Civil3D,
    Revit,
}

public sealed record HostDescriptor(
    StreamHostKind Kind,
    string HostName,
    string Subtitle,
    IReadOnlyList<ScriptKind> SupportedScriptKinds,
    string ScriptFileDialogFilter,
    string DefaultFolderSyncExtensionsLabel,
    bool SupportsLispAndScripts,
    string DataSubdirectory)
{
    public static HostDescriptor CreateCivil3D(string? version = null)
    {
        string subtitle = string.IsNullOrWhiteSpace(version)
            ? "Civil 3D Script Ribbon Launcher"
            : $"Civil 3D {version} Script Ribbon Launcher";

        return new HostDescriptor(
            Kind: StreamHostKind.Civil3D,
            HostName: "Civil 3D",
            Subtitle: subtitle,
            SupportedScriptKinds: [ScriptKind.Dynamo, ScriptKind.AutoLisp, ScriptKind.AutoCadScript, ScriptKind.DotNetDll, ScriptKind.Command],
            ScriptFileDialogFilter: "Dynamo Graphs (*.dyn)|*.dyn|Supported scripts (*.dyn;*.lsp;*.vlx;*.scr;*.dll)|*.dyn;*.lsp;*.vlx;*.scr;*.dll|AutoLISP (*.lsp;*.vlx)|*.lsp;*.vlx|AutoCAD Scripts (*.scr)|*.scr|.NET Assembly (*.dll)|*.dll|All files (*.*)|*.*",
            DefaultFolderSyncExtensionsLabel: ".dyn, .lsp, .vlx, .scr, .dll",
            SupportsLispAndScripts: true,
            DataSubdirectory: string.Empty);
    }

    public static HostDescriptor CreateRevit(string? version = null)
    {
        string subtitle = string.IsNullOrWhiteSpace(version)
            ? "Revit Script Ribbon Launcher"
            : $"Revit {version} Script Ribbon Launcher";

        return new HostDescriptor(
            Kind: StreamHostKind.Revit,
            HostName: "Revit",
            Subtitle: subtitle,
            SupportedScriptKinds: [ScriptKind.Dynamo, ScriptKind.DotNetDll, ScriptKind.Command],
            ScriptFileDialogFilter: "Dynamo Graphs (*.dyn)|*.dyn|Supported files (*.dyn;*.dll)|*.dyn;*.dll|.NET Assembly (*.dll)|*.dll|All files (*.*)|*.*",
            DefaultFolderSyncExtensionsLabel: ".dyn, .dll",
            SupportsLispAndScripts: false,
            DataSubdirectory: "Revit");
    }

    public string[] SupportedExtensions => SupportsLispAndScripts
        ? [".dyn", ".lsp", ".vlx", ".scr", ".dll"]
        : [".dyn", ".dll"];
}
