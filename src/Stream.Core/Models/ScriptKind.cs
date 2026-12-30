namespace Stream.Core.Models;

public enum ScriptKind
{
    Dynamo,
    AutoLisp,
    AutoCadScript,
    DotNetDll,
    Command,
}

public enum StreamButtonSize
{
    Large,
    Standard,
}

public enum StreamIconMode
{
    BuiltIn,
    CustomFile,
}

public enum DynamoExecutionMode
{
    AutoDetectInputs,
    SilentRun,
    OpenInPlayer,
    OpenInDynamo,
}
