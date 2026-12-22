using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class ExportSwapRaceTests
{
    [Fact]
    public void ContentWrittenThereInTheLastInstant_KeepsItsName()
    {
        var dir = Path.Combine(Path.GetTempPath(), "deskpal-swap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var picked = Path.Combine(dir, "a.json");
            var numbered = Path.Combine(dir, "a (2).json");
            File.WriteAllBytes(picked, []);
            Assert.Equal(numbered, SettingsTransfer.WriteExportFile(picked, "{}", () => File.WriteAllText(picked, "theirs")));
            Assert.Equal("theirs", File.ReadAllText(picked));
            Assert.Equal("{}", File.ReadAllText(numbered));
            Assert.Equal(2, Directory.GetFiles(dir).Length);
        }
        finally { Directory.Delete(dir, true); }
    }
}
