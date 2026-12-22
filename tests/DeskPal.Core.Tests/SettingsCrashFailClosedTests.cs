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

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var blocked = file.Load();
            Assert.True(file.IsUnreadable);
            Assert.Equal(CrashReportingMode.Never, blocked.CrashReports);
            Assert.False(CrashReportGate.StartsReporter(blocked.CrashReports));
            Assert.Null(file.TryLoadAgain());
        }

        var reloaded = file.TryLoadAgain();
        Assert.NotNull(reloaded);
        Assert.False(file.IsUnreadable);
        Assert.Equal(CrashReportingMode.Always, reloaded!.CrashReports);
        Assert.True(CrashReportGate.StartsReporter(reloaded.CrashReports));
    }

    [Fact]
    public void LockedSettingsFile_WithOptOut_StaysOffAfterUnlock()
    {
        File.WriteAllText(SettingsPath, """{ "SettingsVersion": 4, "CrashReports": "Never" }""");
        var file = NewSettingsFile();

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var blocked = file.Load();
            Assert.Equal(CrashReportingMode.Never, blocked.CrashReports);
        }

        var reloaded = file.TryLoadAgain();
        Assert.NotNull(reloaded);
        Assert.Equal(CrashReportingMode.Never, reloaded!.CrashReports);
        Assert.False(CrashReportGate.StartsReporter(reloaded.CrashReports));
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
