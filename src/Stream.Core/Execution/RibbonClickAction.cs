using System.Windows.Input;
using Stream.Core.Models;

namespace Stream.Core.Execution;

public enum RibbonClickAction
{
    Execute,
    OpenInDynamo,
    OpenScriptFile,
    OpenFolder,
}

/// <summary>
/// Pure helper mapping Ribbon button modifier keys and script types to actions,
/// plus Windows Explorer argument formatting.
/// </summary>
public static class RibbonClickResolver
{
    public static RibbonClickAction Resolve(ModifierKeys modifiers, ScriptKind scriptKind)
    {
        if ((modifiers & ModifierKeys.Control) != 0)
            return RibbonClickAction.OpenFolder;

        if ((modifiers & ModifierKeys.Shift) != 0)
        {
            return scriptKind switch
            {
                ScriptKind.Dynamo => RibbonClickAction.OpenInDynamo,
                ScriptKind.Command or ScriptKind.DotNetDll => RibbonClickAction.Execute,
                _ => RibbonClickAction.OpenScriptFile,
            };
        }

        return RibbonClickAction.Execute;
    }

    public static string? BuildExplorerArguments(
        string? rawPath,
        bool fileExists,
        bool directoryExists,
        out string? targetDirectory)
    {
        targetDirectory = null;
        if (string.IsNullOrWhiteSpace(rawPath))
            return null;

        string trimmed = rawPath.Trim();
        if (fileExists)
        {
            targetDirectory = Path.GetDirectoryName(trimmed);
            return $"/select,\"{trimmed}\"";
        }

        if (directoryExists)
        {
            targetDirectory = trimmed;
            return $"\"{trimmed}\"";
        }

        return null;
    }
}
