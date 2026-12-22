using System.Text.Json;
using System.Text.Json.Serialization;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

/// <summary>A settings file that is locked at start and opens later: nothing the user saved and nothing the user changed may be lost.</summary>
public sealed class SettingsResumeTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-resume-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsResumeTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Every setting differs from its default.
    private static DeskPalSettings Saved() => new()
    {
        SettingsVersion = DeskPalSettings.CurrentVersion,
        MovementEnabled = false, StretchMinutes = 60, EyesEnabled = false, EyesMinutes = 30,
        Water = WaterMode.Hourly, WaterGoalMl = 3000, WalkAfterStretches = 4, SitStandEnabled = true, SitStandMinutes = 60,
        WorkingHours = new WorkingHours { Days = [DayOfWeek.Sunday, DayOfWeek.Monday], Start = new(7, 0), End = new(15, 0) },
        AvatarStyle = "3d", Language = "de-DE",
        PendingLanguageRevert = "fr-FR", PendingLanguageRevertAt = Now.AddSeconds(-5), PendingLanguageRevertText = new LanguagePromptText { Title = "t" },
        SproutStage = 3, UseNudgeCard = false, HideNudgeSeconds = 60, AnimateTray = false, InteractionSounds = false,
        CrashReports = CrashReportingMode.Never, CrashChoiceGap = CrashChoiceGap.Damaged, CrashNoticePending = true,
        ShareEventsWithAutomationPortal = true, AllowExternalControl = true, ApprovedControlApps = ["pkg:Mine"],
        Pro = new ProLicenceRecord { TrialStartedAt = Now.AddDays(-30), StoreOwned = true, StoreCheckedAt = Now.AddDays(-1), EndingToastShown = true, ExpirySummaryShown = true },
        Look = new LookSettings { BloopColour = "Mint", Hat = "Beanie", Pot = "Cream", Character = "Pip" },
        Appearance = new AppearanceSettings { Theme = ThemeChoice.Dark, TextStep = 2 },
        TrayTiles = new TrayTileSettings { Hidden = [TrayTileSettings.Water], Columns = 4 },
    };

    private static string Text(DeskPalSettings s) => JsonSerializer.Serialize(s, Json);

    private DeskPalSettings OnDisk() => JsonSerializer.Deserialize<DeskPalSettings>(File.ReadAllText(SettingsPath), Json)!;

    // Starts a run while another program holds the file.
    private (SettingsFile File, DeskPalSettings Live) StartLocked(DeskPalSettings saved)
    {
        JsonFileStore.Save(SettingsPath, saved);
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var live = file.Load();
            Assert.True(file.IsUnreadable);
            Assert.NotEqual(Text(saved), Text(live));
            return (file, live);
        }
    }

    [Fact]
    public void TheTestCoversEverySetting()
    {
        using var saved = JsonDocument.Parse(Text(Saved()));
        using var defaults = JsonDocument.Parse(Text(new DeskPalSettings()));
        foreach (var p in saved.RootElement.EnumerateObject())
            if (typeof(DeskPalSettings).GetProperty(p.Name) is { CanWrite: true })
                Assert.True(p.Value.GetRawText() != defaults.RootElement.GetProperty(p.Name).GetRawText(), p.Name + " has its default value in Saved()");
    }

    [Fact]
    public void EverySavedSettingIsInUseBeforeAnythingIsWritten()
    {
        var (file, live) = StartLocked(Saved());
        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        Assert.Equal(Text(Saved()), Text(live));
        Assert.Equal(SettingsResumeResult.NotNeeded, file.TryResume(live, Now));
    }

    [Fact]
    public void LaterSavesKeepWhatTheUserHadSaved_InTheFileAndInItsBackup()
    {
        var (file, live) = StartLocked(Saved());
        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));

        live.SproutStage = 4;
        Assert.Equal(SettingsSaveResult.Saved, file.Save(live));
        Assert.Equal(SettingsSaveResult.Saved, file.Save(live));

        var expected = Saved();
        expected.SproutStage = 4;
        Assert.Equal(Text(expected), Text(OnDisk()));
        Assert.Contains("de-DE", File.ReadAllText(SettingsPath + ".bak"));
    }

    [Fact]
    public void WhatTheUserChangedMeanwhileIsKept_AndTheRestComesFromTheFile()
    {
        var (file, live) = StartLocked(Saved());
        live.EyesMinutes = 20; // the default again: nothing the user changed
        live.StretchMinutes = 45;
        live.Appearance.Accent = AccentChoice.Windows;
        live.TrayTiles.Rows = 4;
        live.ApprovedControlApps.Add("pkg:New");
        Assert.Throws<IOException>(() => file.Save(live)); // refused, and said so

        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        file.Save(live);

        var expected = Saved();
        expected.StretchMinutes = 45;
        expected.Appearance.Accent = AccentChoice.Windows;
        expected.TrayTiles.Rows = 4;
        expected.ApprovedControlApps.Add("pkg:New");
        Assert.Equal(Text(expected), Text(OnDisk()));
    }

    [Fact]
    public void WhileTheFileIsLocked_NothingIsWrittenAndNothingChanges()
    {
        var (file, live) = StartLocked(Saved());
        var bytes = File.ReadAllBytes(SettingsPath);
        var before = Text(live);
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(SettingsResumeResult.StillUnreadable, file.TryResume(live, Now));
        Assert.Equal(before, Text(live));

        // Open again, but not read yet: a save must still be refused.
        Assert.Throws<IOException>(() => file.Save(live));
        Assert.Equal(bytes, File.ReadAllBytes(SettingsPath));
    }

    [Fact]
    public void ASaveFromInsideTheReadingIsRefused()
    {
        var (file, live) = StartLocked(Saved());
        var bytes = File.ReadAllBytes(SettingsPath);
        Exception? refused = null;
        file.StatusChanged += () => refused = Record.Exception(() => file.Save(live));
        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        Assert.IsType<IOException>(refused);
        Assert.Equal(bytes, File.ReadAllBytes(SettingsPath));
        Assert.Equal(Text(Saved()), Text(live));
    }

    [Fact]
    public async Task TheLicenceSavesByItself_WithoutTouchingTheFileBeforeItIsRead()
    {
        var saved = Saved();
        saved.Pro.StoreOwned = false;
        var (file, live) = StartLocked(saved);
        var bytes = File.ReadAllBytes(SettingsPath);
        var saves = new List<bool>();
        bool Save()
        {
            var ok = false;
            try { ok = file.Save(live) == SettingsSaveResult.Saved; }
            catch (IOException) { }
            saves.Add(ok);
            return ok;
        }

        // The Store answers right after the lock is gone and before the app has read the file again.
        var licence = new ProLicence(live.Pro, new OwnedStore(), TimeProvider.System, Save);
        await licence.RefreshAsync(force: true);
        Assert.Equal([false], saves);
        Assert.Equal(bytes, File.ReadAllBytes(SettingsPath));
        Assert.False(licence.TryStartTrial());

        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        Assert.Same(live.Pro, licence.Record); // the licence keeps working on the same record
        Assert.True(licence.IsUnlocked);
        Assert.True(Save());

        var disk = OnDisk();
        Assert.True(disk.Pro.StoreOwned);
        Assert.Equal(saved.Pro.TrialStartedAt, disk.Pro.TrialStartedAt);
        Assert.Equal("de-DE", disk.Language);
        Assert.Equal(60, disk.StretchMinutes);
        Assert.Equal(["pkg:Mine"], disk.ApprovedControlApps);
    }

    [Fact]
    public void AUsedTrialCannotStartAgain_AndTheNewerStoreAnswerCounts()
    {
        var (file, live) = StartLocked(Saved());
        live.Pro.TrialStartedAt = Now;
        live.Pro.StoreCheckedAt = Now; // the Store has just said: not owned
        file.TryResume(live, Now);
        Assert.Equal(Now.AddDays(-30), live.Pro.TrialStartedAt);
        Assert.False(live.Pro.StoreOwned);
    }

    [Theory]
    // choices the user made while the file was locked, the choice in the file, what counts
    [InlineData(new bool[0], CrashReportingMode.Always, CrashReportingMode.Always)]
    [InlineData(new bool[0], CrashReportingMode.Never, CrashReportingMode.Never)]
    [InlineData(new[] { true }, CrashReportingMode.Never, CrashReportingMode.Always)]
    [InlineData(new[] { true, false }, CrashReportingMode.Always, CrashReportingMode.Never)]
    [InlineData(new[] { false }, CrashReportingMode.Always, CrashReportingMode.Never)]
    public void TheLastCrashReportChoiceOfTheUserCounts(bool[] choices, CrashReportingMode saved, CrashReportingMode expected)
    {
        var settings = Saved();
        settings.CrashReports = saved;
        settings.CrashChoiceGap = CrashChoiceGap.None;
        var (file, live) = StartLocked(settings);
        foreach (var on in choices) live.ChooseCrashReports(on);
        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        Assert.Equal(expected, live.CrashReports);
        Assert.Null(file.CrashReportsLine(live));
    }

    [Fact]
    public void ALanguageChosenMeanwhileIsKept_WithTheWayBackToTheSavedOne()
    {
        var saved = Saved();
        LanguageRevert.Confirm(saved);
        var (file, live) = StartLocked(saved);
        LanguageRevert.Begin(live, "ja-JP", Now);
        file.TryResume(live, Now);
        Assert.Equal("ja-JP", live.Language);
        Assert.Equal("de-DE", live.PendingLanguageRevert);
        Assert.Equal(Now, live.PendingLanguageRevertAt);
    }

    [Fact]
    public void AnUnconfirmedLanguageThatRanOutGoesBack_AsAtAStart()
    {
        var saved = Saved();
        saved.PendingLanguageRevertAt = Now.AddMinutes(-5);
        var (file, live) = StartLocked(saved);
        file.TryResume(live, Now);
        Assert.Equal("fr-FR", live.Language);
        Assert.Null(live.PendingLanguageRevert);
    }

    [Fact]
    public void AnOlderFileIsBroughtUpToDateFirst()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 2, "StretchMinutes": 40, "CrashReports": "Ask", "Language": "de-DE" }""");
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        DeskPalSettings live;
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None)) live = file.Load();
        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        Assert.Equal((DeskPalSettings.CurrentVersion, 30, CrashReportingMode.Always, true, "de-DE"),
            (live.SettingsVersion, live.StretchMinutes, live.CrashReports, live.CrashNoticePending, live.Language));
    }

    [Fact]
    public void AFileOfANewerVersionIsLeftAlone()
    {
        var (file, live) = StartLocked(Saved());
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 99, "Language": "de-DE" }""");
        var bytes = File.ReadAllBytes(SettingsPath);
        var before = Text(live);
        Assert.Equal(SettingsResumeResult.NewerVersion, file.TryResume(live, Now));
        Assert.Equal(before, Text(live));
        Assert.Equal(SettingsSaveResult.KeptNewerFile, file.Save(live));
        Assert.Equal(bytes, File.ReadAllBytes(SettingsPath));
    }

    // What a handler in the app does: change the live settings, then commit them. The file is still locked, so the save is refused.
    private static void Commit(SettingsFile file, DeskPalSettings live, Action<DeskPalSettings> change)
    {
        change(live);
        Assert.Throws<IOException>(() => file.Save(live));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(CrashReportingMode.Always)]
    public void AFileThatIsGoneWhenItIsReadAgain_IsNotAFirstRun(CrashReportingMode? chosen)
    {
        var (file, live) = StartLocked(Saved());
        if (chosen is not null) Commit(file, live, s => s.ChooseCrashReports(on: true));
        File.Delete(SettingsPath);
        Assert.False(File.Exists(SettingsPath + ".bak"));

        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        Assert.Equal(chosen ?? CrashReportingMode.Never, live.CrashReports);
        Assert.Equal(chosen is null ? "Settings_CrashReports_Missing" : null, file.CrashReportsLine(live)?.Key);
        file.Save(live);
        Assert.Equal(chosen ?? CrashReportingMode.Never, new SettingsFile(SettingsPath, TimeProvider.System).Load().CrashReports);
    }

    [Fact]
    public async Task AFileThatGoesWhileTheStartWaitsForIt_IsNotAFirstRun()
    {
        JsonFileStore.Save(SettingsPath, Saved());
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        var hold = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Delete);
        var load = Task.Run(file.Load);
        await Task.Delay(100);
        File.Delete(SettingsPath);
        hold.Dispose();
        var live = await load;
        Assert.Equal(CrashReportingMode.Never, live.CrashReports);
    }

    [Fact]
    public void ASwitchTurnedOnAndOffAgainStaysOff()
    {
        var (file, live) = StartLocked(Saved()); // both are on in the file
        Commit(file, live, s => s.AllowExternalControl = true);
        Commit(file, live, s => s.AllowExternalControl = false);
        Commit(file, live, s => s.ShareEventsWithAutomationPortal = true);
        Commit(file, live, s => s.ShareEventsWithAutomationPortal = false);
        file.TryResume(live, Now);
        file.Save(live);
        Assert.False(OnDisk().AllowExternalControl);
        Assert.False(OnDisk().ShareEventsWithAutomationPortal);
        Assert.Equal(60, OnDisk().StretchMinutes);
    }

    [Fact]
    public void AValueSetBackToItsDefaultStays_AlsoInsideAGroup()
    {
        var (file, live) = StartLocked(Saved()); // 60 minutes, dark theme, text size 2
        Commit(file, live, s => s.StretchMinutes = 45);
        Commit(file, live, s => s.StretchMinutes = 30);
        Commit(file, live, s => s.Appearance.Theme = ThemeChoice.Light);
        Commit(file, live, s => s.Appearance.Theme = ThemeChoice.System);
        file.TryResume(live, Now);
        Assert.Equal(30, live.StretchMinutes);
        Assert.Equal(ThemeChoice.System, live.Appearance.Theme);
        Assert.Equal(2, live.Appearance.TextStep);
    }

    [Fact]
    public void AResetCounts_EvenWhenTheDefaultsWereShownAlready()
    {
        var (file, live) = StartLocked(Saved());
        file.Touch(DeskPalSettings.ReminderSettings);
        Commit(file, live, s => s.ResetRemindersToRecommended());
        file.TryResume(live, Now);
        Assert.Equal((30, 20, WaterMode.WithBreaks, true), (live.StretchMinutes, live.EyesMinutes, live.Water, live.MovementEnabled));
        Assert.Equal("de-DE", live.Language);
    }

    [Fact]
    public void ReminderSettings_NamesEverythingTheResetChanges()
    {
        var before = Saved();
        var after = Saved();
        after.ResetRemindersToRecommended();
        var changed = typeof(DeskPalSettings).GetProperties().Where(p => p.CanWrite)
            .Where(p => JsonSerializer.Serialize(p.GetValue(before), Json) != JsonSerializer.Serialize(p.GetValue(after), Json)).Select(p => p.Name);
        Assert.Equal(changed.Order(), DeskPalSettings.ReminderSettings.Order());
    }

    [Fact]
    public void AnAppAllowedAndThenRemovedDoesNotReturn_AndTheOthersStay()
    {
        var saved = Saved();
        saved.ApprovedControlApps = ["pkg:Mine", "pkg:Other"];
        var (file, live) = StartLocked(saved);
        Commit(file, live, s => s.ApprovedControlApps.Add("pkg:mine"));
        Commit(file, live, s => s.ApprovedControlApps.Clear());
        Commit(file, live, s => s.ApprovedControlApps.Add("pkg:New"));
        file.TryResume(live, Now);
        Assert.Equal(["pkg:Other", "pkg:New"], live.ApprovedControlApps);
        Assert.Empty(file.AppsOverLimit);
    }

    [Fact]
    public void WithAFullList_TheNewestAppStaysAndTheOneThatGoesIsNamed()
    {
        var saved = Saved();
        saved.ApprovedControlApps = [.. Enumerable.Range(1, DeskPalSettings.MaxApprovedApps).Select(i => "pkg:App" + i)];
        var (file, live) = StartLocked(saved);
        Commit(file, live, s => s.ApprovedControlApps.Add("pkg:New"));
        file.TryResume(live, Now);
        file.Save(live);
        Assert.Equal(DeskPalSettings.MaxApprovedApps, OnDisk().ApprovedControlApps.Count);
        Assert.Equal("pkg:New", OnDisk().ApprovedControlApps[^1]);
        Assert.Equal(["pkg:App1"], file.AppsOverLimit);
    }

    [Theory]
    // what the user set while the file was locked, what the file holds, what counts
    [InlineData("12:00-17:30", "07:00-11:00", "12:00-17:30")]
    [InlineData("09:00-10:00", "13:00-20:00", "09:00-10:00")]
    [InlineData(null, "07:00-11:00", "07:00-11:00")]
    [InlineData(null, "20:00-08:00", "09:00-17:30")]
    [InlineData("18:00-12:00", "07:00-11:00", "07:00-11:00")]
    public void WorkStartAndEndStayTogether_AndTheEndIsAfterTheStart(string? changed, string inFile, string expected)
    {
        static (TimeOnly, TimeOnly) Hours(string s) => (TimeOnly.Parse(s[..5], System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(s[6..], System.Globalization.CultureInfo.InvariantCulture));
        var saved = Saved();
        (saved.WorkingHours.Start, saved.WorkingHours.End) = Hours(inFile);
        var (file, live) = StartLocked(saved);
        if (changed is not null) Commit(file, live, s => (s.WorkingHours.Start, s.WorkingHours.End) = Hours(changed));
        file.TryResume(live, Now);
        Assert.Equal(Hours(expected), (live.WorkingHours.Start, live.WorkingHours.End));
        Assert.Equal([DayOfWeek.Sunday, DayOfWeek.Monday], live.WorkingHours.Days);
    }

    [Fact]
    public void AFileThatTurnsOutDamagedIsSetAside_AndTheUsersChangesStay()
    {
        var (file, live) = StartLocked(Saved());
        File.WriteAllText(SettingsPath, "{ not json");
        live.StretchMinutes = 45;
        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, Now));
        file.Save(live);
        Assert.Equal(45, OnDisk().StretchMinutes);
        Assert.Equal(CrashReportingMode.Never, OnDisk().CrashReports);
        Assert.Equal("Settings_CrashReports_Damaged", file.CrashReportsLine(live)?.Key);
        Assert.Equal("{ not json", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "settings.corrupt-*.json"))));
    }

    private sealed class OwnedStore : IProStore
    {
        public Task<StoreOwnership> QueryOwnershipAsync(CancellationToken cancellationToken) => Task.FromResult(StoreOwnership.Owned);
        public Task<ProPurchaseOutcome> PurchaseAsync(CancellationToken cancellationToken) => Task.FromResult(ProPurchaseOutcome.Unavailable);
        public Task<string?> GetFormattedPriceAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
}
