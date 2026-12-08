using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

namespace DeskPal.Flyout.Tests;

public sealed class UiSmokeLockFixture : IDisposable
{
    private const string UiSmokeLockName = @"Global\PortalMarathonUiSmokeLock";
    private readonly Thread? _staThread;
    private readonly BlockingCollection<(Action Work, TaskCompletionSource Done)>? _queue;
    private readonly ManualResetEventSlim? _ready;
    private Exception? _initError;

    public UiSmokeLockFixture()
    {
        if (!OwnerAwayFlagExists()) return;

        _queue = new BlockingCollection<(Action, TaskCompletionSource)>();
        _ready = new ManualResetEventSlim(false);
        _staThread = new Thread(RunLoop) { IsBackground = true };
        _staThread.SetApartmentState(ApartmentState.STA);
        _staThread.Start();
        _ready.Wait();
        if (_initError is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(_initError).Throw();
    }

    public void Run(Action action)
    {
        if (_queue is null) return;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add((action, tcs));
        tcs.Task.GetAwaiter().GetResult();
    }

    private void RunLoop()
    {
        var waitSeconds = int.TryParse(Environment.GetEnvironmentVariable("DESKPAL_UI_LOCK_WAIT_SECONDS"), out var s) && s > 0
            ? s
            : 1500;
        using var uiLock = new Mutex(false, UiSmokeLockName);
        var acquired = false;
        try
        {
            try { acquired = uiLock.WaitOne(TimeSpan.FromSeconds(waitSeconds)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired)
                throw new TimeoutException($"Timed out waiting for {UiSmokeLockName}.");
            var holdWatchdog = Stopwatch.StartNew();
            _ready!.Set();

            foreach (var (work, tcs) in _queue!.GetConsumingEnumerable())
            {
                try
                {
                    work();
                    if (holdWatchdog.Elapsed > TimeSpan.FromSeconds(180))
                        throw new TimeoutException($"UIA smoke suite exceeded 180s lock-hold watchdog ({holdWatchdog.Elapsed.TotalSeconds:F1}s).");
                    tcs.SetResult();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }
        }
        catch (Exception ex)
        {
            _initError = ex;
            _ready!.Set();
        }
        finally
        {
            if (acquired)
            {
                try { uiLock.ReleaseMutex(); } catch { }
            }
        }
    }

    public void Dispose()
    {
        if (_queue is null) return;
        _queue.CompleteAdding();
        _staThread?.Join(TimeSpan.FromSeconds(10));
        _queue.Dispose();
        _ready?.Dispose();
    }

    internal static bool OwnerAwayFlagExists()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var docs = Path.Combine(dir.FullName, "docs");
            if (Directory.Exists(docs) && Directory.EnumerateFiles(docs, "owner-away.flag", SearchOption.AllDirectories).Any())
                return true;
            dir = dir.Parent;
        }
        return false;
    }
}

public class FlyoutAuditTests(UiSmokeLockFixture smokeLock) : IClassFixture<UiSmokeLockFixture>
{

    [Fact]
    public void QuickPanel_InsideClickPreserved_OutsideActivationDismisses_ZeroGhostWindows()
    {
        RunIfOwnerAway(() =>
        {
            var exe = FindDeskPalExe();
            using var tempDir = new TempDataDir();
            using var proc = LaunchDeskPal(exe, "--debug-quickpanel", tempDir.Path);
            Window? outsideWindow = null;

            try
            {
                var quickHwnd = WaitForFlyoutWindow(proc.Id, requireInteractiveButton: true, TimeSpan.FromSeconds(12));
                Assert.NotEqual(IntPtr.Zero, quickHwnd);

                // Click/invoke EditButton (inside interactive control): enters edit mode -> stays open;
                // invoke again -> exits edit mode -> still stays open.
                var rootEl = AutomationElement.FromHandle(quickHwnd);
                var editBtn = WaitForChildByAutomationId(rootEl, "EditButton", TimeSpan.FromSeconds(3));
                Assert.NotNull(editBtn);
                InvokeElement(editBtn!);
                Thread.Sleep(350);
                Assert.True(IsWindowVisible(quickHwnd), "QuickPanel closed when entering edit mode via inside click.");

                editBtn = WaitForChildByAutomationId(rootEl, "EditButton", TimeSpan.FromSeconds(2));
                Assert.NotNull(editBtn);
                InvokeElement(editBtn!);
                Thread.Sleep(250);
                Assert.True(IsWindowVisible(quickHwnd), "QuickPanel closed when exiting edit mode via inside click.");

                // Activate another window -> QuickPanel must light-dismiss and leave zero visible top-level HWNDs.
                outsideWindow = new Window
                {
                    Title = "DeskPalFlyoutOutsideActivator",
                    Width = 200,
                    Height = 120,
                    Left = -3200,
                    Top = 100,
                    ShowActivated = true,
                };
                outsideWindow.Show();
                var outsideHwnd = new WindowInteropHelper(outsideWindow).Handle;
                Assert.NotEqual(IntPtr.Zero, outsideHwnd);
                ForceActivate(outsideHwnd);
                if (GetForegroundWindow() != outsideHwnd)
                {
                    // When the host workstation is locked (LogonUI active), Windows blocks SetForegroundWindow;
                    // deliver the equivalent Win32 WM_ACTIVATE activation/deactivation transition directly to the HWND.
                    PostMessageW(quickHwnd, WmActivate, new IntPtr(WaActive), IntPtr.Zero);
                    Thread.Sleep(50);
                    PostMessageW(quickHwnd, WmActivate, new IntPtr(WaInactive), outsideHwnd);
                }

                var remaining = WaitForZeroVisibleTopLevelWindows(proc.Id, TimeSpan.FromSeconds(5));
                Assert.Empty(remaining);
                Assert.Empty(FindUiaTopLevelWindows(proc.Id));
            }
            finally
            {
                outsideWindow?.Close();
                StopProcessCleanly(proc);
            }
        });
    }

    [Fact]
    public void TrayMenu_InsideExpanderPreserved_EscapeDismisses_ZeroGhostWindows()
    {
        RunIfOwnerAway(() =>
        {
            var exe = FindDeskPalExe();
            using var tempDir = new TempDataDir();
            using var proc = LaunchDeskPal(exe, "--debug-traymenu", tempDir.Path);

            try
            {
                var menuHwnd = WaitForFlyoutWindow(proc.Id, requireInteractiveButton: true, TimeSpan.FromSeconds(12));
                Assert.NotEqual(IntPtr.Zero, menuHwnd);

                // Row index 2 among visible buttons is the Pause expander (keepOpen: true): invoking it must keep TrayMenu open.
                var rootEl = AutomationElement.FromHandle(menuHwnd);
                var buttons = rootEl.FindAll(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                var visibleButtons = new List<AutomationElement>();
                for (var i = 0; i < buttons.Count; i++)
                {
                    if (!buttons[i].Current.IsOffscreen && buttons[i].Current.IsEnabled)
                        visibleButtons.Add(buttons[i]);
                }
                Assert.True(visibleButtons.Count >= 3, $"Expected >= 3 visible buttons in TrayMenu, found {visibleButtons.Count}.");
                InvokeElement(visibleButtons[2]);
                Thread.Sleep(300);
                Assert.True(IsWindowVisible(menuHwnd), "TrayMenu closed on keepOpen expander click.");

                // Ensure menuHwnd has focus and send Esc -> must dismiss with zero visible top-level HWNDs.
                ForceActivate(menuHwnd);
                Thread.Sleep(100);
                if (GetForegroundWindow() == menuHwnd)
                    SendEscapeKey();
                else
                    PostMessageW(menuHwnd, WmKeyDown, new IntPtr(VkEscape), IntPtr.Zero);

                var remaining = WaitForZeroVisibleTopLevelWindows(proc.Id, TimeSpan.FromSeconds(4));
                Assert.Empty(remaining);
                Assert.Empty(FindUiaTopLevelWindows(proc.Id));
            }
            finally
            {
                StopProcessCleanly(proc);
            }
        });
    }

    [Fact]
    public void TrayExit_ClosesMainWindowWithDialogQuickPanelAndEyePill_ZeroExitCodeAndZeroLeftoverProcs()
    {
        RunIfOwnerAway(() =>
        {
            var exe = FindDeskPalExe();
            using var tempDir = new TempDataDir();
            using var proc = LaunchDeskPal(
                exe,
                "--debug-main --debug-quickpanel --debug-eyecue --debug-gesture=none",
                tempDir.Path,
                winPos: (-6000, 100));

            try
            {
                var mainHwnd = WaitForWindowWithAutomationId(proc.Id, "MainNavSearch", TimeSpan.FromSeconds(15));
                Assert.NotEqual(IntPtr.Zero, mainHwnd);

                var quickHwnd = WaitForWindowWithAutomationId(proc.Id, "EditButton", TimeSpan.FromSeconds(15));
                Assert.NotEqual(IntPtr.Zero, quickHwnd);
                Assert.NotEqual(mainHwnd, quickHwnd);

                var pillHwnd = WaitForWindowWithAutomationId(proc.Id, "Bar", TimeSpan.FromSeconds(15));
                Assert.NotEqual(IntPtr.Zero, pillHwnd);
                Assert.NotEqual(mainHwnd, pillHwnd);
                Assert.NotEqual(quickHwnd, pillHwnd);

                Assert.True(IsWindowVisible(mainHwnd), "MainWindow should be open simultaneously.");
                Assert.True(IsWindowVisible(quickHwnd), "QuickPanelWindow should be open simultaneously.");
                Assert.True(IsWindowVisible(pillHwnd), "EyeCuePillWindow should be open simultaneously.");

                // Open CommandPaletteDialog (ContentDialog) inside MainWindow so MainWindow holds an active modal dialog.
                var mainRoot = AutomationElement.FromHandle(mainHwnd);
                var showPaletteMsg = RegisterWindowMessageW("DeskPal.Debug.ShowCommandPalette");
                Assert.NotEqual(0u, showPaletteMsg);
                Assert.True(PostMessageW(mainHwnd, showPaletteMsg, IntPtr.Zero, IntPtr.Zero));
                var paletteBox = WaitForChildByAutomationId(mainRoot, "CommandPaletteSearchBox", TimeSpan.FromSeconds(5));
                Assert.NotNull(paletteBox);

                // Open TrayMenuWindow via the debug-only window message and click Exit via UIA.
                var showMenuMsg = RegisterWindowMessageW("DeskPal.Debug.ShowTrayMenu");
                Assert.NotEqual(0u, showMenuMsg);
                Assert.True(PostMessageW(mainHwnd, showMenuMsg, IntPtr.Zero, IntPtr.Zero));

                var menuHwnd = WaitForWindowWithAutomationId(proc.Id, "TrayExitButton", TimeSpan.FromSeconds(10));
                Assert.NotEqual(IntPtr.Zero, menuHwnd);

                var menuRoot = AutomationElement.FromHandle(menuHwnd);
                var exitButton = WaitForChildByAutomationId(menuRoot, "TrayExitButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(exitButton);
                Assert.Equal("Exit", exitButton!.Current.Name);
                InvokeElement(exitButton);

                var exited = proc.WaitForExit(15_000);
                Assert.True(exited, "DeskPal process did not exit within 15s after invoking tray Exit.");
                Assert.Equal(0, proc.ExitCode);

                var remainingWindows = WaitForZeroVisibleTopLevelWindows(proc.Id, TimeSpan.FromSeconds(5));
                Assert.Empty(remainingWindows);
                Assert.Empty(FindUiaTopLevelWindows(proc.Id));
                Assert.Equal(0, CountRunningProcessesById(proc.Id));
            }
            finally
            {
                StopProcessCleanly(proc);
            }
        });
    }

    [Fact]
    public void MainWindow_StatusAndEmptyStateActionButtons_HaveUiaNamesHelpTextAndKeyboardTabReachability()
    {
        RunIfOwnerAway(() =>
        {
            var exe = FindDeskPalExe();
            using var tempDir = new TempDataDir(discoverTipSeen: false);
            using var proc = LaunchDeskPal(
                exe,
                "--debug-main --debug-gesture=none",
                tempDir.Path,
                winPos: (-6000, 100));

            try
            {
                var mainHwnd = WaitForWindowWithAutomationId(proc.Id, "MainNavHome", TimeSpan.FromSeconds(15));
                Assert.NotEqual(IntPtr.Zero, mainHwnd);
                var mainRoot = AutomationElement.FromHandle(mainHwnd);

                // 1. HomePage: TipBar Search action button + Pause/NextUp Resume action button.
                var tipSearch = WaitForChildByAutomationId(mainRoot, "HomeTipBarSearchButton", TimeSpan.FromSeconds(8));
                Assert.NotNull(tipSearch);
                AssertActionButtonAccessible(tipSearch!, "HomeTipBarSearchButton");

                var pauseBtn = WaitForChildByAutomationId(mainRoot, "PauseButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(pauseBtn);
                AssertActionButtonAccessible(pauseBtn!, "PauseButton");
                InvokeElement(pauseBtn!);

                var nextUpResume = WaitForChildByAutomationId(mainRoot, "HomeNextUpResumeButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(nextUpResume);
                AssertActionButtonAccessible(nextUpResume!, "HomeNextUpResumeButton");
                InvokeElement(nextUpResume!);
                Assert.True(WaitForChildGoneByAutomationId(mainRoot, "HomeNextUpResumeButton", TimeSpan.FromSeconds(5)),
                    "HomeNextUpResumeButton should collapse once reminders are resumed.");

                // 2. TodayPage + WeeklyTrendsView empty state: all mentioned actions present with UIA + Tab reachability.
                SelectNavItem(mainRoot, "MainNavToday");
                var todayStretch = WaitForChildByAutomationId(mainRoot, "TodayEmptyStretchButton", TimeSpan.FromSeconds(8));
                Assert.NotNull(todayStretch);
                AssertActionButtonAccessible(todayStretch!, "TodayEmptyStretchButton");

                var trendsStretch = WaitForChildByAutomationId(mainRoot, "TrendsEmptyStretchButton", TimeSpan.FromSeconds(5));
                var trendsEye = WaitForChildByAutomationId(mainRoot, "TrendsEmptyEyeButton", TimeSpan.FromSeconds(5));
                var trendsWater = WaitForChildByAutomationId(mainRoot, "TrendsEmptyWaterButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(trendsStretch);
                Assert.NotNull(trendsEye);
                Assert.NotNull(trendsWater);
                AssertActionButtonAccessible(trendsStretch!, "TrendsEmptyStretchButton");
                AssertActionButtonAccessible(trendsEye!, "TrendsEmptyEyeButton");
                AssertActionButtonAccessible(trendsWater!, "TrendsEmptyWaterButton");

                InvokeElement(trendsWater!);
                Assert.True(WaitForChildGoneByAutomationId(mainRoot, "TrendsEmptyWaterButton", TimeSpan.FromSeconds(5)),
                    "Trends empty state should transition to trend view after logging water.");

                // 3. GardenPage action buttons.
                SelectNavItem(mainRoot, "MainNavGarden");
                var gardenStretch = WaitForChildByAutomationId(mainRoot, "GardenStretchButton", TimeSpan.FromSeconds(8));
                var gardenToday = WaitForChildByAutomationId(mainRoot, "GardenTodayButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(gardenStretch);
                Assert.NotNull(gardenToday);
                AssertActionButtonAccessible(gardenStretch!, "GardenStretchButton");
                AssertActionButtonAccessible(gardenToday!, "GardenTodayButton");

                // 4. ProPage: buttons + unpackaged Store error InfoBar with "Get from Microsoft Store" action button.
                SelectNavItem(mainRoot, "MainNavPro");
                var proTry = WaitForChildByAutomationId(mainRoot, "ProTryButton", TimeSpan.FromSeconds(8));
                var proBuy = WaitForChildByAutomationId(mainRoot, "ProBuyButton", TimeSpan.FromSeconds(5));
                var proRestore = WaitForChildByAutomationId(mainRoot, "ProRestoreButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(proTry);
                Assert.NotNull(proBuy);
                Assert.NotNull(proRestore);
                AssertActionButtonAccessible(proTry!, "ProTryButton");
                AssertActionButtonAccessible(proBuy!, "ProBuyButton");
                AssertActionButtonAccessible(proRestore!, "ProRestoreButton");

                InvokeElement(proBuy!);
                var proMsgAction = WaitForChildByAutomationId(mainRoot, "ProMessageActionButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(proMsgAction);
                AssertActionButtonAccessible(proMsgAction!, "ProMessageActionButton");

                // 5. SettingsPage: Automation Portal link, Tour, Export/Import, and Search no-match Clear button.
                SelectNavItem(mainRoot, "MainNavSettings");
                var portalLink = WaitForChildByAutomationId(mainRoot, "SettingsAutomationPortalLink", TimeSpan.FromSeconds(10));
                Assert.NotNull(portalLink);
                AssertActionButtonAccessible(portalLink!, "SettingsAutomationPortalLink");

                var tourBtn = WaitForChildByAutomationId(mainRoot, "SettingsTourButton", TimeSpan.FromSeconds(5));
                var proOpenBtn = WaitForChildByAutomationId(mainRoot, "SettingsProOpenButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(tourBtn);
                Assert.NotNull(proOpenBtn);
                AssertActionButtonAccessible(tourBtn!, "SettingsTourButton");
                AssertActionButtonAccessible(proOpenBtn!, "SettingsProOpenButton");

                var searchBox = WaitForChildByAutomationId(mainRoot, "SettingsSearchBox", TimeSpan.FromSeconds(5));
                Assert.NotNull(searchBox);
                SetTextBoxValue(searchBox!, "zzznomatch999");

                var clearSearch = WaitForChildByAutomationId(mainRoot, "SettingsClearSearchButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(clearSearch);
                AssertActionButtonAccessible(clearSearch!, "SettingsClearSearchButton");
                InvokeElement(clearSearch!);
                Assert.True(WaitForChildGoneByAutomationId(mainRoot, "SettingsClearSearchButton", TimeSpan.FromSeconds(5)),
                    "SettingsClearSearchButton should collapse after clearing search.");
            }
            finally
            {
                StopProcessCleanly(proc);
                Assert.Equal(0, CountRunningProcessesById(proc.Id));
            }
        });
    }

    [Fact]
    public void QuickPanel_PausedStatusAction_HasUiaAndResumes()
    {
        RunIfOwnerAway(() =>
        {
            var exe = FindDeskPalExe();
            var until = DateTimeOffset.UtcNow.AddMinutes(30).ToString("O");
            var stateJson = "{\"Holds\":[{\"Source\":\"manual\",\"Reason\":\"Paused\",\"Until\":\"" + until + "\",\"Seated\":false}],\"Ui\":{\"FirstRunShown\":true,\"DiscoverTipSeen\":true,\"WhatsNewSeen\":\"1.3.4\"}}";
            using var tempDir = new TempDataDir(stateJson: stateJson);
            using var proc = LaunchDeskPal(
                exe,
                "--debug-quickpanel --debug-gesture=none",
                tempDir.Path,
                winPos: (-6000, 100));

            try
            {
                var quickHwnd = WaitForWindowWithAutomationId(proc.Id, "QuickStatusActionButton", TimeSpan.FromSeconds(15));
                Assert.NotEqual(IntPtr.Zero, quickHwnd);
                var quickRoot = AutomationElement.FromHandle(quickHwnd);

                var statusAction = WaitForChildByAutomationId(quickRoot, "QuickStatusActionButton", TimeSpan.FromSeconds(5));
                Assert.NotNull(statusAction);
                AssertActionButtonAccessible(statusAction!, "QuickStatusActionButton");

                InvokeElement(statusAction!);
                Assert.True(WaitForChildGoneByAutomationId(quickRoot, "QuickStatusActionButton", TimeSpan.FromSeconds(5)),
                    "QuickStatusActionButton (Resume) should collapse once reminders are resumed.");
            }
            finally
            {
                StopProcessCleanly(proc);
                Assert.Equal(0, CountRunningProcessesById(proc.Id));
            }
        });
    }

    private static void AssertActionButtonAccessible(AutomationElement element, string label)
    {
        Assert.True(element.Current.IsEnabled, $"{label} should be enabled.");
        Assert.True(element.Current.IsKeyboardFocusable, $"{label} should be keyboard Tab reachable (IsKeyboardFocusable).");
        Assert.False(string.IsNullOrWhiteSpace(element.Current.Name), $"{label} must expose a non-empty UIA Name.");
        Assert.False(string.IsNullOrWhiteSpace(element.Current.HelpText), $"{label} must expose a non-empty UIA HelpText.");
        Assert.True(element.TryGetCurrentPattern(InvokePattern.Pattern, out _), $"{label} must support InvokePattern.");
    }

    private static void SelectNavItem(AutomationElement mainRoot, string automationId)
    {
        var item = WaitForChildByAutomationId(mainRoot, automationId, TimeSpan.FromSeconds(8));
        Assert.NotNull(item);
        if (item!.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selObj) && selObj is SelectionItemPattern sel)
        {
            sel.Select();
            return;
        }
        InvokeElement(item);
    }

    private static void SetTextBoxValue(AutomationElement container, string text)
    {
        var edit = container.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)) ?? container;
        if (edit.TryGetCurrentPattern(ValuePattern.Pattern, out var valObj) && valObj is ValuePattern val)
        {
            val.SetValue(text);
            return;
        }
        throw new InvalidOperationException($"Element '{container.Current.AutomationId}' does not support ValuePattern.");
    }

    private static bool WaitForChildGoneByAutomationId(AutomationElement root, string automationId, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            try
            {
                var found = root.FindFirst(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
                if (found is null) return true;
            }
            catch { return true; }
            Thread.Sleep(75);
        }
        return false;
    }

    private void RunIfOwnerAway(Action action) => smokeLock.Run(action);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found.");
    }

    private static string FindDeskPalExe()
    {
        var root = RepoRoot();
        var release = Path.Combine(root, "src", "DeskPal", "bin", "x64", "Release", "net10.0-windows10.0.19041.0", "win-x64", "DeskPal.exe");
        if (File.Exists(release)) return release;
        var debug = Path.Combine(root, "src", "DeskPal", "bin", "x64", "Debug", "net10.0-windows10.0.19041.0", "win-x64", "DeskPal.exe");
        if (File.Exists(debug)) return debug;
        throw new FileNotFoundException("Built DeskPal.exe not found in Release or Debug x64 output.", release);
    }

    private static Process LaunchDeskPal(string exe, string arg, string dataDir, (int X, int Y)? winPos = null)
    {
        var psi = new ProcessStartInfo(exe, arg)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        psi.Environment["DESKPAL_DEBUG_DATA_DIR"] = dataDir;
        if (winPos is { } pos)
            psi.Environment["DESKPAL_DEBUG_WINPOS"] = $"{pos.X},{pos.Y}";
        return Process.Start(psi) ?? throw new InvalidOperationException("Failed to start DeskPal.");
    }

    private static int CountRunningProcessesById(int pid)
    {
        foreach (var p in Process.GetProcessesByName("DeskPal"))
        {
            using (p)
            {
                if (p.Id == pid) return 1;
            }
        }
        return 0;
    }

    private static IntPtr WaitForWindowWithAutomationId(int pid, string automationId, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            foreach (var (hwnd, _) in GetVisibleTopLevelWindows(pid))
            {
                try
                {
                    var el = AutomationElement.FromHandle(hwnd);
                    var found = el.FindFirst(
                        TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
                    if (found is not null) return hwnd;
                }
                catch { }
            }
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }

    private static void StopProcessCleanly(Process proc)
    {
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
            }
        }
        catch { }
    }

    private static IntPtr WaitForFlyoutWindow(int pid, bool requireInteractiveButton, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            foreach (var (hwnd, _) in GetVisibleTopLevelWindows(pid))
            {
                if (!requireInteractiveButton) return hwnd;
                try
                {
                    var el = AutomationElement.FromHandle(hwnd);
                    var hasInteractive = el.FindFirst(
                        TreeScope.Descendants,
                        new OrCondition(
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink)));
                    if (hasInteractive is not null) return hwnd;
                }
                catch { }
            }
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }

    private static AutomationElement? WaitForChildByAutomationId(AutomationElement root, string automationId, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            try
            {
                var found = root.FindFirst(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
                if (found is not null) return found;
            }
            catch { }
            Thread.Sleep(75);
        }
        return null;
    }

    private static void InvokeElement(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern) && pattern is InvokePattern invoke)
        {
            invoke.Invoke();
            return;
        }
        throw new InvalidOperationException($"Element '{element.Current.AutomationId}' does not support InvokePattern.");
    }

    private static List<string> WaitForZeroVisibleTopLevelWindows(int pid, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        List<string> last = [];
        while (sw.Elapsed < timeout)
        {
            last = GetVisibleTopLevelWindows(pid).Select(w => $"0x{w.Hwnd:X} ({w.Class})").ToList();
            if (last.Count == 0) return last;
            Thread.Sleep(100);
        }
        return last;
    }

    private static bool IsOsInputHelperClass(string className) =>
        className is "IME" or "MSCTFIME UI" or "UAC_InputIndicatorOverlayWnd" or "UAC Input Indicator";

    private static List<(IntPtr Hwnd, string Class)> GetVisibleTopLevelWindows(int pid)
    {
        var list = new List<(IntPtr, string)>();
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var ownerPid);
            if (ownerPid == pid && IsWindowVisible(hwnd))
            {
                var sb = new StringBuilder(128);
                _ = GetClassNameW(hwnd, sb, sb.Capacity);
                var cls = sb.ToString();
                if (!IsOsInputHelperClass(cls))
                    list.Add((hwnd, cls));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static List<string> FindUiaTopLevelWindows(int pid)
    {
        var found = AutomationElement.RootElement.FindAll(
            TreeScope.Children,
            new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
        var list = new List<string>();
        for (var i = 0; i < found.Count; i++)
        {
            try
            {
                var el = found[i];
                var cls = el.Current.ClassName;
                if (IsOsInputHelperClass(cls)) continue;
                var hwnd = new IntPtr(el.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero || IsWindowVisible(hwnd))
                    list.Add($"{cls} (0x{hwnd:X})");
            }
            catch { }
        }
        return list;
    }

    private static void ForceActivate(IntPtr hwnd)
    {
        _ = AllowSetForegroundWindow(unchecked((uint)-1));
        _ = BringWindowToTop(hwnd);
        _ = SetForegroundWindow(hwnd);
    }

    private static void SendEscapeKey()
    {
        var inputs = new INPUT[2];
        inputs[0] = new INPUT
        {
            type = 1, // INPUT_KEYBOARD
            u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x1B, dwFlags = 0 } },
        };
        inputs[1] = new INPUT
        {
            type = 1,
            u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x1B, dwFlags = 2 /* KEYEVENTF_KEYUP */ } },
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private sealed class TempDataDir : IDisposable
    {
        public string Path { get; }

        public TempDataDir(bool discoverTipSeen = true, string settingsJson = """{"CrashReports":"Never"}""", string? stateJson = null)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "deskpal-flyout-audit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
            File.WriteAllText(
                System.IO.Path.Combine(Path, "settings.json"),
                settingsJson);
            var tipFlag = discoverTipSeen ? "true" : "false";
            File.WriteAllText(
                System.IO.Path.Combine(Path, "state.json"),
                stateJson ?? ("{\"Ui\":{\"FirstRunShown\":true,\"DiscoverTipSeen\":" + tipFlag + ",\"WhatsNewSeen\":\"1.3.4\"}}"));
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch { }
        }
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    private const uint WmActivate = 0x0006;
    private const uint WmKeyDown = 0x0100;
    private const int WaInactive = 0;
    private const int WaActive = 1;
    private const int VkEscape = 0x1B;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
