using System.Text.Json;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Streaks and care points never go backwards: state.json has the same guard as settings.json.
public sealed class StateNewerVersionGuardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-state-guard-" + Guid.NewGuid().ToString("N"));
    private string StatePath => Path.Combine(_dir, "state.json");

    public StateNewerVersionGuardTests() => Directory.CreateDirectory(_dir);

    // Only the folder this test created.
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string NewerJson = """{ "StateVersion": 99, "CarePoints": 340, "Ui": { "FirstRunShown": true }, "Plants": { "Fern": 3 } }""";

    private byte[] Write(string json)
    {
        File.WriteAllText(StatePath, json);
        return File.ReadAllBytes(StatePath);
    }

    private StateFile Open() => new(StatePath, TimeProvider.System);

    [Fact]
    public void ANewerFile_IsReadButNeverChanged_AndCopiedOnce()
    {
        var before = Write(NewerJson);
        for (var run = 0; run < 2; run++)
        {
            var file = Open();
            var state = file.Load();
            Assert.Equal(340, state.CarePoints);
            Assert.True(state.Ui.FirstRunShown);
            for (var i = 0; i < 3; i++) Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(new DeskPalState()));
            Assert.Equal(before, File.ReadAllBytes(StatePath));
            Assert.Equal(before, File.ReadAllBytes(file.BackupPath!));
        }
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
        Assert.Throws<IOException>(() => JsonFileStore.Save(StatePath, new DeskPalState()));
    }

    [Theory]
    [InlineData("""{ "StateVersion": 99, "Holds": "a new shape" }""")]
    [InlineData("""{ "StateVersion": 99999999999 }""")]
    [InlineData("""{ "StateVersion": 99, "Holds": null, "Streaks": null }""")]
    public void ANewerFileThisBuildCannotParse_StaysWhereItIs(string json)
    {
        var before = Write(json);
        var file = Open();
        var state = file.Load();
        _ = new NudgeScheduler(TimeProvider.System, new DeskPalSettings(), state).Snapshot();
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(new DeskPalState()));
        Assert.Equal(before, File.ReadAllBytes(StatePath));
        Assert.Empty(Directory.GetFiles(_dir, "*corrupt*"));
    }

    [Fact]
    public void ANewerFile_ThatAppearsWhileRunning_IsKept_AndRaisedOnce()
    {
        var file = Open();
        file.Load();
        Assert.Equal(SettingsSaveResult.Saved, file.Save(new DeskPalState { CarePoints = 1 }));
        Assert.Null(file.StatusLine());
        var raised = 0;
        file.StatusChanged += () => raised++;
        var before = Write(NewerJson);
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(new DeskPalState()));
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(new DeskPalState()));
        Assert.Equal(before, File.ReadAllBytes(StatePath));
        Assert.Equal(1, raised);
    }

    [Fact]
    public void ANewerFile_ThatAppearsBetweenCheckAndWrite_IsKeptAsTheBak()
    {
        var file = Open();
        file.Load();
        file.Save(new DeskPalState());
        byte[] newer = [];
        file.AfterCheckBeforeWrite = () => { newer = Write(NewerJson); file.AfterCheckBeforeWrite = null; };
        Assert.Equal(SettingsSaveResult.SavedOverNewerFile, file.Save(new DeskPalState()));
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(new DeskPalState()));
        Assert.Equal(newer, File.ReadAllBytes(StatePath + ".bak"));
        Assert.Equal(("State_Newer_Status", "state.json.bak"), (file.StatusLine()!.Value.Key, (string)file.StatusLine()!.Value.Args[1]));
    }

    [Fact]
    public void AFileLockedAtStart_IsNeverSavedOver_EvenWhenTheLockIsGone()
    {
        var before = Write("""{ "CarePoints": 340 }""");
        var file = Open();
        using (new FileStream(StatePath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(0, file.Load().CarePoints);
        Assert.True(file.IsUnreadable);
        Assert.Throws<IOException>(() => file.Save(new DeskPalState()));
        Assert.Equal(before, File.ReadAllBytes(StatePath));
        Assert.Single(Directory.GetFiles(_dir));
        Assert.Equal("State_Unreadable_Status", file.StatusLine()!.Value.Key);
        Assert.Equal("State_File_Details", file.Details()!.Value.Key);

        // The next start reads it as usual.
        var next = Open();
        Assert.Equal(340, next.Load().CarePoints);
        Assert.Null(next.StatusLine());
        Assert.Equal(SettingsSaveResult.Saved, next.Save(new DeskPalState { CarePoints = 341 }));
    }

    [Fact]
    public void ANewerFileLockedForAMomentAtStart_IsStillRecognisedAsNewer()
    {
        var before = Write(NewerJson);
        var file = Open();
        var held = new FileStream(StatePath, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = new Thread(() => { Thread.Sleep(300); held.Dispose(); });
        release.Start();
        var state = file.Load();
        release.Join();
        Assert.True(file.IsNewerVersion);
        Assert.Equal(340, state.CarePoints);
        Assert.Equal(before, File.ReadAllBytes(StatePath));
    }

    [Fact]
    public void AFileLockedAtASave_IsLeftAlone_AndTheNextSaveWorks()
    {
        Write("""{ "CarePoints": 340 }""");
        var file = Open();
        var state = file.Load();
        var before = File.ReadAllBytes(StatePath);
        using (new FileStream(StatePath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Throws<IOException>(() => file.Save(state));
        Assert.Equal(before, File.ReadAllBytes(StatePath));
        Assert.Single(Directory.GetFiles(_dir));
        Assert.Equal(SettingsSaveResult.Saved, file.Save(state));
    }

    [Fact]
    public void ADamagedFile_IsKeptUnderAUniqueName_BeforeAnythingIsWritten()
    {
        var before = Write("{ half a file");
        var file = Open();
        file.Load();
        var kept = Assert.Single(Directory.GetFiles(_dir));
        Assert.Contains(".corrupt-", kept, StringComparison.Ordinal);
        file.Save(new DeskPalState());
        file.Save(new DeskPalState());
        Assert.Equal(before, File.ReadAllBytes(kept));
    }

    [Fact]
    public void ADamagedFile_WithABackup_SaysTheBackupWasUsed_AndNamesTheKeptFile()
    {
        var first = Open();
        first.Load();
        first.Save(new DeskPalState { CarePoints = 340 });
        first.Save(new DeskPalState { CarePoints = 341 });
        var before = Write("{ half a file");
        var file = Open();
        Assert.Equal(340, file.Load().CarePoints);
        var kept = Assert.Single(Directory.GetFiles(_dir, "*.corrupt-*"));
        Assert.Equal(before, File.ReadAllBytes(kept));
        Assert.Equal(("State_Damaged_Status_Backup", Path.GetFileName(kept)), (file.StatusLine()!.Value.Key, (string)file.StatusLine()!.Value.Args[0]));
        Assert.Equal(("State_Damaged_Details", kept), (file.Details()!.Value.Key, (string)file.Details()!.Value.Args[1]));

        // It saves as usual, and the next start has nothing to say.
        Assert.Equal(SettingsSaveResult.Saved, file.Save(new DeskPalState { CarePoints = 342 }));
        var next = Open();
        Assert.Equal(342, next.Load().CarePoints);
        Assert.Null(next.StatusLine());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("also damaged")]
    [InlineData("null")]
    public void ADamagedFile_WithoutAUsableBackup_SaysTheStreaksStartAgain(string? backup)
    {
        Write("{ half a file");
        if (backup is not null) File.WriteAllText(StatePath + ".bak", backup);
        var file = Open();
        Assert.Equal(0, file.Load().CarePoints);
        var kept = Assert.Single(Directory.GetFiles(_dir, "state.corrupt-*"));
        Assert.Equal(("State_Damaged_Status_Fresh", Path.GetFileName(kept)), (file.StatusLine()!.Value.Key, (string)file.StatusLine()!.Value.Args[0]));
    }

    [Fact]
    public void ADamagedFile_WithALockedBackup_NamesTheBackup_AndSavesNothing()
    {
        Write("{ half a file");
        var bak = StatePath + ".bak";
        File.WriteAllText(bak, """{ "CarePoints": 340 }""");
        var before = File.ReadAllBytes(bak);
        var file = Open();
        using (new FileStream(bak, FileMode.Open, FileAccess.Read, FileShare.None)) file.Load();
        Assert.Equal(("State_Unreadable_Status", "state.json.bak"), (file.StatusLine()!.Value.Key, (string)file.StatusLine()!.Value.Args[0]));
        Assert.Throws<IOException>(() => file.Save(new DeskPalState()));
        Assert.Equal(before, File.ReadAllBytes(bak));
        Assert.Equal(340, Open().Load().CarePoints);
    }

    [Fact]
    public void AMissingFile_IsEmpty_AndTheFirstSaveWritesTheVersion()
    {
        var file = Open();
        Assert.Equal(0, file.Load().CarePoints);
        Assert.Empty(Directory.GetFiles(_dir));
        file.Save(new DeskPalState { CarePoints = 5 });
        using var doc = JsonDocument.Parse(File.ReadAllText(StatePath));
        Assert.Equal(DeskPalState.CurrentVersion, doc.RootElement.GetProperty("StateVersion").GetInt32());
        Assert.Null(file.StatusLine());
        Assert.Null(file.Details());
    }

    [Fact]
    public void SettingsLockedAtStart_AreNotSavedOverEither()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "SettingsVersion": 4, "StretchMinutes": 45 }""");
        var before = File.ReadAllBytes(path);
        var file = new SettingsFile(path, TimeProvider.System);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) file.Load();
        Assert.True(JsonFileStore.IsWriteProtected(path));
        Assert.Throws<IOException>(() => file.Save(new DeskPalSettings()));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    // The app reads and writes state.json only through the guard, and the shell shows its line.
    [Fact]
    public void TheApp_UsesTheStateOnlyThroughTheGuard()
    {
        foreach (var path in TestRepo.AppSourceFiles())
        {
            var source = File.ReadAllText(path);
            Assert.DoesNotContain("JsonFileStore.Load<DeskPalState>", source, StringComparison.Ordinal);
            Assert.DoesNotContain("JsonFileStore.Save(AppData.StatePath", source, StringComparison.Ordinal);
        }
        var app = TestRepo.ReadApp("App.xaml.cs");
        Assert.Contains("new StateFile(AppData.StatePath", app, StringComparison.Ordinal);
        Assert.Contains("_stateFile.CheckNewer() ? null", app, StringComparison.Ordinal);
        Assert.Contains("StateFile.StatusLine()", TestRepo.ReadApp("MainWindow.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStatusTexts_AreInEveryLanguage_WithTheirPlaceholders()
    {
        var dirs = Directory.GetDirectories(TestRepo.App("Strings"));
        Assert.Equal(20, dirs.Length);
        foreach (var dir in dirs)
        {
            var strings = System.Xml.Linq.XDocument.Load(Path.Combine(dir, "Resources.resw")).Root!.Elements("data").ToLookup(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);
            foreach (var (key, count) in new[] { ("State_Newer_Status", 2), ("State_Unreadable_Status", 1), ("State_File_Details", 4), ("State_Damaged_Status_Backup", 1), ("State_Damaged_Status_Fresh", 1), ("State_Damaged_Details", 2) })
            {
                var text = Assert.Single(strings[key]);
                for (var i = 0; i < count; i++) Assert.Contains("{" + i + "}", text, StringComparison.Ordinal);
            }
        }
    }
}
