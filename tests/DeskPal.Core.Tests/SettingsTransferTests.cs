using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class SettingsTransferTests
{
    [Fact]
    public void RoundTrip_CarriesPortableValues()
    {
        var a = new DeskPalSettings { StretchMinutes = 45, EyesMinutes = 30, Water = WaterMode.Hourly, UseNudgeCard = false, AvatarStyle = "3d" };
        var json = SettingsTransfer.Export(a);
        var live = new DeskPalSettings();
        Assert.True(SettingsTransfer.TryImport(json, live, out var cand));
        Assert.Equal(45, cand.StretchMinutes);
        Assert.Equal(30, cand.EyesMinutes);
        Assert.Equal(WaterMode.Hourly, cand.Water);
        Assert.False(cand.UseNudgeCard);
        Assert.Equal("3d", cand.AvatarStyle);
    }

    [Fact]
    public void Import_KeepsMachineLocalFields()
    {
        var live = new DeskPalSettings { Language = "de-DE", AllowExternalControl = true, ApprovedControlApps = ["pkg:x"] };
        var json = SettingsTransfer.Export(new DeskPalSettings { StretchMinutes = 60 });
        Assert.True(SettingsTransfer.TryImport(json, live, out var cand));
        SettingsTransfer.CopyPortable(cand, live);
        cand = live;
        Assert.Equal("de-DE", cand.Language);
        Assert.True(cand.AllowExternalControl);
        Assert.Equal(["pkg:x"], cand.ApprovedControlApps);
        Assert.Equal(60, cand.StretchMinutes);
    }

    [Fact]
    public void Export_OmitsMachineLocalFields()
    {
        var json = SettingsTransfer.Export(new DeskPalSettings { Language = "de-DE", AllowExternalControl = true });
        Assert.DoesNotContain("de-DE", json);
        Assert.DoesNotContain("AllowExternalControl", json);
        Assert.DoesNotContain("\"Pro\"", json);
    }

    [Fact]
    public void OutOfRangeValues_AreRepaired()
    {
        var json = SettingsTransfer.Export(new DeskPalSettings()).Replace("\"StretchMinutes\": 30", "\"StretchMinutes\": 9999");
        Assert.True(SettingsTransfer.TryImport(json, new DeskPalSettings(), out var cand));
        Assert.Equal(DeskPalSettings.MovementMax, cand.StretchMinutes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[1,2]")]
    [InlineData("{\"Format\":\"other\",\"Version\":1,\"Settings\":{}}")]
    [InlineData("{\"Format\":\"deskpal-settings\",\"Version\":99,\"Settings\":{}}")]
    [InlineData("{\"Format\":\"deskpal-settings\",\"Version\":1,\"Settings\":{\"Water\":\"Bogus\"}}")]
    [InlineData("{\"Format\":\"deskpal-settings\",\"Version\":1,\"Settings\":{\"StretchMinutes\":\"abc\"}}")]
    public void BadFiles_AreRejected_AndLiveUntouched(string json)
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.False(SettingsTransfer.TryImport(json, live, out _));
        Assert.Equal(45, live.StretchMinutes);
    }

    [Fact]
    public void OversizedFile_IsRejected() =>
        Assert.False(SettingsTransfer.TryImport(new string(' ', SettingsTransfer.MaxFileBytes + 1), new DeskPalSettings(), out _));

    private static string Doc(string settings) => "{\"Format\":\"deskpal-settings\",\"Version\":1,\"Settings\":{" + settings + "}}";

    [Fact]
    public void ExtremeNumbers_AreClamped_AndSchedulerApplies()
    {
        var json = Doc("\"StretchMinutes\":-2147483648,\"EyesMinutes\":0,\"WaterGoalMl\":2147483647,\"WalkAfterStretches\":-5," +
            "\"SitStandMinutes\":999999,\"HideNudgeSeconds\":-1,\"Water\":\"Hourly\"," +
            "\"Appearance\":{\"TextStep\":2147483647},\"TrayTiles\":{\"Columns\":-9,\"Rows\":99999,\"Order\":[\"x\",\"eye\",\"eye\"],\"Hidden\":[\"stretch\",\"eye\",\"pause\",\"water\"]}");
        var live = new DeskPalSettings();
        Assert.True(SettingsTransfer.TryImport(json, live, out var cand));
        Assert.Equal(DeskPalSettings.MovementMin, cand.StretchMinutes);
        Assert.Equal(DeskPalSettings.RecommendedEyesMinutes, cand.EyesMinutes);
        Assert.Equal(DeskPalSettings.RecommendedWaterGoalMl, cand.WaterGoalMl);
        Assert.Equal(DeskPalSettings.RecommendedWalkAfter, cand.WalkAfterStretches);
        Assert.Equal(DeskPalSettings.RecommendedSitStandMinutes, cand.SitStandMinutes);
        Assert.Equal(DeskPalSettings.RecommendedHideNudgeSeconds, cand.HideNudgeSeconds);
        Assert.Equal(AppearanceSettings.TextStepMax, cand.Appearance.TextStep);
        Assert.Equal(TrayTileSettings.ColumnsMin, cand.TrayTiles.Columns);
        Assert.Equal(TrayTileSettings.RowsMax, cand.TrayTiles.Rows);
        Assert.Equal(TrayTileSettings.All.Length, cand.TrayTiles.Order.Count);
        Assert.True(cand.TrayTiles.Hidden.Count < TrayTileSettings.All.Length);

        var scheduler = new NudgeScheduler(TimeProvider.System, live);
        Assert.Equal(ImportOutcome.Applied, SettingsTransfer.Apply(live, cand, () => { scheduler.ApplySettings(); return true; }, out var error));
        Assert.Null(error);
        Assert.Equal(WaterMode.Hourly, live.Water);
    }

    [Theory]
    [InlineData("\"Water\":1")]
    [InlineData("\"CrashReports\":2")]
    [InlineData("\"Appearance\":{\"Theme\":7}")]
    [InlineData("\"Appearance\":{\"Theme\":\"Neon\"}")]
    [InlineData("\"WorkingHours\":{\"Days\":[1,2],\"Start\":\"09:00:00\",\"End\":\"17:00:00\"}")]
    [InlineData("\"WorkingHours\":{\"Days\":[\"Monday\",\"Monday\"],\"Start\":\"09:00:00\",\"End\":\"17:00:00\"}")]
    [InlineData("\"WorkingHours\":{\"Days\":[\"Monday\",\"Tuesday\",\"Wednesday\",\"Thursday\",\"Friday\",\"Saturday\",\"Sunday\",\"Sunday\"],\"Start\":\"09:00:00\",\"End\":\"17:00:00\"}")]
    [InlineData("\"WorkingHours\":{\"Days\":[\"Monday\"],\"Start\":\"18:00:00\",\"End\":\"09:00:00\"}")]
    [InlineData("\"WorkingHours\":{\"Days\":null}")]
    [InlineData("\"WorkingHours\":null")]
    [InlineData("\"Look\":{\"BloopColour\":\"\\\\\\\\server\\\\share\\\\x.png\"}")]
    [InlineData("\"Look\":{\"Hat\":\"https://example.com/hat\"}")]
    [InlineData("\"Look\":{\"Pot\":\"1\"}")]
    [InlineData("\"TrayTiles\":{\"Order\":[null]}")]
    public void GarbageNestedValues_AreRejected(string settings)
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.False(SettingsTransfer.TryImport(Doc(settings), live, out _));
        Assert.Equal(45, live.StretchMinutes);
    }

    [Fact]
    public void LongTileIds_AreRejected() =>
        Assert.False(SettingsTransfer.TryImport(Doc("\"TrayTiles\":{\"Order\":[\"" + new string('a', 5000) + "\"]}"), new DeskPalSettings(), out _));

    [Theory]
    [InlineData(CrashReportingMode.Never, "Always", CrashReportingMode.Never)]
    [InlineData(CrashReportingMode.Never, "Ask", CrashReportingMode.Never)]
    [InlineData(CrashReportingMode.Always, "Never", CrashReportingMode.Never)]
    [InlineData(CrashReportingMode.Always, "Ask", CrashReportingMode.Never)]
    [InlineData(CrashReportingMode.Always, "Always", CrashReportingMode.Always)]
    public void CrashReports_NeverBecomeLessRestrictive(CrashReportingMode live, string imported, CrashReportingMode expected)
    {
        Assert.True(SettingsTransfer.TryImport(Doc($"\"CrashReports\":\"{imported}\""), new DeskPalSettings { CrashReports = live }, out var cand));
        Assert.Equal(expected, cand.CrashReports);
    }

    [Fact]
    public void ProLook_IsOnlyTakenWhileUnlocked()
    {
        var json = Doc("\"Look\":{\"BloopColour\":\"mint\",\"Hat\":\"Beanie\",\"Pot\":\"Cream\",\"Character\":\"Pip\"}");
        var live = new DeskPalSettings();
        live.Look.Set(BloopColour.Peach);

        Assert.True(SettingsTransfer.TryImport(json, live, out var free, proUnlocked: false));
        Assert.Equal("Peach", free.Look.BloopColour);
        Assert.Equal("", free.Look.Hat);
        Assert.Equal("Pip", free.Look.Character);

        Assert.True(SettingsTransfer.TryImport(json, live, out var pro, proUnlocked: true));
        Assert.Equal("Mint", pro.Look.BloopColour);
        Assert.Equal("Beanie", pro.Look.Hat);
        Assert.Equal("Cream", pro.Look.Pot);
    }

    [Fact]
    public void Import_DoesNotRunOneTimeFileUpgrades()
    {
        Assert.True(SettingsTransfer.TryImport(Doc("\"StretchMinutes\":40"), new DeskPalSettings(), out var cand));
        Assert.Equal(40, cand.StretchMinutes);
        Assert.False(cand.CrashNoticePending);
    }

    [Fact]
    public void Apply_RestoresWhenCommitThrows()
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.True(SettingsTransfer.TryImport(Doc("\"StretchMinutes\":60,\"WorkingHours\":{\"Days\":[\"Sunday\"],\"Start\":\"10:00:00\",\"End\":\"11:00:00\"}"), live, out var cand));
        var scheduler = new NudgeScheduler(TimeProvider.System, live);
        var calls = 0;
        var outcome = SettingsTransfer.Apply(live, cand, () =>
        {
            scheduler.ApplySettings();
            if (++calls == 1) throw new InvalidOperationException("boom");
            return true;
        }, out var error);
        Assert.Equal(ImportOutcome.Failed, outcome);
        Assert.IsType<InvalidOperationException>(error);
        Assert.Equal(2, calls);
        Assert.Equal(45, live.StretchMinutes);
        Assert.Equal(new WorkingHours().Days, live.WorkingHours.Days);
    }

    [Fact]
    public void Apply_RestoresWhenNotSaved()
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.True(SettingsTransfer.TryImport(Doc("\"StretchMinutes\":60"), live, out var cand));
        Assert.Equal(ImportOutcome.NotSaved, SettingsTransfer.Apply(live, cand, () => false, out _));
        Assert.Equal(45, live.StretchMinutes);
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "deskpal-transfer-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Backup_UsesUniqueNames_AndKeepsFiveNewestOfItsOwnPattern()
    {
        var dir = TempDir();
        try
        {
            var settings = Path.Combine(dir, "settings.json");
            File.WriteAllText(settings, "{}");
            var other = Path.Combine(dir, "settings.before-import-notes.json");
            File.WriteAllText(other, "mine");
            var t = new DateTime(2026, 1, 1, 12, 0, 0);
            var first = SettingsTransfer.WriteBackup(settings, new DeskPalSettings(), t);
            var second = SettingsTransfer.WriteBackup(settings, new DeskPalSettings { StretchMinutes = 31 }, t);
            Assert.NotEqual(first, second);
            for (var i = 1; i <= 6; i++) SettingsTransfer.WriteBackup(settings, new DeskPalSettings { StretchMinutes = 40 + i }, t.AddMinutes(i));
            Assert.Equal(8, Directory.GetFiles(dir, "settings.before-import-2*.json").Length);
            SettingsTransfer.PruneBackups(settings);
            var kept = Directory.GetFiles(dir, "settings.before-import-2*.json");
            Assert.Equal(SettingsTransfer.MaxBackups, kept.Length);
            Assert.False(File.Exists(first));
            Assert.True(File.Exists(other));
            Assert.Equal("{}", File.ReadAllText(settings));
            Assert.True(SettingsTransfer.TryImport(File.ReadAllText(kept[0]), new DeskPalSettings(), out _));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Backup_IdenticalToNewest_IsNotWrittenAgain_SoFailedImportsCannotPruneIt()
    {
        var dir = TempDir();
        try
        {
            var settings = Path.Combine(dir, "settings.json");
            File.WriteAllText(settings, "{}");
            var t = new DateTime(2026, 1, 1, 12, 0, 0);
            var first = SettingsTransfer.WriteBackup(settings, new DeskPalSettings { StretchMinutes = 33 }, t);
            for (var i = 1; i <= 10; i++)
                Assert.Equal(first, SettingsTransfer.WriteBackup(settings, new DeskPalSettings { StretchMinutes = 33 }, t.AddMinutes(i)));
            Assert.Single(Directory.GetFiles(dir, "settings.before-import-2*.json"));
            Assert.True(File.Exists(first));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Backup_NonAsciiDigitNames_AreIgnored()
    {
        var dir = TempDir();
        try
        {
            var settings = Path.Combine(dir, "settings.json");
            File.WriteAllText(settings, "{}");
            var t = new DateTime(2026, 1, 1, 12, 0, 0);
            var fake = Path.Combine(dir, "settings.before-import-99999999-999999-\u0661\u0662.json");
            File.WriteAllText(fake, "x");
            for (var i = 0; i < 7; i++) SettingsTransfer.WriteBackup(settings, new DeskPalSettings { StretchMinutes = 40 + i }, t.AddMinutes(i));
            SettingsTransfer.PruneBackups(settings);
            Assert.True(File.Exists(fake));
            Assert.Equal(SettingsTransfer.MaxBackups + 1, Directory.GetFiles(dir, "settings.before-import-*.json").Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Import_MissingSections_KeepCurrentValues()
    {
        var live = new DeskPalSettings();
        live.Appearance = new AppearanceSettings { Theme = ThemeChoice.Dark };
        live.Look = new LookSettings { Hat = "", Character = "" };
        live.TrayTiles = new TrayTileSettings { Columns = 2 };
        Assert.True(SettingsTransfer.TryImport(Doc("\"StretchMinutes\":50"), live, out var cand, proUnlocked: true));
        Assert.Equal(50, cand.StretchMinutes);
        Assert.Equal(ThemeChoice.Dark, cand.Appearance.Theme);
        Assert.Equal(2, cand.TrayTiles.Columns);
        Assert.Equal(live.Look.Character, cand.Look.Character);
    }

    [Fact]
    public void Apply_ThrowAfterSuccessfulSave_StaysApplied()
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.True(SettingsTransfer.TryImport(Doc("\"StretchMinutes\":60"), live, out var cand));
        var calls = 0;
        var outcome = SettingsTransfer.Apply(live, cand, () => { calls++; throw new InvalidOperationException("handler"); }, out var error, () => true);
        Assert.Equal(ImportOutcome.Applied, outcome);
        Assert.Equal(1, calls);
        Assert.NotNull(error);
        Assert.Equal(60, live.StretchMinutes);
    }

    [Fact]
    public void Apply_FailedRollbackSave_ReportsRollbackFailed()
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.True(SettingsTransfer.TryImport(Doc("\"StretchMinutes\":60"), live, out var cand));
        var calls = 0;
        var outcome = SettingsTransfer.Apply(live, cand, () => { if (++calls == 1) throw new InvalidOperationException("a"); return false; }, out _, () => false);
        Assert.Equal(ImportOutcome.RollbackFailed, outcome);
        Assert.Equal(45, live.StretchMinutes);
    }

    [Fact]
    public void ExportFile_EmptyFileLockedByAnother_FallsBackToNumberedName()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "a.json");
            File.WriteAllBytes(path, []);
            string written;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                written = SettingsTransfer.WriteExportFile(path, "{}");
            Assert.Equal(Path.Combine(dir, "a (2).json"), written);
            Assert.Equal(0, new FileInfo(path).Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task ReadLimited_RejectsOversizedStreams()
    {
        Assert.Null(await SettingsTransfer.ReadLimitedAsync(new MemoryStream(new byte[SettingsTransfer.MaxFileBytes + 1])));
        Assert.Equal("{}", await SettingsTransfer.ReadLimitedAsync(new MemoryStream([0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}'])));
        Assert.Null(await SettingsTransfer.ReadLimitedAsync(new MemoryStream([0xFF, 0xFE, 0x00])));
    }

    [Fact]
    public void ExportFile_NeverOverwritesContent()
    {
        var dir = TempDir();
        try
        {
            var fresh = Path.Combine(dir, "a.json");
            Assert.Equal(fresh, SettingsTransfer.WriteExportFile(fresh, "one"));
            Assert.Equal("one", File.ReadAllText(fresh));

            var neighbour = SettingsTransfer.WriteExportFile(fresh, "two");
            Assert.Equal(Path.Combine(dir, "a (2).json"), neighbour);
            Assert.Equal("one", File.ReadAllText(fresh));

            var empty = Path.Combine(dir, "b.json");
            File.WriteAllBytes(empty, []);
            Assert.Equal(empty, SettingsTransfer.WriteExportFile(empty, "three"));
            Assert.Equal("three", File.ReadAllText(empty));

            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
            Assert.Throws<IOException>(() => SettingsTransfer.WriteExportFile("", "x"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
