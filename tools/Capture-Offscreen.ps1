<#
 Captures Desk Pal windows to PNG with the --offscreen mode. Nothing is shown on the desktop, nothing sends input, and
 the foreground window is checked to be unchanged after every run.

 Each shot runs a copy of a published build from a fresh folder under %TEMP% with its own throwaway data folder
 (DESKPAL_DEBUG_DATA_DIR). The main window is parked at x=-30000, never activated, with a solid backdrop and an explicit
 theme, and only that window is captured (PrintWindow on its handle, never a screen copy).

 Publish the build first, for example:
   dotnet publish src/DeskPal -c Release -r win-x64 -p:Platform=x64 -o builds\harness

 Usage: .\tools\Capture-Offscreen.ps1 -OffscreenOnly -BuildDir builds\harness -OutDir docs\design\baseline
#>
param(
    [Parameter(Mandatory)][switch]$OffscreenOnly,
    [Parameter(Mandatory)][string]$BuildDir,
    [Parameter(Mandatory)][string]$OutDir,
    [string[]]$Themes = @("Light", "Dark"),
    [string[]]$Pages = @("today", "home", "bloop", "garden", "settings"),
    # Device-independent pixels, for example 1280x800.
    [string]$Size = "1280x800",
    [int]$SettleSeconds = 4,
    # Throwaway data for the shot: none (a bare settings file), empty (a first day with working hours around now: no breaks
    # answered yet) or rich (a day in progress around now: done, skipped and upcoming breaks, a hold, a streak, 750 ml of water).
    # Times are computed from the clock at the start of each shot; nothing here touches real data.
    [ValidateSet("none", "empty", "rich")][string]$Seed = "none",
    # Added to the file name, so several seeds can share a folder (for example "-rich").
    [string]$Suffix = "",
    # A state the app puts itself in a moment after it is up (language-sheet, remove-undo, day-bottom, tour:<step>); it calls the
    # code a click would call and never sends input.
    [string]$Scene = "",
    # Capture the process's second window (the tour) instead of the main window.
    [switch]$CaptureOther,
    # Fail instead of falling back to the app's own render when the screen composes nothing (locked screen).
    [switch]$WindowRouteOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
if (-not $OffscreenOnly) { throw "-OffscreenOnly is required" }
$exeSource = Join-Path $BuildDir "DeskPal.exe"
if (-not (Test-Path $exeSource)) { throw "DeskPal.exe not found in $BuildDir" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path -LiteralPath $OutDir).Path

if ($PSVersionTable.PSEdition -eq "Core") {
    Add-Type -AssemblyName System.Drawing.Common
    $drawingDir = Split-Path ([System.Drawing.Bitmap].Assembly.Location)
    $refs = @("System.Drawing.Common", "System.Drawing.Primitives", "System.Collections", "System.Runtime", "System.Runtime.InteropServices", "System.Text.Encoding.Extensions",
        (Join-Path $drawingDir "System.Private.Windows.GdiPlus.dll"), (Join-Path $drawingDir "System.Private.Windows.Core.dll"))
} else { $refs = @("System.Drawing") }
Add-Type -ReferencedAssemblies $refs -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
public static class ShotNative {
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int n);
    public static int PidOf(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return (int)p; }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(256); GetWindowTextW(h, sb, 256); return sb.ToString(); }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    public static List<IntPtr> VisibleWindows(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    // Asks the app (a debug run) to render its own window to a PNG with the XAML renderer. This works when the display
    // composes nothing (locked screen), and it is a window message to the app's own window, not keyboard or mouse input.
    public static bool RequestSnapshot(IntPtr h) { uint m = RegisterWindowMessageW("DeskPal.Debug.CaptureSnapshot"); return m != 0 && PostMessage(h, m, IntPtr.Zero, IntPtr.Zero); }
    public static string ClassName(IntPtr h) { var sb = new StringBuilder(128); GetClassNameW(h, sb, 128); return sb.ToString(); }
    public static string Bounds(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.L + "," + r.T + "," + (r.R - r.L) + "," + (r.B - r.T); }
    // PW_RENDERFULLCONTENT (2) asks DWM for the composed content of this window only.
    public static bool Capture(IntPtr h, string path) {
        RECT r; if (!GetWindowRect(h, out r)) return false;
        int w = r.R - r.L, ht = r.B - r.T; if (w <= 0 || ht <= 0) return false;
        using (var bmp = new Bitmap(w, ht, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp)) {
            IntPtr hdc = g.GetHdc();
            bool ok = PrintWindow(h, hdc, 2);
            g.ReleaseHdc(hdc);
            if (!ok) return false;
            // A locked screen or a sleeping display composes nothing: the frame is one flat colour. Refuse to save it.
            var seen = new HashSet<int>();
            for (int y = 60; y < ht; y += Math.Max(1, (ht - 60) / 24))
                for (int x = 40; x < w - 40; x += Math.Max(1, w / 40)) seen.Add(bmp.GetPixel(x, y).ToArgb());
            if (seen.Count <= 1) return false;
            bmp.Save(path, ImageFormat.Png);
        }
        return true;
    }
}
"@

$tag = [Guid]::NewGuid().ToString("N").Substring(0, 8)
$tempRoot = Join-Path $env:TEMP "deskpal-shots-$tag"
$appDir = Join-Path $tempRoot "app"
$exe = Join-Path $appDir "DeskPal.exe"

function Stop-Mine {
    $n = 0
    Get-CimInstance Win32_Process -Filter "Name='DeskPal.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.ExecutablePath -and (($_.ExecutablePath -replace '/', '\') -like "$tempRoot*") } |
        ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force -ErrorAction Stop } catch { $n++ } }
    return $n
}

# Reads the window's UI Automation tree (names only; nothing is clicked or typed) and returns every name that looks like a raw
# resource key such as "Home_EyeNow.Content" or "Tray_Open". Those are strings the app asked for and did not get.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$rawKey = '^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+(\.[A-Za-z][A-Za-z.]*)?$'
function Get-RawKeys([IntPtr]$hwnd) {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $names = foreach ($e in $all) { try { $e.Current.Name } catch { } }
    @($names | Where-Object { $_ -and $_ -match $rawKey } | Sort-Object -Unique)
}

# Who holds the foreground: process name, id, exe path and window title (read only; nothing is activated or restored).
function Describe-Window([IntPtr]$h) {
    if ($h -eq [IntPtr]::Zero) { return "none" }
    $procId = [ShotNative]::PidOf($h)
    $name = ""; $path = ""
    try { $p = Get-Process -Id $procId -ErrorAction Stop; $name = $p.ProcessName; try { $path = $p.Path } catch { } } catch { $name = "gone" }
    return ("{0} pid {1} [{2}] class {3} title '{4}'" -f $name, $procId, $path, [ShotNative]::ClassName($h), [ShotNative]::TitleOf($h))
}

# The throwaway data of a shot. Entries are placed relative to the clock so the day always looks like a day in progress.
function New-SeedFiles([string]$kind, [string]$dataDir) {
    $settings = [ordered]@{ CrashReports = "Never" }
    $state = [ordered]@{ Ui = [ordered]@{ FirstRunShown = $true; DiscoverTipSeen = $false; WhatsNewSeen = "1.3.5" } }
    if ($kind -ne "none") {
        $now = [DateTimeOffset]::Now
        $startHour = [Math]::Max(0, [Math]::Min(13, $now.Hour - 5))
        $start = [TimeSpan]::FromHours($startHour)
        $end = if ($startHour + 10 -ge 24) { [TimeSpan]::FromMinutes(23 * 60 + 59) } else { [TimeSpan]::FromHours($startHour + 10) }
        $settings = [ordered]@{
            CrashReports = "Never"; SettingsVersion = 4; StretchMinutes = 45; EyesMinutes = 30; Water = "Hourly"
            WorkingHours = [ordered]@{ Days = @("Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"); Start = $start.ToString("hh\:mm\:ss"); End = $end.ToString("hh\:mm\:ss") }
        }
        $state["CountersDate"] = $now.ToString("yyyy-MM-dd")
    }
    if ($kind -eq "rich") {
        function At([int]$minutesAgo) { $now.AddMinutes(-$minutesAgo).ToString("o") }
        $log = @(
            @{ At = (At 270); Kind = "Stretch"; Outcome = "Done" },
            @{ At = (At 240); Kind = "Eyes"; Outcome = "Done" },
            @{ At = (At 205); Kind = "Water"; Outcome = "Done" },
            @{ At = (At 180); Kind = "Stretch"; Outcome = "Done" },
            @{ At = (At 150); Kind = "Eyes"; Outcome = "Skipped" },
            @{ At = (At 120); Kind = "Stretch"; Outcome = "Skipped" },
            @{ At = (At 90); Kind = "Eyes"; Outcome = "Done" },
            @{ At = (At 60); Kind = "Stretch"; Outcome = "Done" },
            @{ At = (At 40); Kind = "Eyes"; Outcome = "Done" }
        )
        $history = foreach ($d in 9..1) {
            [ordered]@{ Date = $now.AddDays(-$d).ToString("yyyy-MM-dd"); Stretches = 12; EyeBreaks = 18; Walks = 3; GoalStretches = 10; GoalEyes = 14; GoalWalks = 3; WaterMl = 2000; GoalWaterMl = 2000; Relaxed = $false }
        }
        $state["StretchesToday"] = 3; $state["EyeBreaksToday"] = 3; $state["WalksToday"] = 0; $state["WaterMlToday"] = 750; $state["CarePoints"] = 120
        $state["BreakLog"] = @($log)
        $state["HoldSpans"] = @(@{ Source = "calendar"; Reason = "Team call"; From = (At 112); Until = (At 82); Active = $false })
        $state["Streaks"] = [ordered]@{ History = @($history); Bests = @(9, 9, 9, 9); Celebrated = @(9, 9, 9, 9) }
        # Two apps allowed to control Desk Pal, so Settings > Automation Portal has a list to remove from.
        $settings["ApprovedControlApps"] = @("PdfPortal.Studio", "FilesPortal.Desktop")
    }
    ($settings | ConvertTo-Json -Depth 8) | Set-Content -Path (Join-Path $dataDir "settings.json") -Encoding UTF8
    ($state | ConvertTo-Json -Depth 8) | Set-Content -Path (Join-Path $dataDir "state.json") -Encoding UTF8
}

$results = @()
try {
    New-Item -ItemType Directory -Force -Path $appDir | Out-Null
    robocopy $BuildDir $appDir /E /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed: $LASTEXITCODE" }

    foreach ($theme in $Themes) {
        foreach ($page in $Pages) {
            $safePage = ($page -replace '[^A-Za-z0-9]+', '-').Trim('-')
            $dataDir = Join-Path $tempRoot ("data-$theme-$safePage")
            New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
            New-SeedFiles $Seed $dataDir
            $env:DESKPAL_DEBUG_DATA_DIR = $dataDir
            $env:DESKPAL_OFFSCREEN_THEME = $theme
            $env:DESKPAL_OFFSCREEN_SIZE = $Size
            $snapDir = Join-Path $tempRoot ("snap-$theme-$safePage")
            New-Item -ItemType Directory -Force -Path $snapDir | Out-Null
            $env:DESKPAL_QA_SNAPSHOT_DIR = $snapDir
            $before = [ShotNative]::GetForegroundWindow()
            $started = [DateTime]::UtcNow
            $proc = Start-Process -FilePath $exe -ArgumentList (@("--offscreen", "--debug-main", "--debug-page=$page") + $(if ($Scene) { "--debug-scene=$Scene" } else { @() })) -WorkingDirectory $appDir -PassThru
            $row = [ordered]@{ Theme = $theme; Page = $safePage; Png = ""; Bounds = ""; ForegroundUnchanged = $false; ForegroundBefore = (Describe-Window $before); ForegroundAfter = ""; ForegroundTrail = ""; Status = ""; RawKeys = ""; Fit = "" }
            $trail = New-Object System.Collections.Generic.List[string]
            $last = $before
            try {
                $hwnd = [IntPtr]::Zero
                $deadline = [DateTime]::UtcNow.AddSeconds(30)
                while ([DateTime]::UtcNow -lt $deadline -and $hwnd -eq [IntPtr]::Zero -and -not $proc.HasExited) {
                    foreach ($h in [ShotNative]::VisibleWindows($proc.Id)) {
                        if ([ShotNative]::ClassName($h) -like "WinUIDesktopWin32WindowClass*") { $hwnd = $h; break }
                    }
                    $now2 = [ShotNative]::GetForegroundWindow()
                    if ($now2 -ne $last) { $trail.Add(("+{0:F1}s {1}" -f ([DateTime]::UtcNow - $started).TotalSeconds, (Describe-Window $now2))); $last = $now2 }
                    if ($hwnd -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 250 }
                }
                if ($hwnd -eq [IntPtr]::Zero) { $row.Status = if ($proc.HasExited) { "exited " + $proc.ExitCode } else { "no window" }; continue }
                # The settle wait watches the foreground (read only) so a change is caught with its time and its window.
                $settleEnd = [DateTime]::UtcNow.AddSeconds($SettleSeconds)
                while ([DateTime]::UtcNow -lt $settleEnd) {
                    $now2 = [ShotNative]::GetForegroundWindow()
                    if ($now2 -ne $last) { $trail.Add(("+{0:F1}s {1}" -f ([DateTime]::UtcNow - $started).TotalSeconds, (Describe-Window $now2))); $last = $now2 }
                    Start-Sleep -Milliseconds 200
                }
                # The tour is its own window of the same process: found by being the visible window that is not the main one.
                $mainHwnd = $hwnd
                if ($CaptureOther) {
                    $other = [IntPtr]::Zero
                    $until = [DateTime]::UtcNow.AddSeconds(20)
                    while ([DateTime]::UtcNow -lt $until -and $other -eq [IntPtr]::Zero) {
                        foreach ($h in [ShotNative]::VisibleWindows($proc.Id)) { if ($h -ne $mainHwnd -and [ShotNative]::ClassName($h) -like "WinUIDesktopWin32WindowClass*") { $other = $h; break } }
                        if ($other -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 300 }
                    }
                    if ($other -eq [IntPtr]::Zero) { $row.Status = "no second window"; continue }
                    Start-Sleep -Milliseconds 1200
                    $hwnd = $other
                }
                $row.Bounds = [ShotNative]::Bounds($hwnd)
                $png = Join-Path $OutDir ("$theme-$safePage$Suffix.png")
                if (Test-Path $png) { $png = Join-Path $OutDir ("$theme-$safePage$Suffix ($tag).png") }
                if ($CaptureOther -and [ShotNative]::Capture($hwnd, $png)) { $row.Png = $png; $row.Status = "ok" }
                elseif ($CaptureOther -and $WindowRouteOnly) { $row.Status = "window route blank (screen locked); no fallback requested" }
                elseif ($CaptureOther) {
                    # A locked screen composes nothing: use the window's own render of its content (tour.png, written by the app
                    # itself a moment after the scene opens it).
                    $tourDone = Join-Path $snapDir "tour.png.done"
                    $wait = [DateTime]::UtcNow.AddSeconds(15)
                    while ([DateTime]::UtcNow -lt $wait -and -not (Test-Path $tourDone)) { Start-Sleep -Milliseconds 250 }
                    if ((Test-Path $tourDone) -and (Get-Content $tourDone -Raw) -match "^ok") { Copy-Item (Join-Path $snapDir "tour.png") $png; $row.Png = $png; $row.Status = "ok (app snapshot: tour window content)" }
                    else { $row.Status = "tour render failed" }
                }
                elseif ([ShotNative]::Capture($hwnd, $png)) { $row.Png = $png; $row.Status = "ok" }
                elseif ($WindowRouteOnly) { $row.Status = "window route blank (screen locked); no fallback requested" }
                else {
                    # A blank frame means the display composes nothing (screen locked): ask the app to render itself instead.
                    "shot.png" | Set-Content -Path (Join-Path $snapDir "request.txt") -Encoding ASCII
                    [void][ShotNative]::RequestSnapshot($hwnd)
                    $wait = [DateTime]::UtcNow.AddSeconds(15)
                    while ([DateTime]::UtcNow -lt $wait -and -not (Test-Path (Join-Path $snapDir "shot.png.done"))) { Start-Sleep -Milliseconds 250 }
                    $done = Join-Path $snapDir "shot.png.done"
                    if ((Test-Path $done) -and (Get-Content $done -Raw) -match "^ok") { Copy-Item (Join-Path $snapDir "shot.png") $png; $row.Png = $png; $row.Status = "ok (app snapshot: screen locked)" }
                    else { $row.Status = "capture failed (blank frame, and the app snapshot failed)" }
                }
                $after = [ShotNative]::GetForegroundWindow()
                $row.ForegroundUnchanged = ($after -eq $before)
                $row.ForegroundAfter = Describe-Window $after
                $row.ForegroundTrail = ($trail -join " | ")
                # The app's own window or process holding the foreground is flagged: that would be the app's doing.
                if (-not $row.ForegroundUnchanged) { $row.ForegroundAfter += $(if ([ShotNative]::PidOf($after) -eq $proc.Id) { "  <== THE APP" } else { "  (not the app)" }) }
                $raw = @(Get-RawKeys $mainHwnd)
                if ($raw.Count -gt 0) { $row.RawKeys = ($raw -join ", "); $row.Status = "raw resource keys on screen" }
            }
            finally {
                if (-not $proc.HasExited) { try { Stop-Process -Id $proc.Id -Force } catch { } }
                # The shell logs the measured fit of its switcher and title bar; a CLIPPED line fails the run.
                $log = Join-Path $dataDir "logs\deskpal.log"
                if (Test-Path $log) {
                    $scenes = @(Select-String -Path $log -Pattern "scene " | ForEach-Object { ($_.Line -split "\] ", 2)[-1] })
                    if ($scenes.Count -gt 0) { $row.Status = $row.Status + " | " + ($scenes -join "; ") }
                    $fit = @(Select-String -Path $log -Pattern "shell fit:" | ForEach-Object { ($_.Line -split "shell fit: ", 2)[1] })
                    $row.Fit = ($fit | Select-Object -Last 2) -join " | "
                    if ($row.Status -like "ok*" -and ($fit | Select-Object -Last 2) -match "CLIPPED") { $row.Status = "clipped" }
                }
                $results += [pscustomobject]$row
            }
        }
    }
}
finally {
    $stuck = Stop-Mine
    Remove-Item Env:\DESKPAL_DEBUG_DATA_DIR, Env:\DESKPAL_OFFSCREEN_THEME, Env:\DESKPAL_OFFSCREEN_SIZE, Env:\DESKPAL_QA_SNAPSHOT_DIR -ErrorAction SilentlyContinue
    if (Test-Path $tempRoot) { Remove-Item $tempRoot -Recurse -Force -ErrorAction SilentlyContinue }
    $left = @(Get-CimInstance Win32_Process -Filter "Name='DeskPal.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and (($_.ExecutablePath -replace '/', '\') -like "*deskpal-shots-$tag*") }).Count
    Write-Host ("cleanup: leftover processes=" + $left + ", temp folder removed=" + (-not (Test-Path $tempRoot)))
}
$results | Format-Table Theme, Page, Status, ForegroundUnchanged, RawKeys, Bounds -AutoSize | Out-String -Width 600 | Write-Host
$results | Where-Object { -not $_.ForegroundUnchanged } | ForEach-Object { Write-Host ("FOREGROUND CHANGED " + $_.Theme + "-" + $_.Page + ": before = " + $_.ForegroundBefore + " ; after = " + $_.ForegroundAfter + " ; trail = " + $_.ForegroundTrail) }
$results | Where-Object { $_.Fit } | ForEach-Object { Write-Host ("fit " + $_.Theme + "-" + $_.Page + ": " + $_.Fit) }
if (@($results | Where-Object { $_.Status -notmatch '^ok($| \|)' -or -not $_.ForegroundUnchanged }).Count -gt 0) { exit 1 }
exit 0
