using Stream.Core.Execution;
using Xunit;

namespace Stream.Core.Tests;

public sealed class ScriptCommandBuilderTests
{
    [Fact]
    public void BuildDynamoRunCommand_NormalizesSlashesAndWrapsFiledia()
    {
        string cmd = ScriptCommandBuilder.BuildDynamoRunCommand(@"C:\My Scripts\Test Graph.dyn", restoreFiledia: 1);
        Assert.Equal("_.FILEDIA 0 _.AECCRUNDYNAMOSCRIPT \"C:/My Scripts/Test Graph.dyn\" _.FILEDIA 1 \n", cmd);
    }

    [Fact]
    public void BuildAutoLispCommand_LoadsAndInvokesEntryCommand()
    {
        string cmd = ScriptCommandBuilder.BuildAutoLispCommand(@"C:\Lisp\My Tool.lsp", "MYTOOL");
        Assert.Equal("(load \"C:/Lisp/My Tool.lsp\") MYTOOL ", cmd);
    }

    [Fact]
    public void BuildAutoCadScriptCommand_RestoresOriginalFiledia()
    {
        string cmd = ScriptCommandBuilder.BuildAutoCadScriptCommand(@"C:\Scr\Run.scr", restoreFiledia: 0);
        Assert.Equal("_.FILEDIA 0 _.SCRIPT \"C:/Scr/Run.scr\" _.FILEDIA 0 \n", cmd);
    }

    [Fact]
    public void BuildRawCommand_AppendsTrailingSpace()
    {
        Assert.Equal("ZOOM E ", ScriptCommandBuilder.BuildRawCommand("  ZOOM E "));
    }
}
