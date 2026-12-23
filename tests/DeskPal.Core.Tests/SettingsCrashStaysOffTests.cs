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

    // One file for the table: what was asked of it goes into the log. A save that works leaves nothing unsaved.
    private RestoreFile Fake(string name, bool? swap, bool unsaved, bool saves, bool keeps, List<string> log)
    {
        bool Did(string what, bool worked) { log.Add(name + " " + what); return worked; }
        return new RestoreFile(
            swap is { } works ? () => Did("swap", works) : null,
            () => unsaved,
            () => { if (saves) unsaved = false; return Did("save", saves); },
            () => Did("copy", keeps));
    }

    [Theory]
    // settings and state: null = not on offer, otherwise whether the swap works. Then what is unsaved, and whether saves and copies work.
    [InlineData(null, null, true, true, true, true, RestoreResult.NothingRestored, "")]
    // only the settings are on offer
    [InlineData(true, null, false, false, true, false, RestoreResult.Restart, "state save, settings swap")] // the state is saved, counted as unsaved or not
    [InlineData(true, null, false, false, false, true, RestoreResult.StateNotSaved, "state save")]
    [InlineData(false, null, false, false, true, true, RestoreResult.NothingRestored, "state save, settings swap")]
    [InlineData(true, null, true, false, true, true, RestoreResult.Restart, "settings copy, state save, settings swap")]
    [InlineData(true, null, true, false, true, false, RestoreResult.SettingsNotSaved, "settings copy")]
    [InlineData(true, null, false, true, true, true, RestoreResult.Restart, "state save, settings swap")]
    [InlineData(true, null, false, true, false, true, RestoreResult.StateNotSaved, "state save")]
    [InlineData(true, null, true, true, true, true, RestoreResult.Restart, "settings copy, state save, settings swap")]
    // only the state is on offer: it is always copied first, counted as unsaved or not
    [InlineData(null, true, false, false, false, true, RestoreResult.Restart, "state copy, state swap")]
    [InlineData(null, false, false, false, true, true, RestoreResult.NothingRestored, "state copy, state swap")]
    [InlineData(null, true, false, false, true, false, RestoreResult.StateNotSaved, "state copy")]
    [InlineData(null, true, true, false, true, true, RestoreResult.Restart, "state copy, settings save, state swap")]
    [InlineData(null, true, true, false, false, true, RestoreResult.SettingsNotSaved, "state copy, settings save")]
    [InlineData(null, true, false, true, true, true, RestoreResult.Restart, "state copy, state swap")]
    [InlineData(null, true, false, true, true, false, RestoreResult.StateNotSaved, "state copy")]
    [InlineData(null, true, true, true, true, true, RestoreResult.Restart, "state copy, settings save, state swap")]
    // both are on offer
    [InlineData(true, true, false, false, false, true, RestoreResult.Restart, "state copy, settings swap, state swap")]
    [InlineData(true, true, false, false, true, false, RestoreResult.StateNotSaved, "state copy")]
    [InlineData(false, true, false, false, true, true, RestoreResult.NothingRestored, "state copy, settings swap")] // both stay on offer
    [InlineData(true, true, true, true, true, true, RestoreResult.Restart, "settings copy, state copy, settings swap, state swap")]
    [InlineData(true, false, false, false, true, true, RestoreResult.Restart, "state copy, settings swap, state swap")] // a state that is not restored is never saved, so it stays on offer
    [InlineData(true, false, false, true, true, true, RestoreResult.Restart, "state copy, settings swap, state swap")]
    [InlineData(true, false, false, true, false, true, RestoreResult.Restart, "state copy, settings swap, state swap")]
    [InlineData(true, false, true, true, false, true, RestoreResult.Restart, "settings copy, state copy, settings swap, state swap")]
    [InlineData(true, false, false, true, true, false, RestoreResult.StateNotSaved, "state copy")]
    public void TheAppRestarts_OnlyWhenSomethingWasRestored_AndNothingIsLost(
        bool? settings, bool? state, bool settingsUnsaved, bool stateUnsaved, bool saves, bool keeps, RestoreResult expected, string steps)
    {
        var log = new List<string>();
        var result = SettingsRestore.Run(
            Fake("settings", settings, settingsUnsaved, saves, keeps, log), Fake("state", state, stateUnsaved, saves, keeps, log), static () => false);
        Assert.Equal((expected, steps), (result, string.Join(", ", log)));
    }

    [Theory]
    [InlineData(null, true, false, RestoreResult.Restart, "state copy, settings save, state swap")] // the save took the risk away
    [InlineData(null, true, true, RestoreResult.ChoiceNotSaved, "state copy, settings save")]
    [InlineData(true, null, true, RestoreResult.Restart, "state save, settings swap")] // the swap itself keeps reports off
    public void SwitchedOffAndNotSaved_IsSavedFirst_WhereTheSettingsAreNotSwapped(bool? settings, bool? state, bool stillAtRisk, RestoreResult expected, string steps)
    {
        var log = new List<string>();
        var result = SettingsRestore.Run(
            Fake("settings", settings, false, true, true, log), Fake("state", state, false, true, true, log), () => !log.Contains("settings save") || stillAtRisk);
        Assert.Equal((expected, steps), (result, string.Join(", ", log)));
    }

    // --- What Home says after a try that did not work ---

    [Fact]
    public void AFailure_NamesItsFile_AndEveryFailureHasItsOwnTextInEveryLanguage()
    {
        var failures = Enum.GetValues<RestoreResult>().Where(static r => r != RestoreResult.Restart).Select(r => new RestoreFailure(r, SettingsPath, StatePath, settingsOffered: true)).ToList();
        Assert.Equal(failures.Count, failures.Select(static f => f.Key).Distinct().Count());
        string FileOf(RestoreResult result, bool settingsOffered) => (string)Assert.Single(new RestoreFailure(result, SettingsPath, StatePath, settingsOffered).Args);
        Assert.Equal(("settings.json", "state.json"), (FileOf(RestoreResult.NothingRestored, true), FileOf(RestoreResult.NothingRestored, false)));
        Assert.Equal(("settings.json", "state.json"), (FileOf(RestoreResult.SettingsNotSaved, false), FileOf(RestoreResult.StateNotSaved, true)));
        foreach (var dir in Directory.GetDirectories(TestRepo.App("Strings")))
        {
            var strings = System.Xml.Linq.XDocument.Load(Path.Combine(dir, "Resources.resw")).Root!.Elements("data").ToLookup(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);
            foreach (var f in failures) Assert.Equal(f.Args.Length == 1, Assert.Single(strings[f.Key]).Contains("{0}", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TurningReportsOn_EndsOnlyTheFailureAboutThatChoice()
    {
        var choice = new RestoreFailure(RestoreResult.ChoiceNotSaved, SettingsPath, StatePath, settingsOffered: false);
        var other = new RestoreFailure(RestoreResult.SettingsNotSaved, SettingsPath, StatePath, settingsOffered: false);
        Assert.Null(RestoreFailure.AfterChoice(choice, on: true));
        Assert.Same(choice, RestoreFailure.AfterChoice(choice, on: false));
        Assert.Same(other, RestoreFailure.AfterChoice(other, on: true));
    }

    // A closed bar opens again after a second failure with the same reason: each try is a new object, and Home compares references.
    [Fact]
    public void Home_SeesASecondFailureWithTheSameReason() =>
        Assert.Contains("!ReferenceEquals(_ctx.Hub.RestoreFailed, _restoreFailed)", TestRepo.ReadApp("HomePage.xaml.cs"), StringComparison.Ordinal);

    // --- The same with real files ---

    private string StatePath => Path.Combine(_dir, "state.json");

    private string StateTemp(string json = """{ "StateVersion": 1, "CarePoints": 500 }""")
    {
        var temp = StatePath + ".abcd1234.tmp";
        File.WriteAllText(temp, json);
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddMinutes(2));
        return temp;
    }

    private static bool Try(Func<bool> save)
    {
        try { return save(); } catch (IOException) { return false; }
    }

    // The app's own wiring. unsaved: an earlier save of that file failed.
    private RestoreFile SettingsPart(SettingsFile file, DeskPalSettings live, string? temp, bool unsaved) => new(
        temp is null ? null : () => SettingsRestore.WithSavesBlocked(SettingsPath, () => SettingsRestore.FromTemp(SettingsPath, temp, live)),
        () => unsaved,
        () => { unsaved = !Try(() => Save(file, live)); return !unsaved; },
        () => SettingsRestore.KeepLive(SettingsPath, live));

    private RestoreFile StatePart(StateFile file, DeskPalState live, string? temp, bool unsaved) => new(
        temp is null ? null : () => SettingsRestore.WithSavesBlocked(StatePath, () => JsonFileStore.RestoreFromTemp<DeskPalState>(StatePath, temp)),
        () => unsaved,
        () => { unsaved = !Try(() => file.Save(live) == SettingsSaveResult.Saved); return !unsaved; },
        () => SettingsRestore.KeepLive(StatePath, live));

    private (StateFile File, DeskPalState Live) StartState(int carePoints)
    {
        JsonFileStore.Save(StatePath, new DeskPalState { CarePoints = carePoints });
        var file = new StateFile(StatePath, TimeProvider.System);
        return (file, file.Load());
    }

    private int StateAtNextStart() => new StateFile(StatePath, TimeProvider.System).Load().CarePoints;

    private Dictionary<string, string> Everything() =>
        Directory.GetFiles(_dir).ToDictionary(f => Path.GetFileName(f), f => File.ReadAllText(f));

    private bool KeptCopy(string file, string text) =>
        Directory.GetFiles(_dir, file + ".before-restore-*").Any(f => File.ReadAllText(f).Contains(text, StringComparison.Ordinal));

    [Fact]
    public void SettingsOnOffer_BreaksThatAreOnlyInMemory_AreSavedBeforeTheRestart()
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var (stateFile, state) = StartState(1);
        state.CarePoints = 340;
        Assert.Equal(RestoreResult.Restart, SettingsRestore.Run(
            SettingsPart(file, live, Temp(CrashReportingMode.Always), false), StatePart(stateFile, state, null, true), static () => false));
        Assert.Equal((75, 340), (NextStart().StretchMinutes, StateAtNextStart()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // a break that ended just before the press is not counted as unsaved yet
    public void StateOnOffer_BreaksThatAreOnlyInMemory_AreInACopyAfterwards(bool counted)
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var (stateFile, state) = StartState(1);
        state.CarePoints = 340;
        Assert.Equal(RestoreResult.Restart, SettingsRestore.Run(
            SettingsPart(file, live, null, false), StatePart(stateFile, state, StateTemp(), counted), static () => false));
        Assert.Equal(500, StateAtNextStart());
        Assert.True(KeptCopy("state.json", "\"CarePoints\": 340"));
        Assert.True(KeptCopy("state.json", "\"CarePoints\": 1,"));
    }

    [Fact]
    public void SettingsOnOffer_ChangesThatAreOnlyInMemory_AreInACopyAfterwards_AlsoAfterSeveralTries()
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var (stateFile, state) = StartState(1);
        live.StretchMinutes = 80;
        var temp = Temp(CrashReportingMode.Always);
        RestoreResult Click() => SettingsRestore.Run(SettingsPart(file, live, temp, true), StatePart(stateFile, state, null, false), static () => false);

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read)) // can be read, not replaced
            for (var i = 0; i < 3; i++) Assert.Equal(RestoreResult.NothingRestored, Click());
        Assert.Equal(RestoreResult.Restart, Click());

        Assert.Equal(75, NextStart().StretchMinutes);
        Assert.True(KeptCopy("settings.json", "\"StretchMinutes\": 80"));
        Assert.Equal(2, Directory.GetFiles(_dir, "settings.json.before-restore-*").Length); // the values of this run and the file, once each
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothOnOffer_AndTheStateSwapFails_TheAppRestarts_AndTheStateStaysAsItIsAndOnOffer(bool unsaved)
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var (stateFile, state) = StartState(1);
        var before = File.ReadAllBytes(StatePath);
        state.CarePoints = 340;
        var (temp, stateTemp) = (Temp(CrashReportingMode.Always), StateTemp());
        using (new FileStream(StatePath, FileMode.Open, FileAccess.Read, FileShare.Read)) // can be read, not replaced
            Assert.Equal(RestoreResult.Restart, SettingsRestore.Run(
                SettingsPart(file, live, temp, false), StatePart(stateFile, state, stateTemp, unsaved), static () => false));
        Assert.Equal(75, NextStart().StretchMinutes);
        Assert.Equal(before, File.ReadAllBytes(StatePath));
        Assert.Equal(1, StateAtNextStart());
        Assert.Equal(stateTemp, JsonFileStore.FindNewerTemp<DeskPalState>(StatePath));
        Assert.True(KeptCopy("state.json", "\"CarePoints\": 340"));
        // The offer works at the next start.
        Assert.True(JsonFileStore.RestoreFromTemp<DeskPalState>(StatePath, stateTemp));
        Assert.Equal(500, StateAtNextStart());
    }

    [Theory]
    [InlineData(true, RestoreResult.SettingsNotSaved)]
    [InlineData(false, RestoreResult.StateNotSaved)]
    public void ACopyThatCannotBeWritten_ChangesNothing_AndThereIsNoRestart(bool settingsUnsaved, RestoreResult expected)
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var (stateFile, state) = StartState(1);
        var settingsPart = SettingsPart(file, live, Temp(CrashReportingMode.Always), settingsUnsaved);
        var statePart = StatePart(stateFile, state, StateTemp(), !settingsUnsaved);
        var before = Everything();
        // A folder that is not there stands for a disk that takes no copy.
        var nowhere = Path.Combine(_dir, "gone", "x.json");
        Assert.Equal(expected, SettingsRestore.Run(
            settingsPart with { KeepLive = () => SettingsRestore.KeepLive(nowhere, live) },
            statePart with { KeepLive = () => SettingsRestore.KeepLive(nowhere, state) }, static () => false));
        Assert.Equal(before, Everything());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SettingsThatOnlyExistInMemory_AreSavedBeforeTheStateIsRestored_OrNothingIs(bool locked)
    {
        var (file, live) = StartWith(CrashReportingMode.Always);
        var (stateFile, state) = StartState(1);
        live.StretchMinutes = 80;
        var temp = StateTemp();

        RestoreResult result;
        using (locked ? new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None) : null)
            result = SettingsRestore.Run(SettingsPart(file, live, null, true), StatePart(stateFile, state, temp, false),
                () => SettingsRestore.NextStartMayTurnReportsOn(SettingsPath, live));

        Assert.Equal(locked ? RestoreResult.SettingsNotSaved : RestoreResult.Restart, result);
        Assert.Equal(locked, File.Exists(temp));
        Assert.NotEmpty(Directory.GetFiles(_dir, "state.json.before-restore-*")); // made before anything else
        Assert.Equal((locked ? 1 : 500, locked ? NextStart().StretchMinutes : 80), (StateAtNextStart(), NextStart().StretchMinutes));
    }

    [Fact]
    public void ARestoreThatFails_BlocksNoSave_HoweverOftenItIsTried()
    {
        var (file, live) = StartWith(CrashReportingMode.Never);
        var temp = Temp(CrashReportingMode.Always, ", \"StretchMinutes\": 60"); // a name twice: this offer never works
        for (var click = 0; click < 2; click++)
        {
            Assert.Equal(RestoreResult.NothingRestored, SettingsRestore.Run(
                SettingsPart(file, live, temp, false), Fake("state", null, false, true, true, []), static () => false));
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
