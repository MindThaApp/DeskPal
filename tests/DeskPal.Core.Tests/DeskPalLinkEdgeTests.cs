using DeskPal.Core.Integration;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class DeskPalLinkEdgeTests
{
    [Theory]
    [InlineData("deskpal://open", true)]
    [InlineData("DESKPAL:open", true)]
    [InlineData("  deskpal://open?page=today", true)]
    [InlineData("https://example.com", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsLinkArg_DetectsDeskPalSchemeCaseInsensitively(string? arg, bool expected)
    {
        Assert.Equal(expected, DeskPalLink.IsLinkArg(arg));
    }

    [Fact]
    public void FindArg_ReturnsFirstTrimmedLinkOrNull()
    {
        Assert.Equal("deskpal://open?page=bloop", DeskPalLink.FindArg(["--flag", "  deskpal://open?page=bloop  ", "deskpal://open?page=about"]));
        Assert.Null(DeskPalLink.FindArg(["--flag", "other"]));
        Assert.Null(DeskPalLink.FindArg([]));
    }

    [Theory]
    [InlineData("home", "home")]
    [InlineData("TODAY", "today")]
    [InlineData("  bloop ", "bloop")]
    [InlineData("garden", "garden")]
    [InlineData("settings", "settings")]
    [InlineData("about", "about")]
    [InlineData("unknown", "home")]
    [InlineData("", "home")]
    [InlineData(null, "home")]
    public void NormalizePage_MapsKnownPagesAndFallsBackToHome(string? raw, string expected)
    {
        Assert.Equal(expected, DeskPalLink.NormalizePage(raw));
    }

    [Theory]
    [InlineData("deskpal://open?page=settings&section=automation", "settings", "automation", true)]
    [InlineData("deskpal://open?page=SETTINGS&section=AUTOMATION#frag", "settings", "automation", true)]
    [InlineData("deskpal://open?page=home&section=automation", "home", null, true)]
    [InlineData("deskpal://open?page=settings&section=other", "settings", null, true)]
    [InlineData("deskpal://open?page=garden&page=about", "garden", null, true)]
    [InlineData("deskpal://open#page=today", "home", null, true)]
    [InlineData("deskpal://delete?page=home", "home", null, false)]
    [InlineData("not-a-link", "home", null, false)]
    [InlineData(null, "home", null, false)]
    public void Parse_HandlesValidVerbsSectionsFragmentsDuplicatesAndInvalid(
        string? uri, string expectedPage, string? expectedSection, bool expectedSupported)
    {
        var link = DeskPalLink.Parse(uri);
        Assert.Equal(expectedPage, link.Page);
        Assert.Equal(expectedSection, link.Section);
        Assert.Equal(expectedSupported, link.Supported);
    }
}
