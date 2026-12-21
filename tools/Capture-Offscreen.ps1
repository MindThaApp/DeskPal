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
    [int]$SettleSeconds = 4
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
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    public static List<IntPtr> VisibleWindows(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }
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

$results = @()
try {
    New-Item -ItemType Directory -Force -Path $appDir | Out-Null
    robocopy $BuildDir $appDir /E /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed: $LASTEXITCODE" }

    foreach ($theme in $Themes) {
        foreach ($page in $Pages) {
            $dataDir = Join-Path $tempRoot ("data-$theme-$page")
            New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
            Set-Content -Path (Join-Path $dataDir "settings.json") -Value '{"CrashReports":"Never"}' -Encoding UTF8
            Set-Content -Path (Join-Path $dataDir "state.json") -Value '{"Ui":{"FirstRunShown":true,"DiscoverTipSeen":false,"WhatsNewSeen":"1.3.5"}}' -Encoding UTF8
            $env:DESKPAL_DEBUG_DATA_DIR = $dataDir
            $env:DESKPAL_OFFSCREEN_THEME = $theme
            $env:DESKPAL_OFFSCREEN_SIZE = $Size
            $before = [ShotNative]::GetForegroundWindow()
            $proc = Start-Process -FilePath $exe -ArgumentList "--offscreen", "--debug-main", "--debug-page=$page" -WorkingDirectory $appDir -PassThru
            $row = [ordered]@{ Theme = $theme; Page = $page; Png = ""; Bounds = ""; ForegroundUnchanged = $false; Status = ""; RawKeys = ""; Fit = "" }
            try {
                $hwnd = [IntPtr]::Zero
                $deadline = [DateTime]::UtcNow.AddSeconds(30)
                while ([DateTime]::UtcNow -lt $deadline -and $hwnd -eq [IntPtr]::Zero -and -not $proc.HasExited) {
                    foreach ($h in [ShotNative]::VisibleWindows($proc.Id)) {
                        if ([ShotNative]::ClassName($h) -like "WinUIDesktopWin32WindowClass*") { $hwnd = $h; break }
                    }
                    if ($hwnd -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 250 }
                }
                if ($hwnd -eq [IntPtr]::Zero) { $row.Status = if ($proc.HasExited) { "exited " + $proc.ExitCode } else { "no window" }; continue }
                Start-Sleep -Seconds $SettleSeconds
                $row.Bounds = [ShotNative]::Bounds($hwnd)
                $png = Join-Path $OutDir ("$theme-$page.png")
                if (Test-Path $png) { $png = Join-Path $OutDir ("$theme-$page ($tag).png") }
                if ([ShotNative]::Capture($hwnd, $png)) { $row.Png = $png; $row.Status = "ok" } else { $row.Status = "capture failed" }
                $row.ForegroundUnchanged = ([ShotNative]::GetForegroundWindow() -eq $before)
                $raw = @(Get-RawKeys $hwnd)
                if ($raw.Count -gt 0) { $row.RawKeys = ($raw -join ", "); $row.Status = "raw resource keys on screen" }
            }
            finally {
                if (-not $proc.HasExited) { try { Stop-Process -Id $proc.Id -Force } catch { } }
                # The shell logs the measured fit of its switcher and title bar; a CLIPPED line fails the run.
                $log = Join-Path $dataDir "logs\deskpal.log"
                if (Test-Path $log) {
                    $fit = @(Select-String -Path $log -Pattern "shell fit:" | ForEach-Object { ($_.Line -split "shell fit: ", 2)[1] })
                    $row.Fit = ($fit | Select-Object -Last 2) -join " | "
                    if ($row.Status -eq "ok" -and ($fit | Select-Object -Last 2) -match "CLIPPED") { $row.Status = "clipped" }
                }
                $results += [pscustomobject]$row
            }
        }
    }
}
finally {
    $stuck = Stop-Mine
    Remove-Item Env:\DESKPAL_DEBUG_DATA_DIR, Env:\DESKPAL_OFFSCREEN_THEME, Env:\DESKPAL_OFFSCREEN_SIZE -ErrorAction SilentlyContinue
    if (Test-Path $tempRoot) { Remove-Item $tempRoot -Recurse -Force -ErrorAction SilentlyContinue }
    $left = @(Get-CimInstance Win32_Process -Filter "Name='DeskPal.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and (($_.ExecutablePath -replace '/', '\') -like "*deskpal-shots-$tag*") }).Count
    Write-Host ("cleanup: leftover processes=" + $left + ", temp folder removed=" + (-not (Test-Path $tempRoot)))
}
$results | Format-Table Theme, Page, Status, ForegroundUnchanged, RawKeys, Bounds -AutoSize | Out-String | Write-Host
$results | Where-Object { $_.Fit } | ForEach-Object { Write-Host ("fit " + $_.Theme + "-" + $_.Page + ": " + $_.Fit) }
if (@($results | Where-Object { $_.Status -ne "ok" -or -not $_.ForegroundUnchanged }).Count -gt 0) { exit 1 }
exit 0
