using System.Text.RegularExpressions;

namespace DeskPal.Core.Tests;

public class PageLifecycleAuditTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void MainWindow_CachesAllNavigationPages()
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", "MainWindow.cs");
        var text = File.ReadAllText(path);

        // The Today room is built once with the window; Pro and About are cached panels.
        Assert.Contains("_home = new HomePage(ctx)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("TodayPage", text, StringComparison.Ordinal);
        Assert.Contains("_bloopPage ??= new BloopPage(_ctx)", text, StringComparison.Ordinal);
        Assert.Contains("_gardenPage ??= new GardenPage(_ctx)", text, StringComparison.Ordinal);
        Assert.Contains("_aboutPage ??= new AboutPage(_ctx)", text, StringComparison.Ordinal);
        Assert.Contains("_proPage ??= new ProPage(_ctx)", text, StringComparison.Ordinal);
        Assert.Contains("_settingsPage ??= new SettingsPage(", text, StringComparison.Ordinal);
        Assert.Contains("_ => _home", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HomePage.xaml.cs", "_ctx.Hub.Changed")]
    [InlineData("MainPages.cs", "ctx.Hub.Changed")]
    [InlineData("MainPages.cs", "Looks.Changed")]
    [InlineData("MainPages.cs", "Appearance.Applied")]
    [InlineData("MainPages.cs", "Pro.Changed")]
    [InlineData("ProPage.cs", "Pro.Changed")]
    [InlineData("SettingsPage.xaml.cs", "_hub.Changed")]
    [InlineData("SettingsPage.xaml.cs", "Appearance.Applied")]
    [InlineData("CustomisePanel.cs", "Pro.Changed")]
    [InlineData("CustomisePanel.cs", "_ctx.Hub.Changed")]
    [InlineData("WeeklyTrendsView.cs", "Appearance.Applied")]
    public void PagesAndPanels_DetachEverySingletonEventSubscription(string fileName, string eventName)
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", fileName);
        var text = File.ReadAllText(path);
        var escaped = Regex.Escape(eventName);

        var attachCount = Regex.Matches(text, escaped + @"\s*\+=").Count;
        var detachCount = Regex.Matches(text, escaped + @"\s*-=").Count;

        Assert.True(attachCount > 0, $"Expected {eventName} += in {fileName}.");
        Assert.True(detachCount >= attachCount,
            $"Expected every {eventName} += ({attachCount}) in {fileName} to have a matching -= ({detachCount}).");
    }

    [Theory]
    [InlineData("MainWindow.cs", "Pro.Changed")]
    [InlineData("TrayMenuWindow.xaml.cs", "_ctx.Hub.Changed")]
    public void Windows_DetachSingletonEventSubscriptionsOnClose(string fileName, string eventName)
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", fileName);
        var text = File.ReadAllText(path);
        var escaped = Regex.Escape(eventName);

        var attachCount = Regex.Matches(text, escaped + @"\s*\+=").Count;
        var detachCount = Regex.Matches(text, escaped + @"\s*-=").Count;

        Assert.True(attachCount > 0, $"Expected {eventName} += in {fileName}.");
        Assert.True(detachCount >= attachCount,
            $"Expected every {eventName} += ({attachCount}) in {fileName} to have a matching -= ({detachCount}).");
        Assert.Contains("Closed +=", text, StringComparison.Ordinal);
    }
}
