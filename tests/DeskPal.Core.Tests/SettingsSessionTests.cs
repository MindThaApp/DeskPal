using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The Revert bar of the Settings surface: one baseline per visit, every change applies live, one Revert puts everything back.
public sealed class SettingsSessionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-session-" + Guid.NewGuid().ToString("N"));
    private string BaselinePath => Path.Combine(_dir, SettingsSession.FileName);

    public SettingsSessionTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static void Change(DeskPalSettings s)
    {
        s.StretchMinutes = 75;
        s.Appearance.Theme = ThemeChoice.Dark;
        s.Appearance.TextStep = 2;
        s.Look.Hat = "crown";
        s.WorkingHours.Start = new TimeOnly(7, 0);
    }

    [Fact]
    public void AFreshVisit_IsClean_AndKeepsABaselineFileNextToTheSettings()
    {
        var live = new DeskPalSettings();
        var session = new SettingsSession(live, BaselinePath);
        Assert.False(session.IsActive);
        session.Begin();
        Assert.True(session.IsActive);
        Assert.False(session.IsChanged);
        Assert.False(session.Resumed);
        Assert.True(File.Exists(BaselinePath));
    }

    [Fact]
    public void Revert_PutsEverythingBack_AndSaves()
    {
        var live = new DeskPalSettings();
        var original = SettingsTransfer.Export(live);
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        Change(live);
        Assert.True(session.IsChanged);
        var saves = 0;
        var outcome = session.Revert(() => { saves++; return true; }, out var error);
        Assert.Equal(ImportOutcome.Applied, outcome);
        Assert.Null(error);
        Assert.Equal(1, saves);
        Assert.Equal(original, SettingsTransfer.Export(live));
        Assert.False(session.IsChanged);
    }

    [Fact]
    public void Revert_DoesNotTouchTheLanguage_TheLicenceOrTheAutomationApprovals()
    {
        var live = new DeskPalSettings { Language = "de-DE" };
        live.ApprovedControlApps.Add("PortalApp.One");
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        live.Language = "fr-FR";
        live.ApprovedControlApps.Add("PortalApp.Two");
        Change(live);
        Assert.Equal(ImportOutcome.Applied, session.Revert(() => true, out _));
        Assert.Equal("fr-FR", live.Language);
        Assert.Equal(["PortalApp.One", "PortalApp.Two"], live.ApprovedControlApps);
    }

    [Fact]
    public void Revert_WhenTheSaveFails_LeavesTheSettingsAsTheyWere()
    {
        var live = new DeskPalSettings();
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        Change(live);
        var changed = SettingsTransfer.Export(live);
        var outcome = session.Revert(() => false, out _);
        Assert.Equal(ImportOutcome.NotSaved, outcome);
        Assert.Equal(changed, SettingsTransfer.Export(live));
        Assert.True(session.IsChanged);
    }

    [Fact]
    public void Revert_ReplacesTheAppearanceObject_SoNothingMayKeepAReferenceToTheOldOne()
    {
        var live = new DeskPalSettings();
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        var before = live.Appearance;
        before.Theme = ThemeChoice.Dark;
        session.Revert(() => true, out _);
        Assert.NotSame(before, live.Appearance);
        Assert.Equal(ThemeChoice.System, live.Appearance.Theme);
        // Fails on the batch 4 tree: the page captured "var a = _s.Appearance" once and kept writing to the stale object.
        var page = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.DoesNotContain("var a = _s.Appearance;", page, StringComparison.Ordinal);
    }

    [Fact]
    public void LeavingSettings_KeepsTheChanges_AndRemovesTheBaselineFile()
    {
        var live = new DeskPalSettings();
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        Change(live);
        session.End();
        Assert.False(session.IsActive);
        Assert.False(File.Exists(BaselinePath));
        Assert.Equal(75, live.StretchMinutes);
        Assert.Equal(ImportOutcome.Failed, session.Revert(() => true, out _));
    }

    [Fact]
    public void AfterARestartWithinAnHour_TheSameBaselineIsResumed()
    {
        var time = new FixedTime(DateTimeOffset.UtcNow);
        var first = new DeskPalSettings();
        var original = SettingsTransfer.Export(first);
        new SettingsSession(first, BaselinePath, time).Begin();
        Change(first);
        // Desk Pal restarts: a new process loads the changed settings and opens Settings again.
        var second = new DeskPalSettings();
        SettingsTransfer.CopyPortable(first, second);
        var session = new SettingsSession(second, BaselinePath, time);
        session.Begin();
        Assert.True(session.Resumed);
        Assert.True(session.IsChanged);
        Assert.Equal(ImportOutcome.Applied, session.Revert(() => true, out _));
        Assert.Equal(original, SettingsTransfer.Export(second));
        Assert.False(session.Resumed);
    }

    [Fact]
    public void ABaselineOlderThanAnHour_IsNotResumed()
    {
        var first = new DeskPalSettings();
        new SettingsSession(first, BaselinePath).Begin();
        File.SetLastWriteTimeUtc(BaselinePath, DateTime.UtcNow - SettingsSession.ResumeWindow - TimeSpan.FromMinutes(5));
        Change(first);
        var session = new SettingsSession(first, BaselinePath);
        session.Begin();
        Assert.False(session.Resumed);
        Assert.False(session.IsChanged);
    }

    [Fact]
    public void ACorruptBaselineFile_IsIgnored_AndReplaced()
    {
        File.WriteAllText(BaselinePath, "{ not json");
        var live = new DeskPalSettings();
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        Assert.True(session.IsActive);
        Assert.False(session.Resumed);
    }

    [Fact]
    public void WithoutAPath_RevertStillWorksInThisRun()
    {
        var live = new DeskPalSettings();
        var original = SettingsTransfer.Export(live);
        var session = new SettingsSession(live, null);
        session.Begin();
        Change(live);
        Assert.Equal(ImportOutcome.Applied, session.Revert(() => true, out _));
        Assert.Equal(original, SettingsTransfer.Export(live));
    }

    // ---- the status line and the one button, per state ----

    [Fact]
    public void TheBar_HasOneHonestLineAndOneButton_PerState()
    {
        var clean = SettingsRevertState.Evaluate(new(true, false, false, false, false));
        Assert.Equal((SettingsRevertKind.Clean, "Settings_Revert_Line_Clean", true, false), (clean.Kind, clean.StatusKey, clean.RevertVisible, clean.RevertEnabled));
        Assert.Equal("Settings_Revert_Tip_Clean", clean.RevertTipKey);

        var changed = SettingsRevertState.Evaluate(new(true, true, false, false, false));
        Assert.Equal((SettingsRevertKind.Changed, "Settings_Revert_Line_Changed", true, true, true), (changed.Kind, changed.StatusKey, changed.RevertVisible, changed.RevertEnabled, changed.RevertIsPrimary));

        var resumed = SettingsRevertState.Evaluate(new(true, true, true, false, false));
        Assert.Equal((SettingsRevertKind.ChangedBeforeRestart, "Settings_Revert_Line_Resumed", true), (resumed.Kind, resumed.StatusKey, resumed.RevertEnabled));

        var newer = SettingsRevertState.Evaluate(new(false, true, false, true, true));
        Assert.Equal((SettingsRevertKind.NewerFile, "Settings_Revert_Line_Newer", false, false), (newer.Kind, newer.StatusKey, newer.RevertVisible, newer.RevertEnabled));

        var blocked = SettingsRevertState.Evaluate(new(true, true, false, false, true));
        Assert.Equal((SettingsRevertKind.SaveBlocked, "Settings_Revert_Line_SaveBlocked", true, false), (blocked.Kind, blocked.StatusKey, blocked.RevertVisible, blocked.RevertEnabled));
        Assert.Equal("Settings_Revert_Tip_Blocked", blocked.RevertTipKey);

        var keys = new[] { clean, changed, resumed, newer, blocked }.Select(s => s.StatusKey).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void TheBar_NamesCrashReportsAsTheException_OnlyWhereTheyAre()
    {
        var live = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, CrashReports = CrashReportingMode.Always };
        var session = new SettingsSession(live, null);
        SettingsRevertState Bar(bool resumed = false, bool blocked = false) =>
            SettingsRevertState.Evaluate(new(session.IsActive, session.IsChanged, resumed, false, blocked, session.CrashReportsStayOff));
        session.Begin();
        Assert.Equal("Settings_Revert_Line_Clean", Bar().StatusKey);

        live.ChooseCrashReports(on: false);
        Assert.Equal(("Settings_Revert_OnlyCrashOff", "Settings_Revert_OnlyCrashOff", false), (Bar().StatusKey, Bar().RevertTipKey, Bar().RevertEnabled));

        live.StretchMinutes += 5;
        Assert.Equal(("Settings_Revert_ExceptCrashOff", "Settings_Revert_ExceptCrashOff", true), (Bar().StatusKey, Bar().RevertTipKey, Bar().RevertEnabled));
        Assert.Equal((SettingsRevertKind.ChangedBeforeRestart, "Settings_Revert_ExceptCrashOff"), (Bar(resumed: true).Kind, Bar(resumed: true).StatusKey));
        Assert.Equal("Settings_Revert_Line_SaveBlocked", Bar(blocked: true).StatusKey);

        live.ChooseCrashReports(on: true);
        Assert.Equal(("Settings_Revert_Line_Changed", "Settings_Revert_Tip"), (Bar().StatusKey, Bar().RevertTipKey));
        session.End();

        // Off already when the visit opened: Revert leaves nothing out.
        live.ChooseCrashReports(on: false);
        session.Begin();
        live.StretchMinutes += 5;
        Assert.Equal("Settings_Revert_Line_Changed", Bar().StatusKey);
    }

    [Fact]
    public void AnInactiveSession_NeverOffersAnEnabledRevert()
    {
        var s = SettingsRevertState.Evaluate(new(false, true, false, false, false));
        Assert.False(s.RevertEnabled);
    }

    // Fails on the batch 4 tree: no Revert bar, no baseline.
    [Fact]
    public void TheSurface_HasTheRevertBar_AndOpensAndEndsTheVisit()
    {
        var xaml = TestRepo.ReadApp("SettingsPage.xaml");
        Assert.Contains("SettingsRevertButton", xaml, StringComparison.Ordinal);
        Assert.Contains("SettingsRevertLine", xaml, StringComparison.Ordinal);
        var at = xaml.IndexOf("x:Name=\"RevertLine\"", StringComparison.Ordinal);
        Assert.Contains("IsTextSelectionEnabled=\"True\"", xaml[at..xaml.IndexOf("/>", at, StringComparison.Ordinal)], StringComparison.Ordinal);
        var code = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("new SettingsSession(", code, StringComparison.Ordinal);
        Assert.Contains("SettingsRevertState.Evaluate", code, StringComparison.Ordinal);
        Assert.Contains("_session.Begin()", code, StringComparison.Ordinal);
        Assert.Contains("_session?.End()", code, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(RevertButton", code, StringComparison.Ordinal);
    }

    // ---- version bump & destructive gate ----

    [Fact]
    public void Baseline_CarriesSettingsVersion_SoV4ExplicitChoicesSurviveRestart()
    {
        var live = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, StretchMinutes = 40 };
        live.Appearance.Accent = AccentChoice.Windows;
        new SettingsSession(live, BaselinePath).Begin();

        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(BaselinePath));
        Assert.Equal(DeskPalSettings.CurrentVersion, doc.RootElement.GetProperty("SettingsVersion").GetInt32());

        var afterRestart = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, StretchMinutes = 60 };
        afterRestart.Appearance.Theme = ThemeChoice.Dark;
        afterRestart.Appearance.Accent = AccentChoice.MidnightInk;
        var session = new SettingsSession(afterRestart, BaselinePath);
        session.Begin();
        Assert.True(session.Resumed);
        Assert.Equal(ImportOutcome.Applied, session.Revert(() => true, out _));
        Assert.Equal(AccentChoice.Windows, afterRestart.Appearance.Accent);
        Assert.Equal(40, afterRestart.StretchMinutes);
    }

    [Fact]
    public void AcrossAVersionBump_ResumedBaselineIsMigratedOnLoad_BeforeCompareAndRevert()
    {
        // A v3 session left settings.revert.json with v3 defaults (StretchMinutes=40, CrashReports=Ask, Accent=Windows)
        // and user also had EyesMinutes=30 before the bump.
        var v3Baseline = """
            {
              "SettingsVersion": 3,
              "StretchMinutes": 40,
              "EyesMinutes": 30,
              "CrashReports": "Ask",
              "Appearance": { "Accent": "Windows", "Theme": "System" }
            }
            """;
        File.WriteAllText(BaselinePath, v3Baseline);
        var baselineBytesBefore = File.ReadAllBytes(BaselinePath);

        // App updates to v4: startup migrates settings.json to v4 (Stretch=30, CrashReports=Always, Accent=MidnightInk).
        // Case A: no user edits after bump -> IsChanged must be false.
        var migratedLive = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, EyesMinutes = 30 };
        migratedLive.Migrate();
        var cleanSession = new SettingsSession(migratedLive, BaselinePath);
        cleanSession.Begin();
        Assert.True(cleanSession.Resumed);
        Assert.False(cleanSession.IsChanged);
        Assert.Equal(baselineBytesBefore, File.ReadAllBytes(BaselinePath));

        // Case B: user had changed EyesMinutes to 20 before restart, then clicks Revert in v4.
        var editedLive = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, EyesMinutes = 20 };
        editedLive.Migrate();
        var session = new SettingsSession(editedLive, BaselinePath);
        session.Begin();
        Assert.True(session.Resumed);
        Assert.True(session.IsChanged);
        Assert.Equal(ImportOutcome.Applied, session.Revert(() => true, out _));

        // User's pre-visit EyesMinutes=30 is restored, and v4 migrations stay intact (never reverted to v3 values).
        Assert.Equal(30, editedLive.EyesMinutes);
        Assert.Equal(DeskPalSettings.RecommendedMovementMinutes, editedLive.StretchMinutes);
        Assert.Equal(CrashReportingMode.Always, editedLive.CrashReports);
        Assert.Equal(AccentChoice.MidnightInk, editedLive.Appearance.Accent);
        Assert.Equal(DeskPalSettings.CurrentVersion, editedLive.SettingsVersion);
        Assert.Equal(baselineBytesBefore, File.ReadAllBytes(BaselinePath));
    }

    [Fact]
    public void Revert_NeverOverwritesANewerSettingsFile_AndNeverDeletesANewerBaseline()
    {
        // A newer Desk Pal left a v99 baseline (with an enum value v4 cannot parse).
        var newerBaseline = """{ "SettingsVersion": 99, "Water": "FutureMode", "StretchMinutes": 45 }""";
        File.WriteAllText(BaselinePath, newerBaseline);
        var baselineBefore = File.ReadAllBytes(BaselinePath);

        var live = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion };
        var session = new SettingsSession(live, BaselinePath);
        session.Begin();
        Assert.False(session.Resumed);
        Assert.Equal(baselineBefore, File.ReadAllBytes(BaselinePath));
        session.End();
        Assert.Equal(baselineBefore, File.ReadAllBytes(BaselinePath));

        // Revert across a version bump saves through SettingsFile: if a newer settings.json appeared, it is kept byte-for-byte.
        var settingsPath = Path.Combine(_dir, "settings.json");
        var time = new FixedTime(DateTimeOffset.UtcNow);
        File.WriteAllText(settingsPath, """{ "SettingsVersion": 3, "StretchMinutes": 45, "Appearance": { "Accent": "Windows" } }""");
        var file = new SettingsFile(settingsPath, time);
        var loaded = file.Load();
        loaded.Migrate();
        Assert.Equal(SettingsSaveResult.Saved, file.Save(loaded));

        var v3BaselinePath = Path.Combine(_dir, "v3." + SettingsSession.FileName);
        File.WriteAllText(v3BaselinePath, """{ "SettingsVersion": 3, "StretchMinutes": 35, "Appearance": { "Accent": "Windows" } }""");
        var s = new SettingsSession(loaded, v3BaselinePath, time);
        s.Begin();
        Assert.True(s.Resumed);

        var newerSettings = """{ "SettingsVersion": 99, "Water": "FutureMode", "FutureField": 123 }""";
        File.WriteAllText(settingsPath, newerSettings);
        var newerBytes = File.ReadAllBytes(settingsPath);

        var outcome = s.Revert(() => file.Save(loaded) == SettingsSaveResult.Saved, out _);
        Assert.Equal(ImportOutcome.NotSaved, outcome);
        Assert.Equal(newerBytes, File.ReadAllBytes(settingsPath));
        Assert.Equal(45, loaded.StretchMinutes);
    }
}
