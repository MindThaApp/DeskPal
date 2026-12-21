namespace DeskPal.Core.Tests;

// The --offscreen test and capture mode must be impossible to start against real data.
public class OffscreenModeTests
{
    private static readonly string Temp = Path.Combine(Path.GetTempPath());
    private static readonly string RealRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskPal");
    private static readonly string[] On = ["--offscreen", "--debug-main"];

    private static string Throwaway(string leaf = "deskpal-shots-1") => Path.Combine(Temp, leaf);

    [Fact]
    public void WithoutTheFlag_NothingIsRequested_AndAnyFolderPasses()
    {
        var check = OffscreenMode.Check(["--debug-main"], null, Temp, RealRoot);
        Assert.False(check.Requested);
        Assert.True(check.Allowed);
        Assert.False(OffscreenMode.IsRequested(["--debug-main"]));
        Assert.True(OffscreenMode.IsRequested(["--OFFSCREEN"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoDataFolder_IsRefused(string? dir)
    {
        var check = OffscreenMode.Check(On, dir, Temp, RealRoot);
        Assert.True(check.Requested);
        Assert.False(check.Allowed);
        Assert.Contains(OffscreenMode.DataDirVariable, check.Reason);
    }

    [Fact]
    public void RelativeFolder_IsRefused() =>
        Assert.False(OffscreenMode.Check(On, @"data\test", Temp, RealRoot).Allowed);

    [Fact]
    public void TheRealDataFolder_IsRefused_EvenIfTempIsInsideIt()
    {
        Assert.False(OffscreenMode.Check(On, RealRoot, Temp, RealRoot).Allowed);
        Assert.False(OffscreenMode.Check(On, Path.Combine(RealRoot, "debug"), Temp, RealRoot).Allowed);
        // A temp folder that (oddly) sits under the real root still cannot make the real root a throwaway.
        Assert.False(OffscreenMode.Check(On, Path.Combine(RealRoot, "tmp", "x"), Path.Combine(RealRoot, "tmp"), RealRoot).Allowed);
    }

    [Fact]
    public void TheTempFolderItself_AndFoldersOutsideIt_AreRefused()
    {
        Assert.False(OffscreenMode.Check(On, Temp, Temp, RealRoot).Allowed);
        Assert.False(OffscreenMode.Check(On, Path.GetPathRoot(Temp)!, Temp, RealRoot).Allowed);
        Assert.False(OffscreenMode.Check(On, Path.Combine(Path.GetPathRoot(Temp)!, "Dev", "Projects", "data"), Temp, RealRoot).Allowed);
    }

    [Fact]
    public void DotDotCannotEscapeTheTempFolder() =>
        Assert.False(OffscreenMode.Check(On, Path.Combine(Temp, "x", "..", "..", "elsewhere"), Temp, RealRoot).Allowed);

    [Fact]
    public void AFolderInsideTemp_IsAccepted_CaseInsensitively_WithOrWithoutTrailingSlash()
    {
        Assert.True(OffscreenMode.Check(On, Throwaway(), Temp, RealRoot).Allowed);
        Assert.True(OffscreenMode.Check(On, Throwaway() + Path.DirectorySeparatorChar, Temp, RealRoot).Allowed);
        Assert.True(OffscreenMode.Check(On, Throwaway().ToUpperInvariant(), Temp.ToLowerInvariant(), RealRoot).Allowed);
        Assert.True(OffscreenMode.Check(On, Path.Combine(Temp, "a", "b", "c"), Temp, RealRoot).Allowed);
    }

    [Fact]
    public void SiblingWithTheSamePrefix_IsNotInsideTemp()
    {
        var temp = Path.Combine(Path.GetTempPath(), "tmp");
        Assert.False(OffscreenMode.Check(On, temp + "-other" + Path.DirectorySeparatorChar + "x", temp, RealRoot).Allowed);
    }

    [Fact]
    public void ApplyLook_ForcesSolid_AndAnExplicitTheme()
    {
        var a = new AppearanceSettings();
        OffscreenMode.ApplyLook(a, null);
        Assert.Equal(MaterialChoice.Solid, a.Material);
        Assert.Equal(ThemeChoice.Light, a.Theme);

        OffscreenMode.ApplyLook(a, "dark");
        Assert.Equal(ThemeChoice.Dark, a.Theme);

        a.Theme = ThemeChoice.Dark;
        OffscreenMode.ApplyLook(a, null);
        Assert.Equal(ThemeChoice.Dark, a.Theme);

        a.Material = MaterialChoice.Acrylic;
        OffscreenMode.ApplyLook(a, "Light");
        Assert.Equal(MaterialChoice.Solid, a.Material);
        Assert.Equal(ThemeChoice.Light, a.Theme);
    }

    [Theory]
    [InlineData("1280x800", 1280, 800)]
    [InlineData(" 860X800 ", 860, 800)]
    public void ParseSize_ReadsWidthAndHeight(string text, int w, int h) =>
        Assert.Equal((w, h), OffscreenMode.ParseSize(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1280")]
    [InlineData("axb")]
    [InlineData("10x10")]
    [InlineData("99999x800")]
    public void ParseSize_IgnoresNonsense(string? text) => Assert.Null(OffscreenMode.ParseSize(text));

    [Theory]
    [InlineData("5000")]
    [InlineData("1")]
    public void QuitAfter_IsIgnoredOutsideOffscreenMode(string text) =>
        Assert.Null(OffscreenMode.QuitAfter(false, text));

    [Theory]
    [InlineData("1", 1)]
    [InlineData("2500", 2500)]
    [InlineData(" 8000 ", 8000)]
    [InlineData("3600000", 3600000)]
    public void QuitAfter_ParsesMilliseconds_OnlyInOffscreenMode(string text, int expectedMs) =>
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), OffscreenMode.QuitAfter(true, text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("-100")]
    [InlineData("abc")]
    [InlineData("3600001")]
    [InlineData("999999999999")]
    public void QuitAfter_IgnoresInvalidOrOutOfRangeValues(string? text) =>
        Assert.Null(OffscreenMode.QuitAfter(true, text));

    [Fact]
    public void EachDataFolderGetsItsOwnInstanceName()
    {
        var a = OffscreenMode.InstanceSuffix(Throwaway("a"));
        Assert.NotEqual(a, OffscreenMode.InstanceSuffix(Throwaway("b")));
        Assert.Equal(a, OffscreenMode.InstanceSuffix(Throwaway("A") + Path.DirectorySeparatorChar));
        Assert.StartsWith("-offscreen-", a);
    }

    [Fact]
    public void TheParkingSpot_IsOffEveryMonitorButInsideTheWindowsRange()
    {
        Assert.InRange(OffscreenMode.ParkX, -32768, -20000);
    }

    // The app side: refuse before any data is read, never activate, no tray, no toast, no link to the real Automation Portal.
    [Fact]
    public void TheApp_RefusesEarly_AndNeverActivatesTheParkedWindow()
    {
        var app = TestRepo.ReadApp("App.xaml.cs");
        var refuse = app.IndexOf("Environment.Exit(OffscreenMode.ExitRefused)", StringComparison.Ordinal);
        Assert.True(refuse > 0, "App must exit when --offscreen is refused.");
        Assert.True(refuse < app.IndexOf("AppRestart.AcquireMutex(", StringComparison.Ordinal), "The refusal must come before the single-instance mutex.");
        Assert.True(refuse < app.IndexOf("protected override void OnLaunched", StringComparison.Ordinal), "The refusal must come before any settings are loaded.");

        var main = TestRepo.ReadApp("MainWindow.cs");
        var show = main.IndexOf("public void ShowMain(", StringComparison.Ordinal);
        var showBody = main[show..main.IndexOf("public void Navigate(", show, StringComparison.Ordinal)];
        Assert.Contains("AppData.OffScreen", showBody, StringComparison.Ordinal);
        Assert.Contains("AppWindow.Show(false)", showBody, StringComparison.Ordinal);
        Assert.Contains("WS_EX_NOACTIVATE", main, StringComparison.Ordinal);

        Assert.Contains("if (AppData.OffScreen) return;", app[app.IndexOf("private void StartTrayIconCreation", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Contains("OffscreenGate.Blocked(\"toast\")", app, StringComparison.Ordinal);
        Assert.Contains("if (!AppData.OffScreen)", app, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPopUpFlag_IsIgnoredInOffscreenMode()
    {
        var text = TestRepo.ReadApp("Logger.cs");
        foreach (var flag in new[] { "--debug-eyecue", "--debug-nudge", "--debug-approval", "--debug-crash", "--debug-settings", "--debug-quickpanel", "--debug-traymenu", "--debug-wizard-page=", "--debug-tour=", "--debug-whatsnew" })
        {
            var at = text.IndexOf("\"" + flag, StringComparison.Ordinal);
            Assert.True(at > 0, flag + " not found");
            var line = text[text.LastIndexOf('\n', at)..text.IndexOf('\n', at)];
            Assert.Contains("!OffScreen", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheApp_QuitHook_IsUnreachableOutsideOffscreenMode()
    {
        var core = File.ReadAllText(Path.Combine(TestRepo.Root(), "src", "DeskPal.Core", "OffscreenMode.cs"));
        Assert.Contains("DESKPAL_TEST_QUIT_AFTER_MS", core, StringComparison.Ordinal);

        var logger = TestRepo.ReadApp("Logger.cs");
        Assert.Contains("OffscreenQuitAfter", logger, StringComparison.Ordinal);
        Assert.Contains("OffScreen ? OffscreenMode.QuitAfter(OffScreen, Environment.GetEnvironmentVariable(OffscreenMode.QuitAfterMsVariable)) : null", logger, StringComparison.Ordinal);

        var app = TestRepo.ReadApp("App.xaml.cs");
        Assert.Contains("if (AppData.OffScreen && AppData.OffscreenQuitAfter is { } quitAfter)", app, StringComparison.Ordinal);
        Assert.Contains("ExitApp();", app[app.IndexOf("AppData.OffscreenQuitAfter", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Contains("_testQuitTimer?.Stop();", app, StringComparison.Ordinal);

        foreach (var path in TestRepo.AppSourceFiles())
        {
            var name = Path.GetFileName(path);
            var text = File.ReadAllText(path);
            Assert.DoesNotContain("DESKPAL_TEST_QUIT_AFTER_MS", text, StringComparison.Ordinal);
            if (!string.Equals(name, "Logger.cs", StringComparison.OrdinalIgnoreCase))
                Assert.DoesNotContain("QuitAfterMsVariable", text, StringComparison.Ordinal);
            if (!string.Equals(name, "Logger.cs", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "App.xaml.cs", StringComparison.OrdinalIgnoreCase))
                Assert.DoesNotContain("OffscreenQuitAfter", text, StringComparison.Ordinal);
        }
    }
}
