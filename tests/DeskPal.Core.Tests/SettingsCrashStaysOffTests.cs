using System.Text.Json.Nodes;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Crash reports that are off stay off: no reset, import, revert or restore turns them on, only the user's own switch does.
// Every case ends with a save and a new load, because the next start reads the file.
public sealed class SettingsCrashStaysOffTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-stays-off-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");
    private string BaselinePath => Path.Combine(_dir, SettingsSession.FileName);

    public SettingsCrashStaysOffTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static DeskPalSettings New(CrashReportingMode mode) =>
        new() { SettingsVersion = DeskPalSettings.CurrentVersion, CrashReports = mode };

    private (SettingsFile File, DeskPalSettings Live) Start()
    {
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        return (file, file.Load());
    }

    private (SettingsFile File, DeskPalSettings Live) StartWith(CrashReportingMode mode)
    {
        JsonFileStore.Save(SettingsPath, New(mode));
        return Start();
    }

    private static bool Save(SettingsFile file, DeskPalSettings live) => file.Save(live) == SettingsSaveResult.Saved;

    private DeskPalSettings NextStart() => Start().Live;

    // --- Revert ---

    [Fact]
    public void Revert_AfterSwitchingOff_KeepsOffAndPutsTheRestBack()
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var minutes = live.StretchMinutes;
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        live.StretchMinutes = 75;
        live.ChooseCrashReports(on: false);
        Assert.True(session.IsChanged);

        Assert.Equal(ImportOutcome.Applied, session.Revert(() => Save(file, live), out _));

        Assert.Equal((minutes, CrashReportingMode.Never), (live.StretchMinutes, live.CrashReports));
        Assert.False(session.IsChanged);
        var next = NextStart();
        Assert.Equal((minutes, CrashReportingMode.Never), (next.StretchMinutes, next.CrashReports));

        // The baseline of this visit is still there after a restart and still has reports on.
        var resumed = new SettingsSession(next, BaselinePath);
        resumed.Begin();
        Assert.True(resumed.Resumed);
        Assert.False(resumed.IsChanged);
    }

    [Fact]
    public void AVisitThatOnlySwitchesOff_HasNothingToRevert()
    {
        var (_, live) = StartWith(CrashReportingMode.Always);
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        live.ChooseCrashReports(on: false);
        Assert.False(session.IsChanged);
    }

    [Fact]
    public void Revert_WithABaselineFromBeforeTheFileWasDamaged_KeepsOffAndItsReason()
    {
        var (_, earlier) = StartWith(CrashReportingMode.Always);
        new SettingsSession(earlier, BaselinePath).Begin();
        File.WriteAllText(SettingsPath, "{ broken");

        var (file, live) = Start();
        Assert.Equal((CrashReportingMode.Never, CrashChoiceGap.Damaged), (live.CrashReports, live.CrashChoiceGap));
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        Assert.True(session.Resumed);
        live.StretchMinutes = 75;

        Assert.Equal(ImportOutcome.Applied, session.Revert(() => Save(file, live), out _));

        Assert.Equal((CrashReportingMode.Never, CrashChoiceGap.Damaged), (live.CrashReports, live.CrashChoiceGap));
        Assert.False(session.IsChanged);
        var (nextFile, next) = Start();
        Assert.Equal(CrashReportingMode.Never, next.CrashReports);
        Assert.Equal("Settings_CrashReports_Damaged", nextFile.CrashReportsLine(next)?.Key);
    }

    [Fact]
    public void Revert_AfterSwitchingOn_GoesBackToOff()
    {
        var (file, live) = StartWith(CrashReportingMode.Never);
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        live.ChooseCrashReports(on: true);
        Assert.True(session.IsChanged);
        Assert.Equal(ImportOutcome.Applied, session.Revert(() => Save(file, live), out _));
        Assert.False(session.IsChanged);
        Assert.Equal(CrashReportingMode.Never, NextStart().CrashReports);
    }

    [Fact]
    public void Revert_ThatCannotBeSaved_LeavesEverythingAsItWas()
    {
        var (_, live) = StartWith(CrashReportingMode.Always);
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        live.StretchMinutes = 75;
        live.ChooseCrashReports(on: false);
        Assert.Equal(ImportOutcome.NotSaved, session.Revert(static () => false, out _));
        Assert.Equal((75, CrashReportingMode.Never), (live.StretchMinutes, live.CrashReports));
        Assert.True(session.IsChanged);
    }

    // --- Restore of a save that did not finish ---

    private string Temp(CrashReportingMode mode, string extra = "")
    {
        var temp = SettingsPath + ".abcd1234.tmp";
        File.WriteAllText(temp, $$"""{ "SettingsVersion": {{DeskPalSettings.CurrentVersion}}, "StretchMinutes": 75, "CrashReports": "{{mode}}", "FromLater": { "Kept": [1, 2] }{{extra}} }""");
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddMinutes(2));
        return temp;
    }

    // The app's own steps: no save may come in between, before or after.
    private bool Restore(string temp, DeskPalSettings live)
    {
        JsonFileStore.BlockWrites(SettingsPath);
        var restored = SettingsRestore.FromTemp(SettingsPath, temp, live);
        Assert.True(JsonFileStore.IsWriteProtected(SettingsPath));
        return restored;
    }

    [Fact]
    public void Restore_WhileOff_TakesEverythingButTheSwitch()
    {
        var (_, live) = StartWith(CrashReportingMode.Never);
        var before = File.ReadAllText(SettingsPath);
        var temp = Temp(CrashReportingMode.Always);
        var offered = File.ReadAllText(temp);

        Assert.True(Restore(temp, live));

        var json = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal("[1,2]", json["FromLater"]!["Kept"]!.ToJsonString()); // also what this version does not know
        Assert.Equal(offered, File.ReadAllText(temp));
        Assert.Equal(before, File.ReadAllText(SettingsPath + ".bak"));
        Assert.Equal(before, File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "settings.json.before-restore-*"))));
        Assert.Single(Directory.GetFiles(_dir, "*.tmp"));
        Assert.Null(JsonFileStore.FindNewerTemp<DeskPalSettings>(SettingsPath)); // not offered a second time

        var (file, next) = Start();
        Assert.Equal((75, CrashReportingMode.Never, CrashChoiceGap.None), (next.StretchMinutes, next.CrashReports, next.CrashChoiceGap));
        Assert.True(Save(file, next));
        Assert.Equal(CrashReportingMode.Never, NextStart().CrashReports);
    }

    [Theory]
    [InlineData(CrashChoiceGap.Damaged, CrashChoiceGap.Damaged)]
    [InlineData(CrashChoiceGap.Missing, CrashChoiceGap.Missing)]
    [InlineData(CrashChoiceGap.Locked, CrashChoiceGap.Missing)] // the file is open by then, so "cannot open it" would no longer be true
    public void Restore_WhileOffForAReason_KeepsAReason(CrashChoiceGap gap, CrashChoiceGap expected)
    {
        var live = New(CrashReportingMode.Never);
        live.CrashChoiceGap = gap;
        Assert.True(Restore(Temp(CrashReportingMode.Always), live)); // there is no settings file here
        var next = NextStart();
        Assert.Equal((75, CrashReportingMode.Never, expected), (next.StretchMinutes, next.CrashReports, next.CrashChoiceGap));
    }

    [Theory]
    [InlineData(CrashReportingMode.Always, CrashReportingMode.Always)]
    [InlineData(CrashReportingMode.Always, CrashReportingMode.Never)]
    [InlineData(CrashReportingMode.Never, CrashReportingMode.Never)]
    public void Restore_ThatTurnsNothingOn_SwapsTheFileInAsItIs(CrashReportingMode now, CrashReportingMode offered)
    {
        var (_, live) = StartWith(now);
        var temp = Temp(offered);
        var text = File.ReadAllText(temp);
        Assert.True(Restore(temp, live));
        Assert.Equal(text, File.ReadAllText(SettingsPath));
        Assert.False(File.Exists(temp));
        Assert.Equal(offered, NextStart().CrashReports);
    }

    [Fact]
    public void Restore_OfATempThatIsNoLongerTheNewest_ChangesNothing()
    {
        var (_, live) = StartWith(CrashReportingMode.Never);
        var before = File.ReadAllText(SettingsPath);
        var temp = Temp(CrashReportingMode.Always);
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddHours(-1));
        Assert.False(Restore(temp, live));
        Assert.Equal(before, File.ReadAllText(SettingsPath));
        Assert.Equal(temp, Assert.Single(Directory.GetFiles(_dir, "*.tmp")));
    }

    [Fact]
    public void Restore_OfATempThatCannotBeChangedSafely_ChangesNothing()
    {
        var (_, live) = StartWith(CrashReportingMode.Never);
        var before = File.ReadAllText(SettingsPath);
        var temp = Temp(CrashReportingMode.Always, ", \"StretchMinutes\": 60"); // a name twice
        Assert.False(Restore(temp, live));
        Assert.Equal(before, File.ReadAllText(SettingsPath));
        Assert.Equal(temp, Assert.Single(Directory.GetFiles(_dir, "*.tmp")));
    }

    [Fact]
    public void Restore_WhenTheSwapFails_LeavesNoCopyBehind()
    {
        var (_, live) = StartWith(CrashReportingMode.Never);
        var before = File.ReadAllText(SettingsPath);
        var temp = Temp(CrashReportingMode.Always);
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read)) // can be read, not replaced
            Assert.False(Restore(temp, live));
        Assert.Equal(before, File.ReadAllText(SettingsPath));
        Assert.Equal(temp, Assert.Single(Directory.GetFiles(_dir, "*.tmp")));
        Assert.DoesNotContain("JsonFileStore.Save(", File.ReadAllText(Path.Combine(TestRepo.Root(), "src", "DeskPal.Core", "SettingsRestore.cs")), StringComparison.Ordinal);
    }

    // --- Restart after a restore, or not ---

    [Theory]
    // settings and state: null = not on offer, otherwise whether the swap works. atRisk and blocked: still so after the save.
    [InlineData(null, null, false, false, RestoreResult.NothingRestored, false)]
    [InlineData(false, null, false, false, RestoreResult.NothingRestored, false)]
    [InlineData(false, true, false, false, RestoreResult.NothingRestored, false)] // both stay on offer
    [InlineData(false, false, true, true, RestoreResult.NothingRestored, false)]
    [InlineData(true, null, true, true, RestoreResult.Restart, false)]
    [InlineData(true, false, true, true, RestoreResult.Restart, true)]
    [InlineData(true, true, false, false, RestoreResult.Restart, true)]
    [InlineData(null, false, false, false, RestoreResult.NothingRestored, true)]
    [InlineData(null, true, false, false, RestoreResult.Restart, true)]
    [InlineData(null, true, true, false, RestoreResult.ChoiceNotSaved, false)]
    [InlineData(null, true, true, true, RestoreResult.ChoiceNotSaved, false)]
    [InlineData(null, true, false, true, RestoreResult.SettingsNotSaved, false)]
    public void TheAppRestarts_OnlyWhenSomethingWasRestored_AndNothingIsLost(bool? settings, bool? state, bool atRisk, bool blocked, RestoreResult expected, bool touchesState)
    {
        var stateTried = false;
        var saves = 0;
        var result = SettingsRestore.Run(
            settings is { } s ? () => s : null,
            state is { } t ? () => { stateTried = true; return t; } : null,
            () => saves++, () => atRisk, () => blocked);
        Assert.Equal(expected, result);
        Assert.Equal(touchesState, stateTried);
        Assert.Equal(settings is null && state is not null && (atRisk || blocked) ? 1 : 0, saves);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SettingsThatOnlyExistInMemory_AreSavedBeforeTheStateIsRestored_OrNothingIs(bool locked)
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        live.StretchMinutes = 80;
        var statePath = Path.Combine(_dir, "state.json");
        File.WriteAllText(statePath, "{ \"StateVersion\": 1 }");
        var temp = statePath + ".abcd1234.tmp";
        File.WriteAllText(temp, "{ \"StateVersion\": 1, \"Later\": 1 }");
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddMinutes(2));
        var before = File.ReadAllText(statePath);
        var offered = File.ReadAllText(temp);
        var blocked = true; // an earlier save failed

        RestoreResult result;
        using (locked ? new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None) : null)
            result = SettingsRestore.Run(null, () => JsonFileStore.RestoreFromTemp<DeskPalState>(statePath, temp),
                saveLive: () => { try { blocked = !Save(file, live); } catch (IOException) { blocked = true; } },
                choiceAtRisk: () => SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live),
                saveBlocked: () => blocked);

        Assert.Equal(locked ? RestoreResult.SettingsNotSaved : RestoreResult.Restart, result);
        Assert.Equal(locked ? before : offered, File.ReadAllText(statePath));
        Assert.Equal(locked, File.Exists(temp));
        Assert.Equal(locked, Directory.GetFiles(_dir, "state.json.before-restore-*").Length == 0);
        if (!locked) Assert.Equal(80, NextStart().StretchMinutes);
    }

    [Fact]
    public void ARestoreThatFails_BlocksNoSave_HoweverOftenItIsTried()
    {
        var (file, live) = StartWith(CrashReportingMode.Never);
        var temp = Temp(CrashReportingMode.Always, ", \"StretchMinutes\": 60"); // a name twice: this offer never works
        for (var click = 0; click < 2; click++)
        {
            Assert.Equal(RestoreResult.NothingRestored, SettingsRestore.Run(
                () => SettingsRestore.WithSavesBlocked(SettingsPath, () => SettingsRestore.FromTemp(SettingsPath, temp, live)), null,
                static () => { }, static () => false, static () => false));
            Assert.False(JsonFileStore.IsWriteProtected(SettingsPath));
        }
        live.StretchMinutes = 80;
        Assert.True(Save(file, live));
        Assert.Equal(80, NextStart().StretchMinutes);
    }

    [Fact]
    public void SavesStayBlocked_AfterASwap_AndWhereTheyWereBlockedBefore()
    {
        Assert.True(SettingsRestore.WithSavesBlocked(SettingsPath, static () => true));
        Assert.True(JsonFileStore.IsWriteProtected(SettingsPath));
        Assert.False(SettingsRestore.WithSavesBlocked(SettingsPath, static () => false));
        Assert.True(JsonFileStore.IsWriteProtected(SettingsPath));
    }

    [Fact]
    public void SwitchedOffButNotSaved_IsARiskUntilTheSaveWorks()
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        Assert.False(SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live));
        live.ChooseCrashReports(on: false);
        Assert.True(SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live));
        Assert.True(Save(file, live));
        Assert.False(SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live));
    }

    [Fact]
    public void OffOnlyBecauseTheFileIsLocked_IsNoRisk_ButTheUsersOwnOffIs()
    {
        JsonFileStore.Save(SettingsPath, New(CrashReportingMode.Always));
        var live = New(CrashReportingMode.Never);
        live.CrashChoiceGap = CrashChoiceGap.Locked;
        Assert.False(SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live));
        live.ChooseCrashReports(on: false);
        Assert.True(SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live));
    }

    // --- Resets and imports ---

    [Fact]
    public void TheResets_KeepOff()
    {
        foreach (var reset in new Action<DeskPalSettings>[]
                 {
                     static s => s.ResetRemindersToRecommended(), static s => s.Appearance.Reset(), static s => s.TrayTiles.Reset(),
                 })
        {
            var (file, live) = StartWith(CrashReportingMode.Never);
            reset(live);
            Assert.True(Save(file, live));
            Assert.Equal(CrashReportingMode.Never, NextStart().CrashReports);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnImport_WithReportsOnOrWithoutTheSetting_KeepsOff(bool named)
    {
        var (file, live) = StartWith(CrashReportingMode.Never);
        var doc = JsonNode.Parse(SettingsTransfer.Export(New(CrashReportingMode.Always)))!;
        if (!named) Assert.True(doc["Settings"]!.AsObject().Remove(nameof(DeskPalSettings.CrashReports)));
        Assert.True(SettingsTransfer.TryImport(doc.ToJsonString(), live, out var candidate));
        Assert.Equal(ImportOutcome.Applied, SettingsTransfer.Apply(live, candidate, () => Save(file, live), out _));
        Assert.Equal(CrashReportingMode.Never, NextStart().CrashReports);
    }
}
