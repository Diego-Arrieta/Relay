namespace Stream.Core.Execution;

public static class ScriptCommandBuilder
{
    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        string expanded = Environment.ExpandEnvironmentVariables(path.Trim());
        return expanded.Replace('\\', '/');
    }

    public static string BuildDynamoRunCommand(string dynPath, int restoreFiledia = 1)
    {
        string normalized = NormalizePath(dynPath);
        int fd = restoreFiledia == 0 ? 0 : 1;
        return $"_.FILEDIA 0 _.AECCRUNDYNAMOSCRIPT \"{normalized}\" _.FILEDIA {fd} \n";
    }

    public static string BuildDynamoPlayerCommand() => "_.AECCLAUNCHDYNAMOPLAYER ";

    public static string BuildDynamoEditorCommand() => "_.AECCLAUNCHDYNAMO ";

    public static string BuildAutoLispCommand(string lispPath, string? entryCommand = null)
    {
        string normalized = NormalizePath(lispPath).Replace("\"", "\\\"");
        string loadExpr = $"(load \"{normalized}\") ";
        if (string.IsNullOrWhiteSpace(entryCommand))
            return loadExpr;

        return loadExpr + entryCommand.Trim() + " ";
    }

    public static string BuildAutoCadScriptCommand(string scrPath, int restoreFiledia = 1)
    {
        string normalized = NormalizePath(scrPath);
        int fd = restoreFiledia == 0 ? 0 : 1;
        return $"_.FILEDIA 0 _.SCRIPT \"{normalized}\" _.FILEDIA {fd} \n";
    }

    public static string BuildNetLoadCommand(
        string dllPath,
        string? entryCommand = null,
        int restoreFiledia = 1,
        bool alreadyLoaded = false)
    {
        if (alreadyLoaded && !string.IsNullOrWhiteSpace(entryCommand))
            return BuildRawCommand(entryCommand);

        string normalized = NormalizePath(dllPath);
        int fd = restoreFiledia == 0 ? 0 : 1;
        string netload = $"_.FILEDIA 0 _.NETLOAD \"{normalized}\" _.FILEDIA {fd} ";
        if (string.IsNullOrWhiteSpace(entryCommand))
            return netload + "\n";

        return netload + entryCommand.Trim() + " \n";
    }

    public static string BuildRawCommand(string commandText)
    {
        if (string.IsNullOrWhiteSpace(commandText))
            return string.Empty;

        string trimmed = commandText.Trim();
        return trimmed.EndsWith('\n') || trimmed.EndsWith(' ')
            ? trimmed
            : trimmed + " ";
    }
}
