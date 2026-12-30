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
            SupportedScriptKinds: [ScriptKind.Dynamo, ScriptKind.AutoLisp, ScriptKind.AutoCadScript, ScriptKind.Command],
            ScriptFileDialogFilter: "Dynamo Graphs (*.dyn)|*.dyn|Supported scripts (*.dyn;*.lsp;*.vlx;*.scr)|*.dyn;*.lsp;*.vlx;*.scr|AutoLISP (*.lsp;*.vlx)|*.lsp;*.vlx|AutoCAD Scripts (*.scr)|*.scr|All files (*.*)|*.*",
            DefaultFolderSyncExtensionsLabel: ".dyn, .lsp, .vlx, .scr",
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
            SupportedScriptKinds: [ScriptKind.Dynamo, ScriptKind.Command],
            ScriptFileDialogFilter: "Dynamo Graphs (*.dyn)|*.dyn|All files (*.*)|*.*",
            DefaultFolderSyncExtensionsLabel: ".dyn",
            SupportsLispAndScripts: false,
            DataSubdirectory: "Revit");
    }

    public string[] SupportedExtensions => SupportsLispAndScripts
        ? [".dyn", ".lsp", ".vlx", ".scr"]
        : [".dyn"];
}
