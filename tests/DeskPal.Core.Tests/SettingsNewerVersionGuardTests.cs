using System.Text.Json;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Settings never go backwards: a settings.json written by a newer Desk Pal is left exactly as it is.
public sealed class SettingsNewerVersionGuardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-guard-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsNewerVersionGuardTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        // Only the folder this test created.
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly TimeProvider Time = new FixedTime(new DateTimeOffset(2026, 12, 21, 9, 30, 15, TimeSpan.Zero));

    // A file from a future version: a higher SettingsVersion, a field this build does not know and an enum value it cannot parse.
    private const string NewerJson = """
        {
          "SettingsVersion": 99,
          "MovementEnabled": true,
          "StretchMinutes": 45,
          "FutureFeature": { "Enabled": true, "Level": 3 },
          "Water": "SomeFutureMode",
          "Language": "de-DE"
        }
        """;

    private byte[] WriteNewer()
    {
        File.WriteAllText(SettingsPath, NewerJson);
        return File.ReadAllBytes(SettingsPath);
    }

    // The app's whole settings cycle: load, migrate and save at start, the language revert save, then the hub's commits.
    private static void FullCycle(SettingsFile file)
    {
        var settings = file.Load();
        if (settings.Migrate()) file.Save(settings);
        LanguageRevert.Revert(settings);
        file.Save(settings);
        settings.StretchMinutes = 60;
        settings.Appearance.Theme = ThemeChoice.Dark;
        for (var i = 0; i < 3; i++) file.Save(settings);
    }

    [Fact]
    public void NewerFile_IsByteForByteUnchanged_AfterAFullSettingsCycle()
    {
        var before = WriteNewer();
        var file = new SettingsFile(SettingsPath, Time);
        FullCycle(file);
        Assert.Equal(before, File.ReadAllBytes(SettingsPath));
        Assert.True(file.IsNewerVersion);
        Assert.Equal(99, file.FileVersion);
        // Nothing else can write it this run either: the store refuses the path.
        Assert.True(JsonFileStore.IsWriteProtected(SettingsPath));
        Assert.Throws<IOException>(() => JsonFileStore.Save(SettingsPath, new DeskPalSettings()));
        Assert.Equal(before, File.ReadAllBytes(SettingsPath));
        Assert.False(File.Exists(SettingsPath + ".bak"));
    }

    [Fact]
    public void NewerFile_RunsOnDefaults_AndSaveSaysItKeptTheFile()
    {
        WriteNewer();
        var file = new SettingsFile(SettingsPath, Time);
        var settings = file.Load();
        Assert.Equal(new DeskPalSettings().StretchMinutes, settings.StretchMinutes);
        Assert.Equal("", settings.Language);
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(settings));
    }

    // The batch 2 path (store load, migrate, store save) on the same file: it rewrites it and drops what it does not know.
    // This is the data loss the guard prevents; the guarded cycle above keeps every byte.
    [Fact]
    public void TheOldLoadMigrateSave_RewritesTheNewerFile_AndDropsItsUnknownFields()
    {
        File.WriteAllText(SettingsPath, NewerJson.Replace("\"SomeFutureMode\"", "\"Hourly\""));
        var before = File.ReadAllBytes(SettingsPath);
        var old = JsonFileStore.Load<DeskPalSettings>(SettingsPath, Time);
        old.Migrate();
        JsonFileStore.Save(SettingsPath, old);
        var after = File.ReadAllText(SettingsPath);
        Assert.NotEqual(before, File.ReadAllBytes(SettingsPath));
        Assert.DoesNotContain("FutureFeature", after, StringComparison.Ordinal);
    }

    [Fact]
    public void NewerFile_IsCopiedOnce_ToAUniqueName_NeverOverwritingAnExistingCopy()
    {
        var before = WriteNewer();
        var taken = Path.Combine(_dir, "settings.v99-20261221-093015.json");
        File.WriteAllText(taken, "an earlier copy");
        var file = new SettingsFile(SettingsPath, Time);
        FullCycle(file);
        Assert.Equal("an earlier copy", File.ReadAllText(taken));
        Assert.Equal(Path.Combine(_dir, "settings.v99-20261221-093015 (2).json"), file.BackupPath);
        Assert.Equal(before, File.ReadAllBytes(file.BackupPath!));
        // One copy per run, however many saves were refused.
        Assert.Equal(2, Directory.GetFiles(_dir, "settings.v99-*").Length);
    }

    [Fact]
    public void StartingAgain_WithTheSameNewerFile_KeepsTheOneCopy()
    {
        var before = WriteNewer();
        var first = new SettingsFile(SettingsPath, Time);
        FullCycle(first);
        var later = new SettingsFile(SettingsPath, new FixedTime(new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero)));
        FullCycle(later);
        Assert.Equal(first.BackupPath, later.BackupPath);
        Assert.Single(Directory.GetFiles(_dir, "settings.v99-*"));
        Assert.Equal(before, File.ReadAllBytes(SettingsPath));
    }

    [Fact]
    public void BackupNames_CountUp_FromTwo()
    {
        // Three different newer files at the same second (another copy of Desk Pal kept changing it).
        File.WriteAllText(SettingsPath, NewerJson);
        var first = SettingsFile.BackupCopy(SettingsPath, 99, Time);
        File.WriteAllText(SettingsPath, NewerJson + " ");
        var second = SettingsFile.BackupCopy(SettingsPath, 99, Time);
        File.WriteAllText(SettingsPath, NewerJson + "  ");
        var third = SettingsFile.BackupCopy(SettingsPath, 99, Time);
        Assert.EndsWith("settings.v99-20261221-093015.json", first, StringComparison.Ordinal);
        Assert.EndsWith("settings.v99-20261221-093015 (2).json", second, StringComparison.Ordinal);
        Assert.EndsWith("settings.v99-20261221-093015 (3).json", third, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewerFile_ThatAppearsWhileTheAppRuns_IsNotOverwritten()
    {
        var file = new SettingsFile(SettingsPath, Time);
        var settings = file.Load();
        Assert.Equal(SettingsSaveResult.Saved, file.Save(settings));
        Assert.False(file.IsNewerVersion);
        var raised = 0;
        file.StatusChanged += () => raised++;

        // A newer Desk Pal writes the file while this one runs.
        var newer = WriteNewer();
        settings.StretchMinutes = 60;
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(settings));
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(settings));
        Assert.Equal(newer, File.ReadAllBytes(SettingsPath));
        Assert.Equal(1, raised);
        Assert.NotNull(file.BackupPath);
    }

    [Fact]
    public void ANewerFile_ThatAppearsBetweenTheCheckAndTheWrite_StaysIntactAsTheBak_AndTheStatusNamesIt()
    {
        var file = new SettingsFile(SettingsPath, Time);
        var settings = file.Load();
        Assert.Equal(SettingsSaveResult.Saved, file.Save(settings));
        Assert.False(file.IsNewerVersion);
        var raised = 0;
        file.StatusChanged += () => raised++;

        // The version check has passed; in the instant before the write, a newer Desk Pal writes the file.
        byte[] newer = [];
        file.AfterCheckBeforeWrite = () => { newer = WriteNewer(); file.AfterCheckBeforeWrite = null; };
        settings.StretchMinutes = 60;
        Assert.Equal(SettingsSaveResult.SavedOverNewerFile, file.Save(settings));

        // The newer bytes are in settings.json.bak, byte for byte.
        var bak = SettingsPath + ".bak";
        Assert.True(File.Exists(bak));
        Assert.Equal(newer, File.ReadAllBytes(bak));
        Assert.Equal(1, raised);
        Assert.True(file.IsNewerVersion);
        Assert.True(file.RaceKept);

        // The status line names the version and the copy no later save replaces; Copy details holds its full path.
        var copy = Assert.Single(Directory.GetFiles(_dir, "settings.json.v99-*.json"));
        Assert.Equal(newer, File.ReadAllBytes(copy));
        var line = file.StatusLine();
        Assert.NotNull(line);
        Assert.Equal("Settings_Newer_StatusRaced", line!.Value.Key);
        Assert.Equal([99, Path.GetFileName(copy)], line.Value.Args);
        var details = file.Details();
        Assert.NotNull(details);
        Assert.Contains(Path.GetFullPath(copy), details!.Value.Args.Select(a => a.ToString()));

        // Later saves cannot turn our own file into the .bak and lose the newer bytes.
        settings.StretchMinutes = 90;
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(settings));
        Assert.Equal(newer, File.ReadAllBytes(bak));
        Assert.Equal(1, raised);

        // After two restarts with several saves each the .bak has moved on, and the newer bytes are still there.
        for (var restart = 0; restart < 2; restart++)
        {
            var next = new SettingsFile(SettingsPath, Time);
            var again = next.Load();
            for (var i = 0; i < 4; i++) Assert.Equal(SettingsSaveResult.Saved, next.Save(again));
            Assert.Equal(newer, File.ReadAllBytes(copy));
            Assert.Single(Directory.GetFiles(_dir, "settings.json.v99-*.json"));
        }
    }

    // A .bak kept by a build that made no copy yet is copied before the first save that would replace it.
    [Fact]
    public void ANewerBak_FromAnEarlierRun_IsCopiedBeforeItIsReplaced()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 4, "StretchMinutes": 45 }""");
        File.WriteAllText(SettingsPath + ".bak", NewerJson);
        var newer = File.ReadAllBytes(SettingsPath + ".bak");
        var file = new SettingsFile(SettingsPath, Time);
        var settings = file.Load();
        Assert.Equal(45, settings.StretchMinutes);
        for (var i = 0; i < 4; i++) Assert.Equal(SettingsSaveResult.Saved, file.Save(settings));
        Assert.Equal(newer, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_dir, "settings.json.v99-*.json"))));
    }

    [Fact]
    public void AnOrdinarySave_DoesNotReportARace()
    {
        var file = new SettingsFile(SettingsPath, Time);
        var settings = file.Load();
        for (var i = 0; i < 3; i++) Assert.Equal(SettingsSaveResult.Saved, file.Save(settings));
        Assert.False(file.RaceKept);
        Assert.Null(file.StatusLine());
    }

    [Fact]
    public void TheRaceStatus_HasItsOwnTextInEveryLanguage_WithBothPlaceholders()
    {
        var root = TestRepo.App("Strings");
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var text = File.ReadAllText(Path.Combine(dir, "Resources.resw"));
            var m = System.Text.RegularExpressions.Regex.Match(text, "<data name=\"Settings_Newer_StatusRaced\"[^>]*>\\s*<value>(.*?)</value>", System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.True(m.Success, Path.GetFileName(dir));
            Assert.Contains("{0}", m.Groups[1].Value);
            Assert.Contains("{1}", m.Groups[1].Value);
        }
    }

    [Fact]
    public void StatusLine_IsNullWhenNormal_AndNamesTheVersionAndTheCopyWhenNewer()
    {
        var normal = new SettingsFile(SettingsPath, Time);
        normal.Load();
        Assert.Null(normal.StatusLine());
        Assert.Null(normal.Details());

        WriteNewer();
        var file = new SettingsFile(SettingsPath, Time);
        file.Load();
        var line = file.StatusLine()!.Value;
        Assert.Equal("Settings_Newer_Status", line.Key);
        Assert.Equal(99, line.Args[0]);
        Assert.Equal("settings.v99-20261221-093015.json", line.Args[1]);
        var details = file.Details()!.Value;
        Assert.Equal("Settings_Newer_Details", details.Key);
        Assert.Equal(Path.GetFullPath(SettingsPath), details.Args[0]);
        Assert.Equal(99, details.Args[1]);
        Assert.Equal(DeskPalSettings.CurrentVersion, details.Args[2]);
        Assert.Equal(file.BackupPath, details.Args[3]);
    }

    [Fact]
    public void StatusLine_SaysSo_WhenNoCopyCouldBeMade()
    {
        WriteNewer();
        // Every name is taken, so no copy can be made; the line must not claim one.
        File.WriteAllText(Path.Combine(_dir, "settings.v99-20261221-093015.json"), "x");
        for (var i = 2; i <= 999; i++) File.WriteAllText(Path.Combine(_dir, $"settings.v99-20261221-093015 ({i}).json"), "x");
        var file = new SettingsFile(SettingsPath, Time);
        file.Load();
        Assert.Null(file.BackupPath);
        Assert.NotNull(file.BackupError);
        Assert.Equal("Settings_Newer_StatusNoCopy", file.StatusLine()!.Value.Key);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(DeskPalSettings.CurrentVersion)]
    public void OlderAndEqualVersions_LoadMigrateAndSave_AsBefore(int version)
    {
        File.WriteAllText(SettingsPath, $$"""{ "SettingsVersion": {{version}}, "StretchMinutes": 45, "Language": "" }""");
        var file = new SettingsFile(SettingsPath, Time);
        var settings = file.Load();
        Assert.False(file.IsNewerVersion);
        Assert.Equal(45, settings.StretchMinutes);
        settings.Migrate();
        Assert.Equal(SettingsSaveResult.Saved, file.Save(settings));
        using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        Assert.Equal(DeskPalSettings.CurrentVersion, doc.RootElement.GetProperty("SettingsVersion").GetInt32());
        Assert.Null(file.StatusLine());
        Assert.Empty(Directory.GetFiles(_dir, "settings.v*"));
    }

    [Fact]
    public void AFileWithoutAVersion_OrMissing_IsNotNewer()
    {
        Assert.Null(SettingsFile.ReadVersion(SettingsPath));
        File.WriteAllText(SettingsPath, """{ "StretchMinutes": 30 }""");
        Assert.Null(SettingsFile.ReadVersion(SettingsPath));
        Assert.False(new SettingsFile(SettingsPath, Time).CheckNewer());
        File.WriteAllText(SettingsPath, "not json");
        Assert.Null(SettingsFile.ReadVersion(SettingsPath));
    }

    // The app reads and writes settings.json only through SettingsFile.
    [Fact]
    public void TheApp_ReadsAndWritesSettingsOnlyThroughTheGuard()
    {
        var app = TestRepo.ReadApp("App.xaml.cs");
        Assert.DoesNotContain("JsonFileStore.Load<DeskPalSettings>(AppData.SettingsPath", app, StringComparison.Ordinal);
        Assert.DoesNotContain("JsonFileStore.Save(AppData.SettingsPath", app, StringComparison.Ordinal);
        Assert.Contains("new SettingsFile(AppData.SettingsPath", app, StringComparison.Ordinal);
        Assert.Contains("_settingsFile.CheckNewer() ? null", app, StringComparison.Ordinal);
        var hub = TestRepo.ReadApp("SettingsHub.cs");
        Assert.DoesNotContain("JsonFileStore.Save(", hub, StringComparison.Ordinal);
        Assert.Contains("File.Save(Settings)", hub, StringComparison.Ordinal);
        foreach (var path in TestRepo.AppSourceFiles())
            Assert.DoesNotContain("JsonFileStore.Save(AppData.SettingsPath", File.ReadAllText(path), StringComparison.Ordinal);
        // The shell shows the one status line, selectable, with Copy details.
        var shell = TestRepo.ReadApp("MainWindow.cs");
        Assert.Contains("File.StatusLine()", shell, StringComparison.Ordinal);
        Assert.Contains("Common_CopyDetails", shell, StringComparison.Ordinal);
        Assert.Contains("IsTextSelectionEnabled = true", shell, StringComparison.Ordinal);
    }
}
