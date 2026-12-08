using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

namespace DeskPal.Flyout.Tests;

public class FlyoutAuditTests
{
    private const string UiSmokeLockName = @"Global\PortalMarathonUiSmokeLock";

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

    private static void RunIfOwnerAway(Action action)
    {
        if (!OwnerAwayFlagExists())
            return;

        Exception? threadEx = null;
        var waitSeconds = int.TryParse(Environment.GetEnvironmentVariable("DESKPAL_UI_LOCK_WAIT_SECONDS"), out var s) && s > 0
            ? s
            : 1500;
        var thread = new Thread(() =>
        {
            using var uiLock = new Mutex(false, UiSmokeLockName);
            var acquired = false;
            try
            {
                try { acquired = uiLock.WaitOne(TimeSpan.FromSeconds(waitSeconds)); }
                catch (AbandonedMutexException) { acquired = true; }
                Assert.True(acquired, $"Timed out waiting for {UiSmokeLockName}.");
                action();
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
            finally
            {
                if (acquired)
                {
                    try { uiLock.ReleaseMutex(); } catch { }
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (threadEx is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(threadEx).Throw();
    }

    private static bool OwnerAwayFlagExists()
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

    private static Process LaunchDeskPal(string exe, string arg, string dataDir)
    {
        var psi = new ProcessStartInfo(exe, arg)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        psi.Environment["DESKPAL_DEBUG_DATA_DIR"] = dataDir;
        return Process.Start(psi) ?? throw new InvalidOperationException("Failed to start DeskPal.");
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

        public TempDataDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "deskpal-flyout-audit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
            File.WriteAllText(
                System.IO.Path.Combine(Path, "settings.json"),
                """{"CrashReports":"Never"}""");
            File.WriteAllText(
                System.IO.Path.Combine(Path, "state.json"),
                """{"Ui":{"FirstRunShown":true,"DiscoverTipSeen":true,"WhatsNewSeen":"1.3.3"}}""");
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
