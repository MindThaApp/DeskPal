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
}
