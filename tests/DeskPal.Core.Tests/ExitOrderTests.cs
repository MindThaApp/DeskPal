using Xunit;

namespace DeskPal.Core.Tests;

// The floating Bloop window is owned (Win32 owner) by the card it was last shown for. Windows destroys an owned window
// together with its owner, and closing the Bloop window after that ends the process with an access violation.
public class ExitOrderTests
{
    [Theory]
    [InlineData("_quick?.QuitPanel();")]
    [InlineData("_card?.Quit();")]
    public void Shutdown_ClosesBloop_BeforeTheWindowsThatOwnIt(string ownerCloses)
    {
        var app = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "App.xaml.cs"));
        var start = app.IndexOf("private void Shutdown(", StringComparison.Ordinal);
        Assert.True(start > 0, "Shutdown not found");
        var body = app[start..];

        var bloop = body.IndexOf("BloopStage.CloseAll();", StringComparison.Ordinal);
        var owner = body.IndexOf(ownerCloses, StringComparison.Ordinal);
        Assert.True(bloop > 0, "Shutdown must close the Bloop window");
        Assert.True(owner > 0, ownerCloses + " not found");
        Assert.True(bloop < owner, "BloopStage.CloseAll() must come before " + ownerCloses);
    }

    // The owners are only hidden while the app runs: the Bloop window is Win32-owned by the card or panel, and destroying
    // an owner before Bloop is closed leaves a dead window whose Close() faults.
    [Theory]
    [InlineData("_card?.Quit();")]
    [InlineData("_quick?.QuitPanel();")]
    public void OwnersAreQuitOnlyInsideShutdown(string ownerCloses)
    {
        var app = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "App.xaml.cs"));
        var start = app.IndexOf("private void Shutdown(", StringComparison.Ordinal);
        Assert.True(start > 0, "Shutdown not found");
        var next = app.IndexOf("\n    private ", start + 10, StringComparison.Ordinal);
        var end = next < 0 ? app.Length : next;

        var all = 0;
        for (var i = app.IndexOf(ownerCloses, StringComparison.Ordinal); i >= 0; i = app.IndexOf(ownerCloses, i + 1, StringComparison.Ordinal))
        {
            all++;
            Assert.True(i > start && i < end, ownerCloses + " found outside Shutdown at offset " + i);
        }
        Assert.True(all > 0, ownerCloses + " not found");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }
}
