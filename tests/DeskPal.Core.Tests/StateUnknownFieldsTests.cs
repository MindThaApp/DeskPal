using System.Text.Json.Nodes;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// What this build does not know in state.json, and backups a newer Desk Pal made, survive a normal run.
public sealed class StateUnknownFieldsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-state-" + Guid.NewGuid().ToString("N"));

    public StateUnknownFieldsTests() => Directory.CreateDirectory(_dir);

    // Only the folder this test created.
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void AStateFileWithoutAVersion_Loads_AndEveryUnknownFieldIsStillThereAfterASave()
    {
        var path = Path.Combine(_dir, "state.json");
        File.WriteAllText(path, """
            {
              "StretchesCompleted": 12, "CarePoints": 340,
              "Streaks": { "History": [ { "Date": "2026-12-01", "Stretches": 3, "Mood": "good" } ], "Bests": [5, 4, 3, 2], "Shields": 2 },
              "Ui": { "FirstRunShown": true, "Zoom": 1.5 },
              "Plants": { "Fern": 3 }
            }
            """);
        var state = JsonFileStore.Load<DeskPalState>(path, TimeProvider.System);
        var scheduler = new NudgeScheduler(TimeProvider.System, new DeskPalSettings(), state);
        var snapshot = scheduler.Snapshot();
        snapshot.Ui = state.Ui;
        JsonFileStore.Save(path, snapshot);

        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal(340, (int)saved["CarePoints"]!);
        Assert.Equal(5, (int)saved["Streaks"]!["Bests"]![0]!);
        Assert.Equal(3, (int?)saved["Plants"]?["Fern"]);
        Assert.Equal(2, (int?)saved["Streaks"]!["Shields"]);
        Assert.Equal("good", (string?)saved["Streaks"]!["History"]![0]!["Mood"]);
        Assert.Equal(1.5, (double?)saved["Ui"]!["Zoom"]);
    }

    [Fact]
    public void PruneBackups_NeverDeletesABackupFromANewerDeskPal()
    {
        var settings = Path.Combine(_dir, "settings.json");
        File.WriteAllText(settings, "{}");
        var newer = Path.Combine(_dir, "settings.before-import-20250101-000000.json");
        File.WriteAllText(newer, """{ "Format": "deskpal-settings", "Version": 2, "Settings": {}, "Extra": 1 }""");
        var bytes = File.ReadAllBytes(newer);
        var t = new DateTime(2026, 1, 1, 12, 0, 0);
        for (var i = 1; i <= 7; i++) SettingsTransfer.WriteBackup(settings, new DeskPalSettings { StretchMinutes = 40 + i }, t.AddMinutes(i));

        SettingsTransfer.PruneBackups(settings);

        Assert.True(File.Exists(newer), "the newer backup was deleted");
        Assert.Equal(bytes, File.ReadAllBytes(newer));
        Assert.Equal(SettingsTransfer.MaxBackups + 1, Directory.GetFiles(_dir, "settings.before-import-*.json").Length);
    }
}
