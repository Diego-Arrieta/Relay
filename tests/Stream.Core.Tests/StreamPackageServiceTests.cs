using Stream.Core.Models;
using Stream.Core.Storage;
using Xunit;

namespace Stream.Core.Tests;

public sealed class StreamPackageServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"stream-pkg-{Guid.NewGuid():N}");

    [Fact]
    public void ExportAndImport_EmbedsScriptsAndIcons_AndAppliesReadOnly()
    {
        Directory.CreateDirectory(_tempDir);
        string srcScript = Path.Combine(_tempDir, "Hello.dyn");
        File.WriteAllText(srcScript, "{\"Name\":\"Hello\",\"Inputs\":[],\"Nodes\":[]}");
        string srcIcon = Path.Combine(_tempDir, "custom.png");
        File.WriteAllBytes(srcIcon, [137, 80, 78, 71, 13, 10, 26, 10]);

        var profile = new StreamProfile
        {
            Name = "Office Standard",
            Panels =
            [
                new StreamPanel
                {
                    Title = "QA",
                    Buttons =
                    [
                        new StreamButton
                        {
                            Title = "Hello",
                            ScriptType = ScriptKind.Dynamo,
                            ScriptPath = srcScript,
                            IconMode = StreamIconMode.CustomFile,
                            CustomIconPath = srcIcon,
                        },
                    ],
                },
            ],
        };

        string pkgPath = Path.Combine(_tempDir, "standard.stream");
        StreamPackageService.ExportProfile(profile, pkgPath, new StreamExportOptions(IncludeScripts: true, MarkReadOnly: true));
        Assert.True(File.Exists(pkgPath));

        var destPaths = new StreamPaths(Path.Combine(_tempDir, "installed"));
        StreamProfile imported = StreamPackageService.ImportProfile(pkgPath, destPaths, makeNewIds: true);

        Assert.Equal("Office Standard", imported.Name);
        Assert.True(imported.IsReadOnly);
        Assert.NotEqual(profile.Id, imported.Id);

        StreamButton btn = imported.Panels[0].Buttons[0];
        Assert.True(File.Exists(btn.ScriptPath));
        Assert.StartsWith(destPaths.PackagesDirectory, btn.ScriptPath, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(btn.CustomIconPath);
        Assert.True(File.Exists(btn.CustomIconPath));
        Assert.StartsWith(destPaths.IconsDirectory, btn.CustomIconPath!, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
