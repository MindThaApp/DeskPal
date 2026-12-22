using System.Text.RegularExpressions;

namespace DeskPal.Core.Tests;

/// <summary>
/// A tooltip that is still open when a window closes (Tab to a button, then Alt+F4) ends the process with an access
/// violation in Microsoft.UI.Xaml.dll while XAML shuts down. Tooltip popups are not light-dismiss, so closing popups is
/// not enough: every window must close its open tooltips in its last closing steps, through the one shared helper.
/// </summary>
public sealed class CloseWithOpenToolTipTests
{
    private const string Call = "FlyoutWindowTeardown.CloseToolTipsWhenClosing(this);";

    [Fact]
    public void SharedHelper_ClosesOpenToolTips_InTheClosingAndClosedSteps()
    {
        var source = TestRepo.ReadApp(Path.Combine("Shell", "Flyouts", "FlyoutWindowTeardown.cs"));

        var close = Body(source, "public static void CloseOpenToolTips(");
        Assert.Contains("GetOpenPopupsForXamlRoot", close, StringComparison.Ordinal);
        Assert.Contains("is ToolTip", close, StringComparison.Ordinal);
        Assert.Contains("IsOpen = false", close, StringComparison.Ordinal);

        var hook = Body(source, "public static void CloseToolTipsWhenClosing(");
        Assert.Contains("AppWindow.Closing +=", hook, StringComparison.Ordinal);
        Assert.Contains("window.Closed +=", hook, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(hook, @"CloseOpenToolTips\(window\.Content\?\.XamlRoot\)").Count);
        // It only adds a listener: it never cancels or changes how the window closes.
        Assert.DoesNotContain("Cancel", hook, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWindowClass_ReachesTheSharedHelper()
    {
        var windows = new List<(string File, string Name, string Base, string Text)>();
        foreach (var path in TestRepo.AppSourceFiles().Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            var text = File.ReadAllText(path);
            foreach (Match m in Regex.Matches(text, @"class\s+(?<name>\w+)\s*:\s*(?<base>(?:[\w.]+\.)?(?:Window|LightDismissWindow))\b"))
                windows.Add((Path.GetFileName(path), m.Groups["name"].Value, m.Groups["base"].Value.Split('.')[^1], text));
        }

        // The windows known today: a new one must show up here only through this scan, and reach the helper.
        var names = windows.Select(w => w.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var expected in new[] { "ApprovalCardWindow", "BloopBuddyWindow", "EyeCuePillWindow", "LanguageKeepWindow", "MainWindow", "NudgeCardWindow", "SettingsWindow",
                     "LightDismissWindow", "QuickPanelWindow", "TourWindow", "TrayMenuWindow", "WelcomeWizardWindow", "WhatsNewWindow" })
            Assert.Contains(expected, names);

        foreach (var (file, name, baseType, text) in windows)
        {
            // A flyout window gets it from LightDismissWindow, whose constructor calls it.
            if (baseType == "LightDismissWindow" && name != "LightDismissWindow") continue;
            Assert.True(text.Contains(Call, StringComparison.Ordinal), $"{name} ({file}) does not call {Call}");
        }

        Assert.Contains("public LightDismissWindow()", TestRepo.ReadApp(Path.Combine("Shell", "Flyouts", "LightDismissWindow.cs")), StringComparison.Ordinal);
    }

    private static string Body(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "Missing: " + signature);
        var end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        return source[start..end];
    }
}
