using System.Text;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

/// <summary>
/// Text in the settings file that is no valid text: half an escaped character, or a byte that is not UTF-8. A start always goes on, the
/// file's content is kept, and crash reports stay off when they were off.
/// </summary>
public sealed class SettingsBrokenTextTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-brokentext-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsBrokenTextTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static TheoryData<string> BrokenText => ["\\uD800", "\u00FF"];

    // Latin-1 writes one byte for each character, so U+00FF becomes a byte that UTF-8 does not know.
    private byte[] Write(string json)
    {
        var bytes = Encoding.Latin1.GetBytes(json);
        File.WriteAllBytes(SettingsPath, bytes);
        return bytes;
    }

    private void AssertKept(byte[] bytes) => Assert.Contains(Directory.GetFiles(_dir), f => File.ReadAllBytes(f).AsSpan().SequenceEqual(bytes));

    [Theory]
    [MemberData(nameof(BrokenText))]
    public void TheVersionIsFoundAfterABrokenName(string broken)
    {
        Write($$"""{"z{{broken}}":1,"SettingsVersion":7}""");
        Assert.True(SettingsFile.TryReadVersion(SettingsPath, "SettingsVersion", out var version));
        Assert.Equal(7, version);
    }

    [Theory]
    [MemberData(nameof(BrokenText))]
    public void AFileFromANewerVersionWithABrokenNameIsNotWrittenOver(string broken)
    {
        var bytes = Write($$"""{"z{{broken}}":1,"SettingsVersion":{{DeskPalSettings.CurrentVersion + 1}},"CrashReports":"Never"}""");
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        var live = file.Load();
        Assert.True(file.IsNewerVersion);
        Assert.Equal(CrashReportingMode.Never, live.CrashReports);
        file.Save(live);
        Assert.Equal(bytes, File.ReadAllBytes(SettingsPath));
    }

    [Theory]
    [MemberData(nameof(BrokenText))]
    public void AStartWithABrokenNameGoesOnAndCrashReportsStayOff(string broken)
    {
        var bytes = Write($$"""{"z{{broken}}":1,"SettingsVersion":{{DeskPalSettings.CurrentVersion}},"CrashReports":"Never"}""");
        Assert.Equal(CrashReportingMode.Never, new SettingsFile(SettingsPath, TimeProvider.System).Load().CrashReports);
        AssertKept(bytes);
    }

    [Theory]
    [MemberData(nameof(BrokenText))]
    public void AStartWithABrokenValueGoesOnAndCrashReportsStayOff(string broken)
    {
        var bytes = Write($$"""{"SettingsVersion":{{DeskPalSettings.CurrentVersion}},"Language":"d{{broken}}","CrashReports":"Never"}""");
        Assert.Equal(CrashReportingMode.Never, new SettingsFile(SettingsPath, TimeProvider.System).Load().CrashReports);
        AssertKept(bytes);
    }

    [Theory]
    [MemberData(nameof(BrokenText))]
    public void ACrashReportChoiceWithBrokenTextCountsAsOff(string broken)
    {
        var bytes = Write($$"""{"SettingsVersion":{{DeskPalSettings.CurrentVersion}},"CrashReports":"Always{{broken}}"}""");
        var live = new SettingsFile(SettingsPath, TimeProvider.System).Load();
        Assert.Equal(CrashReportingMode.Never, live.CrashReports);
        Assert.NotEqual(CrashChoiceGap.None, live.CrashChoiceGap);
        AssertKept(bytes);
    }
}
