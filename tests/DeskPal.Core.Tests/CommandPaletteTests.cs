using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class CommandPaletteTests
{
    private static readonly PaletteCommand[] Cmds =
    [
        new("home", "Go to Home"),
        new("settings", "Go to Settings"),
        new("stretch", "Stretch now", "exercise"),
        new("eye", "Eye break now"),
        new("pause", "Pause 30 min"),
        new("open", "Open settings"),
    ];

    [Fact]
    public void EmptyQuery_KeepsAllInOrder() =>
        Assert.Equal(Cmds.Select(c => c.Id), CommandPalette.Filter(Cmds, "  ").Select(c => c.Id));

    [Fact]
    public void PrefixBeatsWordStartBeatsContains() =>
        Assert.Equal(["settings", "open"], CommandPalette.Filter(Cmds, "set").Select(c => c.Id).Where(i => i is "settings" or "open"));

    [Fact]
    public void Prefix_RanksFirst() =>
        Assert.Equal("stretch", CommandPalette.Filter(Cmds, "str")[0].Id);

    [Fact]
    public void KeywordsMatchLast()
    {
        var r = CommandPalette.Filter(Cmds, "exerc");
        Assert.Single(r);
        Assert.Equal("stretch", r[0].Id);
    }

    [Fact]
    public void NoMatch_ReturnsEmpty() => Assert.Empty(CommandPalette.Filter(Cmds, "zzz"));

    [Fact]
    public void IsCaseInsensitive() => Assert.Equal("pause", CommandPalette.Filter(Cmds, "PAUSE")[0].Id);
}
