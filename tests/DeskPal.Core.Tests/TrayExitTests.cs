using DeskPal.Core.Integration;

namespace DeskPal.Core.Tests;

public class TrayExitTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    private static string ReadSource(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoRoot(), "src", .. parts]));

    [Fact]
    public async Task ControlPipeServer_Dispose_IsIdempotent_AndStopsAcceptLoop()
    {
        var pipeName = "DeskPal-TrayExit-Test-" + Guid.NewGuid().ToString("N");
        using var server = new ControlPipeServer(
            pipeName,
            (_, _) => Task.FromResult(ControlReply.Done("ok", null)));

        Assert.True(server.Start());

        server.Dispose();
        server.Dispose();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var client = await new NamedPipeConnector().ConnectAsync(pipeName, TimeSpan.FromMilliseconds(200), cts.Token);
        Assert.Null(client);
    }

    [Fact]
    public void AutomationPortalForwarder_Dispose_IsIdempotent()
    {
        var client = new AutomationPortalClient(new NamedPipeConnector(), "DeskPal-Unused-" + Guid.NewGuid().ToString("N"), TimeProvider.System);
        var forwarder = new AutomationPortalForwarder(client, () => false, TimeProvider.System);

        forwarder.Dispose();
        forwarder.Dispose();
    }

    [Fact]
    public void TrayMenuWindow_ExitRow_InvokesExitDirectly_WithoutKeepOpenAmbiguity()
    {
        var text = ReadSource("DeskPal", "TrayMenuWindow.xaml.cs");

        Assert.Contains("Loc.Get(\"Tray_Exit\"), () => _ctx.Exit(), into: ExitRows)", text, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetAutomationId(exitButton, \"TrayExitButton\")", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Tray_Exit\", () => _ctx.Exit(), into: ExitRows, keepOpen: true", text, StringComparison.Ordinal);
        Assert.Contains("FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);", text, StringComparison.Ordinal);
        Assert.Contains("_host.Quit();", text, StringComparison.Ordinal);
    }

    [Fact]
    public void App_Shutdown_ClosesAllWindowsOverlaysTimersListenersAndMutex()
    {
        var text = ReadSource("DeskPal", "App.xaml.cs");

        Assert.Contains("private void ExitApp() => Shutdown(false, []);", text, StringComparison.Ordinal);
        Assert.Contains("if (_shuttingDown) return;", text, StringComparison.Ordinal);
        Assert.Contains("_shuttingDown = true;", text, StringComparison.Ordinal);
        Assert.Contains("HideAllWindows();", text, StringComparison.Ordinal);
        Assert.Contains("_shutdownCts.Cancel();", text, StringComparison.Ordinal);
        Assert.Contains("_tickTimer?.Stop();", text, StringComparison.Ordinal);
        Assert.Contains("_busyTimer?.Stop();", text, StringComparison.Ordinal);
        Assert.Contains("_trayCreator?.Cancel();", text, StringComparison.Ordinal);
        Assert.Contains("_trayRetryTimer?.Stop();", text, StringComparison.Ordinal);
        Assert.Contains("_toastTimer?.Stop();", text, StringComparison.Ordinal);
        Assert.Contains("_anim?.Dispose();", text, StringComparison.Ordinal);
        Assert.Contains("_tray?.Dispose();", text, StringComparison.Ordinal);
        Assert.Contains("_baseIcon?.Dispose();", text, StringComparison.Ordinal);
        Assert.Contains("_icons?.Dispose();", text, StringComparison.Ordinal);
        Assert.Contains("_quick?.QuitPanel();", text, StringComparison.Ordinal);
        Assert.Contains("_menu?.QuitPanel();", text, StringComparison.Ordinal);
        Assert.Contains("_card?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("_pill?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("_debugApprovalCard?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("BloopStage.CloseAll();", text, StringComparison.Ordinal);
        Assert.Contains("TourWindow.CloseOpen();", text, StringComparison.Ordinal);
        Assert.Contains("WhatsNewWindow.CloseOpen();", text, StringComparison.Ordinal);
        Assert.Contains("_keepWindow?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("_wizard?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("_main?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("_settingsWindow?.Quit();", text, StringComparison.Ordinal);
        Assert.Contains("_link?.Dispose();", text, StringComparison.Ordinal);
        Assert.Contains("BloopSounds.Shutdown();", text, StringComparison.Ordinal);
        Assert.Contains("CrashReporting.Shutdown();", text, StringComparison.Ordinal);
        Assert.Contains("ReleaseInstanceMutex();", text, StringComparison.Ordinal);
        Assert.Contains("Environment.ExitCode = 0;", text, StringComparison.Ordinal);
        Assert.Contains("Exit();", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowsAndOverlays_QuitPaths_BypassHideOnClose_AndDismissDialogsAndTimers()
    {
        var main = ReadSource("DeskPal", "MainWindow.cs");
        Assert.Contains("FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);", main, StringComparison.Ordinal);
        Assert.Contains("_home.Dispose();", main, StringComparison.Ordinal);
        Assert.DoesNotContain("_todayPage", main, StringComparison.Ordinal);   // one Today room: the old page is gone
        Assert.Contains("_quit = true;", main, StringComparison.Ordinal);

        var settings = ReadSource("DeskPal", "SettingsWindow.cs");
        Assert.Contains("FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);", settings, StringComparison.Ordinal);
        Assert.Contains("_quit = true;", settings, StringComparison.Ordinal);

        var quick = ReadSource("DeskPal", "QuickPanelWindow.xaml.cs");
        Assert.Contains("_settleTimer.Stop();", quick, StringComparison.Ordinal);
        Assert.Contains("_undoTimer.Stop();", quick, StringComparison.Ordinal);
        Assert.Contains("FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);", quick, StringComparison.Ordinal);

        var keep = ReadSource("DeskPal", "LanguageKeepWindow.cs");
        Assert.Contains("public void Quit()", keep, StringComparison.Ordinal);
        Assert.Contains("_done = true;", keep, StringComparison.Ordinal);
        Assert.Contains("_timer.Stop();", keep, StringComparison.Ordinal);

        var wizard = ReadSource("DeskPal", "WelcomeWizardWindow.cs");
        Assert.Contains("public void Quit()", wizard, StringComparison.Ordinal);
        Assert.Contains("_closeHandled = true;", wizard, StringComparison.Ordinal);
        Assert.Contains("_hero.Stop();", wizard, StringComparison.Ordinal);

        var bloop = ReadSource("DeskPal", "BloopBuddyWindow.cs");
        Assert.Contains("_viewport?.Dispose();", bloop, StringComparison.Ordinal);

        var animator = ReadSource("DeskPal", "TrayAnimator.cs");
        Assert.Contains("public sealed class TrayAnimator : IDisposable", animator, StringComparison.Ordinal);
        Assert.Contains("public void Dispose()", animator, StringComparison.Ordinal);
        Assert.Contains("if (_disposed) return;", animator, StringComparison.Ordinal);
    }

    [Fact]
    public void App_AttachTray_DisposesLateTrayIcon_WhenShuttingDown()
    {
        var text = ReadSource("DeskPal", "App.xaml.cs");
        var attachStart = text.IndexOf("private void AttachTray(TaskbarIcon tray)", StringComparison.Ordinal);
        Assert.True(attachStart >= 0);
        var attachSection = text.Substring(attachStart, Math.Min(600, text.Length - attachStart));

        Assert.Contains("if (_shuttingDown)", attachSection, StringComparison.Ordinal);
        Assert.Contains("tray.Dispose();", attachSection, StringComparison.Ordinal);
    }
}
