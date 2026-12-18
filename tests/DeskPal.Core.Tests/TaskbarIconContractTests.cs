using Xunit;

namespace DeskPal.Core.Tests;

public sealed class TaskbarIconContractTests
{
    [Fact]
    public void DeskPal_ico_asset_exists_with_valid_ico_header()
    {
        var root = FindRepoRoot();
        var icoPath = Path.Combine(root, "src", "DeskPal", "Assets", "deskpal.ico");
        Assert.True(File.Exists(icoPath), $"Missing icon asset: {icoPath}");

        var bytes = File.ReadAllBytes(icoPath);
        Assert.True(bytes.Length >= 6, "ICO file is unexpectedly small.");
        Assert.Equal(0, bytes[0]);
        Assert.Equal(0, bytes[1]);
        Assert.Equal(1, bytes[2]);
        Assert.Equal(0, bytes[3]);
    }

    [Fact]
    public void MainWindow_applies_both_small_and_big_wm_seticon_for_taskbar_preview()
    {
        var root = FindRepoRoot();
        var mainWindowPath = Path.Combine(root, "src", "DeskPal", "MainWindow.cs");
        var source = File.ReadAllText(mainWindowPath);

        Assert.Contains("AppWindow.SetIcon(iconPath)", source, StringComparison.Ordinal);
        Assert.Contains("ApplyTaskbarIcon(", source, StringComparison.Ordinal);
        Assert.Contains("WM_SETICON", source, StringComparison.Ordinal);
        Assert.Contains("SendMessage(hwnd, WM_SETICON, 0, small)", source, StringComparison.Ordinal);
        Assert.Contains("SendMessage(hwnd, WM_SETICON, 1, big)", source, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "DeskPal")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate DeskPal repository root.");
    }
}
