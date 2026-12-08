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

    [Fact]
    public void NullQuery_KeepsAllInOrder() =>
        Assert.Equal(Cmds.Select(c => c.Id), CommandPalette.Filter(Cmds, null).Select(c => c.Id));

    [Theory]
    [InlineData(0, "zzz", true)]
    [InlineData(0, " a ", true)]
    [InlineData(0, "", false)]
    [InlineData(0, "   ", false)]
    [InlineData(0, null, false)]
    [InlineData(1, "zzz", false)]
    [InlineData(3, "", false)]
    public void IsEmptySearch_ReflectsZeroMatchesWithNonBlankQuery(int count, string? query, bool expected) =>
        Assert.Equal(expected, CommandPalette.IsEmptySearch(count, query));

    [Fact]
    public void ShortcutMetadata_DefaultsToEmptyAndSurvivesFilter()
    {
        var cmds = new[]
        {
            new PaletteCommand("home", "Go to Home", "overview", "Ctrl+1"),
            new PaletteCommand("stretch", "Stretch now"),
        };
        Assert.Equal("", cmds[1].Shortcut);
        var filtered = CommandPalette.Filter(cmds, "over");
        Assert.Single(filtered);
        Assert.Equal("Ctrl+1", filtered[0].Shortcut);
    }
}
