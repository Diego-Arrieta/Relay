using Stream.Core.Diagnostics;
using Xunit;

namespace Stream.Core.Tests;

[Collection("StreamLog")]
public sealed class StreamLogTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-log-{Guid.NewGuid():N}");

    [Fact]
    public void LogAndOperationScope_WritesCorrelatedEntries()
    {
        StreamLog.ConfigureForTests(_tempDir, drawingContextProvider: () => @"C:\Drawings\Test.dwg");
        try
        {
            using (OperationScope scope = StreamLog.BeginOperation("Tests", "SampleOp"))
            {
                StreamLog.Error("Tests", "Boom", new InvalidOperationException("bad"), notifyEditor: false);
                scope.Complete("done");
            }

            IReadOnlyList<string> errors = StreamLog.GetRecentErrors(5);
            Assert.Single(errors);
            Assert.Contains("Boom", errors[0]);
            Assert.Contains("Test.dwg", errors[0]);
        }
        finally
        {
            StreamLog.ResetDefaults();
        }
    }

    public void Dispose()
    {
        StreamLog.ResetDefaults();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
