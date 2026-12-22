using System.Text.Json;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class SettingsCrashFailClosedTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-crash-fc-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsCrashFailClosedTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private SettingsFile NewSettingsFile() => new(SettingsPath, TimeProvider.System);

    [Fact]
    public void MissingMainAndMissingBackup_CleanInstall_UsesDefaultOn()
    {
        var file = NewSettingsFile();
        var settings = file.Load();
        Assert.Equal(CrashReportingMode.Always, settings.CrashReports);
        Assert.True(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Fact]
    public void LockedSettingsFile_FailsClosed_AndReReadsChoiceOnceUnlocked()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 4, "CrashReports": "Always" }""");
        var file = NewSettingsFile();
        DeskPalSettings live;

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var blocked = file.Load();
            Assert.True(file.IsUnreadable);
            Assert.Equal(CrashReportingMode.Never, blocked.CrashReports);
            Assert.False(CrashReportGate.StartsReporter(blocked.CrashReports));
            Assert.Equal("Settings_CrashReports_Locked", file.CrashReportsLine(blocked)?.Key);
            Assert.Equal(SettingsResumeResult.StillUnreadable, file.TryResume(blocked, DateTimeOffset.Now));
            Assert.Equal(CrashReportingMode.Never, blocked.CrashReports);
            live = blocked;
        }

        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, DateTimeOffset.Now));
        Assert.False(file.IsUnreadable);
        Assert.Equal(CrashReportingMode.Always, live.CrashReports);
        Assert.True(CrashReportGate.StartsReporter(live.CrashReports));
        Assert.Null(file.CrashReportsLine(live));
    }

    [Fact]
    public void LockedSettingsFile_WithOptOut_StaysOffAfterUnlock()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 4, "CrashReports": "Never" }""");
        var file = NewSettingsFile();
        DeskPalSettings live;

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            live = file.Load();
            Assert.Equal(CrashReportingMode.Never, live.CrashReports);
        }

        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, DateTimeOffset.Now));
        Assert.Equal(CrashReportingMode.Never, live.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(live.CrashReports));
        Assert.Null(file.CrashReportsLine(live)); // the user's own choice needs no explanation
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    [InlineData("null")]
    [InlineData("[]")]
    public void DamagedOrZeroByteSettingsFile_WithoutBackup_FailsClosed(string content)
    {
        File.WriteAllText(SettingsPath, content);
        var file = NewSettingsFile();
        var settings = file.Load();
        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    public void DamagedOrZeroByteSettingsFile_BackupMayConfirmOff_NeverOn(string damagedMain)
    {
        File.WriteAllText(SettingsPath, damagedMain);
        File.WriteAllText(SettingsPath + ".bak", """{ "SettingsVersion": 4, "CrashReports": "Always", "StretchMinutes": 45 }""");
        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.Equal(45, settings.StretchMinutes);
        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    // Run 1 finds a damaged file, sets it aside and cannot save. Run 2 finds no settings file: that is not a first run.
    [Theory]
    [InlineData("{ not json", false, "Settings_CrashReports_Damaged")]
    [InlineData("", false, "Settings_CrashReports_Damaged")]
    [InlineData("{ not json", true, "Settings_CrashReports_Damaged")]
    public void AfterADamagedFileWasSetAside_TheNextRunIsNotAFirstRun(string damaged, bool damagedBackup, string line)
    {
        File.WriteAllText(SettingsPath, damaged);
        if (damagedBackup) File.WriteAllText(SettingsPath + ".bak", damaged);
        _ = NewSettingsFile().Load();
        Assert.False(File.Exists(SettingsPath));
        if (damagedBackup) File.Delete(SettingsPath + ".bak");

        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.Equal(line, file.CrashReportsLine(settings)?.Key);
    }

    [Theory]
    [InlineData("settings.v99-20261201-101010.json")]
    [InlineData("settings.json.before-restore-20261201-101010.json")]
    [InlineData("settings.before-import-20261201-101010.json")]
    [InlineData("settings.json.0a1b2c3d.tmp")]
    public void ACopyOfEarlierSettings_MeansTheChoiceIsUnknown(string copy)
    {
        File.WriteAllText(Path.Combine(_dir, copy), "{}");
        var file = NewSettingsFile();
        var settings = file.Load();
        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.Equal("Settings_CrashReports_Missing", file.CrashReportsLine(settings)?.Key);
    }

    [Fact]
    public void TheReasonIsStillThereAfterARestart_AndGoesWithTheUsersChoice()
    {
        File.WriteAllText(SettingsPath, "");
        var first = NewSettingsFile();
        var settings = first.Load();
        Assert.Equal("Settings_CrashReports_Damaged", first.CrashReportsLine(settings)?.Key);
        first.Save(settings);

        var second = NewSettingsFile();
        settings = second.Load();
        Assert.Equal("Settings_CrashReports_Damaged", second.CrashReportsLine(settings)?.Key);
        settings.ChooseCrashReports(on: false);
        Assert.Null(second.CrashReportsLine(settings));
        settings.ChooseCrashReports(on: true);
        second.Save(settings);

        Assert.Equal(CrashReportingMode.Always, NewSettingsFile().Load().CrashReports);
    }

    [Fact]
    public void ANewerFile_ExplainsItselfWithItsOwnLine()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 99, "CrashReports": "Always" }""");
        var file = NewSettingsFile();
        Assert.Equal("Settings_Newer_Status", file.CrashReportsLine(file.Load())?.Key);
    }

    [Fact]
    public void AMissingKey_SaysSo()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 4 }""");
        var file = NewSettingsFile();
        Assert.Equal("Settings_CrashReports_Missing", file.CrashReportsLine(file.Load())?.Key);
    }

    [Fact]
    public void MissingMainWithBackupSayingAlways_NeverTurnsOnFromBackup()
    {
        File.WriteAllText(SettingsPath + ".bak", """{ "SettingsVersion": 4, "CrashReports": "Always", "StretchMinutes": 45 }""");
        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.Equal(45, settings.StretchMinutes);
        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Fact]
    public void MissingMainWithBackupSayingNever_ConfirmsOff()
    {
        File.WriteAllText(SettingsPath + ".bak", """{ "SettingsVersion": 4, "CrashReports": "Never" }""");
        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Fact]
    public void NewerVersionSettingsFile_FailsClosed()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 99, "CrashReports": "Always" }""");
        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.True(file.IsNewerVersion);
        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Fact]
    public void NewerVersionBackupWhenMainMissing_FailsClosed()
    {
        File.WriteAllText(SettingsPath + ".bak", """{ "SettingsVersion": 99, "CrashReports": "Always" }""");
        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.True(file.IsNewerVersion);
        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Theory]
    [InlineData("""{ "SettingsVersion": 4, "SendCrashReports": false }""")]
    [InlineData("""{ "SettingsVersion": 4, "Telemetry": "On" }""")]
    [InlineData("""{ "SettingsVersion": 4 }""")]
    [InlineData("""{ "SettingsVersion": 4, "CrashReports": 99 }""")]
    public void RenamedOrMissingOrInvalidCrashReportsKey_FailsClosed(string json)
    {
        File.WriteAllText(SettingsPath, json);
        var file = NewSettingsFile();
        var settings = file.Load();

        Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
    }

    [Fact]
    public void UnreadableSettingsFile_DamagedMainWithLockedBackup_FailsClosed()
    {
        File.WriteAllText(SettingsPath, "{ bad");
        File.WriteAllText(SettingsPath + ".bak", """{ "SettingsVersion": 4, "CrashReports": "Always" }""");
        var file = NewSettingsFile();

        using (new FileStream(SettingsPath + ".bak", FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var settings = file.Load();
            Assert.True(file.IsUnreadable);
            Assert.Equal(CrashReportingMode.Never, settings.CrashReports);
            Assert.False(CrashReportGate.StartsReporter(settings.CrashReports));
        }
    }
}
