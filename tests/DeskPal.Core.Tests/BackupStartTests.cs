using DeskPal.Core;

namespace DeskPal.Core.Tests;

// A start from the .bak: every value is there, one line says so, and the .bak is replaced only by a file that can be read.
public sealed class BackupStartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-backup-start-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");
    private string StatePath => Path.Combine(_dir, "state.json");

    public BackupStartTests() => Directory.CreateDirectory(_dir);

    // Only the folder this test created.
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SettingsFile Settings() => new(SettingsPath, TimeProvider.System);
    private StateFile State() => new(StatePath, TimeProvider.System);

    [Fact]
    public void OnlyTheSettingsBackupIsThere_TwoSavesAndANewStart_KeepEveryValue()
    {
        var earlier = new DeskPalSettings { StretchMinutes = 75, WaterGoalMl = 2750, Language = "de-DE", CrashReports = CrashReportingMode.Always };
        JsonFileStore.Save(SettingsPath, earlier);
        File.Move(SettingsPath, SettingsPath + ".bak");
        var backup = File.ReadAllBytes(SettingsPath + ".bak");

        var file = Settings();
        var live = file.Load();
        Assert.Equal("Settings_Missing_Status_Backup", file.StatusLine()?.Key);
        Assert.Equal("Settings_CrashReports_Missing", file.CrashReportsLine(live)?.Key);
        Assert.Equal(SettingsSaveResult.Saved, file.Save(live));
        Assert.Equal(backup, File.ReadAllBytes(SettingsPath + ".bak")); // the first save leaves it as it is
        Assert.Equal(SettingsSaveResult.Saved, file.Save(live));

        var nextFile = Settings();
        var next = nextFile.Load();
        Assert.Null(nextFile.StatusLine());
        Assert.Equal((75, 2750, "de-DE"), (next.StretchMinutes, next.WaterGoalMl, next.Language));
        Assert.Equal(CrashReportingMode.Never, next.CrashReports); // until the user's own switch
        Assert.Equal("Settings_CrashReports_Missing", nextFile.CrashReportsLine(next)?.Key);
        earlier.CrashReports = next.CrashReports;
        earlier.CrashChoiceGap = next.CrashChoiceGap;
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(earlier), System.Text.Json.JsonSerializer.Serialize(next));
    }

    [Fact]
    public void OnlyTheStateBackupIsThere_TwoSavesAndANewStart_KeepEveryValue()
    {
        var earlier = new DeskPalState { CarePoints = 340, StretchesCompleted = 12, WaterMlToday = 500, Ui = new MainWindowUi { FirstRunShown = true } };
        JsonFileStore.Save(StatePath, earlier);
        File.Move(StatePath, StatePath + ".bak");
        var backup = File.ReadAllBytes(StatePath + ".bak");

        var file = State();
        var live = file.Load();
        Assert.Equal("State_Missing_Status_Backup", file.StatusLine()?.Key);
        Assert.Equal(SettingsSaveResult.Saved, file.Save(live));
        Assert.Equal(backup, File.ReadAllBytes(StatePath + ".bak"));
        Assert.Equal(SettingsSaveResult.Saved, file.Save(live));

        var nextFile = State();
        var next = nextFile.Load();
        Assert.Null(nextFile.StatusLine());
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(earlier), System.Text.Json.JsonSerializer.Serialize(next));
    }

    [Fact]
    public void DamagedSettings_WithABackup_SayThatItWasUsed_AndNameTheKeptFile()
    {
        File.WriteAllText(SettingsPath, "{ half a file");
        File.WriteAllText(SettingsPath + ".bak", """{ "SettingsVersion": 4, "StretchMinutes": 75 }""");
        var file = Settings();
        Assert.Equal(75, file.Load().StretchMinutes);
        var line = file.StatusLine()!.Value;
        Assert.Equal(("Settings_Damaged_Status_Backup", Path.GetFileName(file.DamagedKeptAs!)), (line.Key, (string)line.Args[0]));
    }

    [Theory]
    [InlineData("{ half a file")]
    [InlineData("")]
    [InlineData("null")]
    public void AFileDamagedAfterTheStart_IsKept_AndNeverBecomesTheBackup(string damaged)
    {
        var settings = Settings();
        var state = State();
        var liveSettings = settings.Load();
        var liveState = state.Load();
        for (var i = 0; i < 2; i++) { settings.Save(liveSettings); state.Save(liveState); }
        foreach (var (path, save) in new (string, Func<SettingsSaveResult>)[] { (SettingsPath, () => settings.Save(liveSettings)), (StatePath, () => state.Save(liveState)) })
        {
            var backup = File.ReadAllBytes(path + ".bak");
            File.WriteAllText(path, damaged);
            Assert.Equal(SettingsSaveResult.Saved, save());
            Assert.Equal(backup, File.ReadAllBytes(path + ".bak"));
            var kept = Assert.Single(Directory.GetFiles(_dir, Path.GetFileNameWithoutExtension(path) + ".corrupt-*"));
            Assert.Equal(damaged, File.ReadAllText(kept));
        }
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    // The line about the backup must not stop an import: only a newer file does.
    [Fact]
    public void AnImport_IsRefusedOnlyForANewerFile() =>
        Assert.Contains("if (_hub.File.IsNewerVersion && _hub.File.StatusLine() is { } newer)", TestRepo.ReadApp("SettingsPage.xaml.cs"), StringComparison.Ordinal);
}
