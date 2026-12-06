using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class RemovedSettingsTests
{
    [Fact]
    public void FileWithRemovedCameraFieldsStillLoadsAndKeepsTheRest()
    {
        var path = Path.Combine(Path.GetTempPath(), "deskpal-removed-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """
                { "SettingsVersion": 3, "StretchMinutes": 45, "StretchWithBloop": { "Enabled": true }, "Language": "de-DE" }
                """);
            var s = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);
            s.Migrate();
            Assert.Equal(45, s.StretchMinutes);
            Assert.Equal("de-DE", s.Language);
            Assert.True(File.Exists(path));
        }
        finally { try { File.Delete(path); } catch { } }
    }
}