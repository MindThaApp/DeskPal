using System.Text.Json;
using System.Text.Json.Serialization;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class CustomisationEdgeTests : IDisposable
{
    private static readonly ProState Free = ProState.Free;
    private static readonly ProState Trial = new(ProTier.Trial, 3, true);
    private static readonly ProState Owned = new(ProTier.Owned, 0, true);
    private static readonly ProState Lapsed = new(ProTier.Free, 0, true);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-customisation-" + Guid.NewGuid().ToString("N"));

    public CustomisationEdgeTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void LookSettings_Parse_IsCaseInsensitive_ForAllFields()
    {
        var saved = new LookSettings
        {
            BloopColour = "bUbBlEgUm",
            Hat = "leafsprig",
            Pot = "CREAM",
            Character = "pIp",
        };

        var look = saved.ToLook();

        Assert.Equal(BloopColour.Bubblegum, look.Colour);
        Assert.Equal(BloopHat.LeafSprig, look.Hat);
        Assert.Equal(PotStyle.Cream, look.Pot);
        Assert.Equal(PalCharacter.Pip, look.Character);
    }

    [Fact]
    public void LookSettings_Parse_OutOfRangeNumericStrings_FallBackToDefaults()
    {
        var saved = new LookSettings
        {
            BloopColour = "99",
            Hat = "-1",
            Pot = "255",
            Character = "42",
        };

        Assert.Equal(CharacterLook.Default, saved.ToLook());
    }

    [Fact]
    public void LookSettings_Parse_WhitespaceAndNull_FallBackToDefaults()
    {
        var saved = new LookSettings
        {
            BloopColour = "   ",
            Hat = "",
            Pot = null!,
            Character = "\t\r\n",
        };

        Assert.Equal(CharacterLook.Default, saved.ToLook());
    }

    [Fact]
    public void Effective_NullSavedLook_ReturnsDefaultRegardlessOfProState()
    {
        Assert.Equal(CharacterLook.Default, CharacterLook.Effective(null, Free));
        Assert.Equal(CharacterLook.Default, CharacterLook.Effective(null, Trial));
        Assert.Equal(CharacterLook.Default, CharacterLook.Effective(null, Owned));
        Assert.Equal(CharacterLook.Default, CharacterLook.Effective(null, Lapsed));
    }

    [Fact]
    public void Effective_CharacterChoiceIsNotGatedByPro()
    {
        var saved = new LookSettings();
        saved.Set(BloopColour.Sunny);
        saved.Set(BloopHat.Beanie);
        saved.Set(PotStyle.Cream);
        saved.Set(PalCharacter.Pip);

        var freeLook = CharacterLook.Effective(saved, Free);
        Assert.Equal(BloopColour.Blue, freeLook.Colour);
        Assert.Equal(BloopHat.None, freeLook.Hat);
        Assert.Equal(PotStyle.Terracotta, freeLook.Pot);
        Assert.Equal(PalCharacter.Pip, freeLook.Character);

        var lapsedLook = CharacterLook.Effective(saved, Lapsed);
        Assert.Equal(PalCharacter.Pip, lapsedLook.Character);
        Assert.True(lapsedLook.IsDefault);

        var ownedLook = CharacterLook.Effective(saved, Owned);
        Assert.Equal(new CharacterLook(BloopColour.Sunny, BloopHat.Beanie, PotStyle.Cream, PalCharacter.Pip), ownedLook);
    }

    [Fact]
    public void IsDefault_IgnoresCharacterChoice_AndDetectsAnyCosmeticChange()
    {
        Assert.True(CharacterLook.Default.IsDefault);
        Assert.True((CharacterLook.Default with { Character = PalCharacter.Pip }).IsDefault);
        Assert.False((CharacterLook.Default with { Colour = BloopColour.Lilac }).IsDefault);
        Assert.False((CharacterLook.Default with { Hat = BloopHat.Beanie }).IsDefault);
        Assert.False((CharacterLook.Default with { Pot = PotStyle.SkyGlaze }).IsDefault);
    }

    [Fact]
    public void Key_FormatsLowercaseHyphenated_AndExcludesCharacter()
    {
        Assert.Equal("blue-none-terracotta", CharacterLook.Default.Key);

        var bloopLook = new CharacterLook(BloopColour.Bubblegum, BloopHat.LeafSprig, PotStyle.Cream, PalCharacter.Bloop);
        var pipLook = bloopLook with { Character = PalCharacter.Pip };

        Assert.Equal("bubblegum-leafsprig-cream", bloopLook.Key);
        Assert.Equal(bloopLook.Key, pipLook.Key);
    }

    [Fact]
    public void LookSettings_SetAllFour_RoundTripsThroughJsonFileStore()
    {
        var path = Path.Combine(_dir, "settings.json");
        var settings = new DeskPalSettings();
        settings.Look.Set(BloopColour.Peach);
        settings.Look.Set(BloopHat.Beanie);
        settings.Look.Set(PotStyle.Cream);
        settings.Look.Set(PalCharacter.Pip);

        JsonFileStore.Save(path, settings);
        var loaded = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);

        var look = loaded.Look.ToLook();
        Assert.Equal(BloopColour.Peach, look.Colour);
        Assert.Equal(BloopHat.Beanie, look.Hat);
        Assert.Equal(PotStyle.Cream, look.Pot);
        Assert.Equal(PalCharacter.Pip, look.Character);
    }

    [Fact]
    public void UnknownLookValues_LoadedFromJsonFileStore_PreserveRawStringsAndShowDefaults()
    {
        var path = Path.Combine(_dir, "future-settings.json");
        File.WriteAllText(path, """{"Look":{"BloopColour":"Neon","Hat":"TopHat","Pot":"Marble","Character":"Fox"}}""");

        var loaded = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);

        Assert.Equal(CharacterLook.Default, loaded.Look.ToLook());
        Assert.Equal("Neon", loaded.Look.BloopColour);
        Assert.Equal("TopHat", loaded.Look.Hat);
        Assert.Equal("Marble", loaded.Look.Pot);
        Assert.Equal("Fox", loaded.Look.Character);
    }

    [Fact]
    public void ColourShift_ForBloop_CoversAllEnumValuesAndInvalidInput()
    {
        Assert.Null(ColourShift.ForBloop(BloopColour.Blue));
        Assert.Null(ColourShift.ForBloop((BloopColour)99));

        var colours = new[] { BloopColour.Mint, BloopColour.Peach, BloopColour.Lilac, BloopColour.Sunny, BloopColour.Bubblegum };
        var targetHues = new HashSet<double>();
        foreach (var colour in colours)
        {
            var shift = ColourShift.ForBloop(colour);
            Assert.NotNull(shift);
            Assert.Equal(shift, new CharacterLook(colour, BloopHat.None, PotStyle.Terracotta).BloopShift);
            targetHues.Add(shift!.TargetHue);
        }
        Assert.Equal(colours.Length, targetHues.Count);
    }

    [Fact]
    public void ColourShift_ForPot_CoversAllEnumValuesAndInvalidInput()
    {
        Assert.Null(ColourShift.ForPot(PotStyle.Terracotta));
        Assert.Null(ColourShift.ForPot((PotStyle)99));

        var sky = ColourShift.ForPot(PotStyle.SkyGlaze);
        var cream = ColourShift.ForPot(PotStyle.Cream);
        Assert.NotNull(sky);
        Assert.NotNull(cream);
        Assert.NotEqual(sky!.TargetHue, cream!.TargetHue);
        Assert.Equal(sky, (CharacterLook.Default with { Pot = PotStyle.SkyGlaze }).PotShift);
        Assert.Equal(cream, (CharacterLook.Default with { Pot = PotStyle.Cream }).PotShift);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(10, 350, 20)]
    [InlineData(350, 10, 20)]
    [InlineData(0, 180, 180)]
    [InlineData(90, 270, 180)]
    [InlineData(370, 10, 0)]
    [InlineData(-10, 10, 20)]
    public void ColourShift_HueDistance_HandlesWrapAroundAndLargeAngles(double a, double b, double expected)
    {
        Assert.Equal(expected, ColourShift.HueDistance(a, b), precision: 6);
    }

    [Fact]
    public void ColourShift_Matches_RespectsExactThresholdsAndHueWrapAround()
    {
        var shift = new ColourShift(SourceHue: 5, Tolerance: 15, MinSaturation: 0.4, MinLightness: 0.3,
            TargetHue: 120, SaturationScale: 1.0, LightnessScale: 1.0);

        Assert.True(shift.Matches(350, 0.4, 0.3));
        Assert.True(shift.Matches(20, 0.4, 0.3));
        Assert.False(shift.Matches(349.9, 0.4, 0.3));
        Assert.False(shift.Matches(20.1, 0.4, 0.3));
        Assert.False(shift.Matches(5, 0.399, 0.3));
        Assert.False(shift.Matches(5, 0.4, 0.299));
    }

    [Theory]
    [InlineData(255, 0, 0)]
    [InlineData(0, 255, 0)]
    [InlineData(0, 0, 255)]
    [InlineData(255, 255, 0)]
    [InlineData(0, 255, 255)]
    [InlineData(255, 0, 255)]
    [InlineData(0, 0, 0)]
    [InlineData(255, 255, 255)]
    [InlineData(128, 128, 128)]
    [InlineData(0x7F, 0xB3, 0xE8)]
    public void ColourShift_ToHslAndFromHsl_RoundTripRgb(byte r, byte g, byte b)
    {
        var (h, s, l) = ColourShift.ToHsl(r, g, b);
        var (rr, gg, bb) = ColourShift.FromHsl(h, s, l);

        Assert.InRange(Math.Abs(rr - r), 0, 1);
        Assert.InRange(Math.Abs(gg - g), 0, 1);
        Assert.InRange(Math.Abs(bb - b), 0, 1);
    }

    [Fact]
    public void ColourShift_FromHsl_ZeroOrNegativeSaturation_ProducesGreyscaleAndClampsLightness()
    {
        Assert.Equal(((byte)128, (byte)128, (byte)128), ColourShift.FromHsl(210, 0, 0.5));
        Assert.Equal(((byte)64, (byte)64, (byte)64), ColourShift.FromHsl(45, -0.3, 0.25));
        Assert.Equal(((byte)0, (byte)0, (byte)0), ColourShift.FromHsl(0, 0, -0.5));
        Assert.Equal(((byte)255, (byte)255, (byte)255), ColourShift.FromHsl(0, 0, 1.5));
    }

    [Fact]
    public void ColourShift_Apply_ClampsLightnessAt097_SaturationAt1_AndWrapsNegativeHue()
    {
        // Pure saturated blue (H=240, S=1, L=0.5) shifted by -300 wraps to H=300; extreme scales clamp cleanly.
        var shift = new ColourShift(SourceHue: 240, Tolerance: 10, MinSaturation: 0.2, MinLightness: 0.2,
            TargetHue: -60, SaturationScale: 5.0, LightnessScale: 3.0);

        var (r, g, b) = shift.Apply(0, 0, 255);
        var (h, s, l) = ColourShift.ToHsl(r, g, b);

        Assert.InRange(h, 295, 305);
        Assert.InRange(s, 0.95, 1.0);
        Assert.InRange(l, 0.95, 0.975);
        Assert.NotEqual(((byte)255, (byte)255, (byte)255), (r, g, b));
    }

    [Fact]
    public void ColourShift_ApplyToSvg_ExpandsThreeDigitHex_AndIgnoresEightDigitHex()
    {
        var shift = ColourShift.ForBloop(BloopColour.Mint)!;
        // #6bf expands to #66BBFF (hue ~206, sat 1.0, light 0.7) -> matches Bloop blue (210 +/- 20).
        // #7FB3E8FF has 8 hex digits so the negative lookahead must skip it.
        const string svg = "<svg><rect fill=\"#6bf\"/><rect fill=\"#fff\"/><rect fill=\"#7FB3E8FF\"/></svg>";

        var result = shift.ApplyToSvg(svg);

        Assert.DoesNotContain("#6bf", result);
        Assert.Contains("#fff", result);
        Assert.Contains("#7FB3E8FF", result);
    }

    [Fact]
    public void ColourShift_ApplyToSvg_PreservesOriginalCasingWhenUntouched()
    {
        var shift = ColourShift.ForBloop(BloopColour.Bubblegum)!;
        const string svg = "<svg><path fill=\"#40587c\" stroke=\"#f4a6b8\"/></svg>";

        var result = shift.ApplyToSvg(svg);

        Assert.Equal(svg, result);
    }

    [Fact]
    public void CharacterSvg_IsBloopAndIsSprout_AreCaseInsensitive()
    {
        Assert.True(CharacterSvg.IsBloop("bloop-idle"));
        Assert.True(CharacterSvg.IsBloop("BLOOP-stretch"));
        Assert.False(CharacterSvg.IsBloop("sprout-idle"));
        Assert.False(CharacterSvg.IsBloop("pip-idle"));
        Assert.False(CharacterSvg.IsBloop(""));

        Assert.True(CharacterSvg.IsSprout("sprout-happy"));
        Assert.True(CharacterSvg.IsSprout("SPROUT-2"));
        Assert.False(CharacterSvg.IsSprout("bloop-idle"));
        Assert.False(CharacterSvg.IsSprout(""));
    }

    [Fact]
    public void CharacterSvg_Apply_UnknownCharacterName_ReturnsUnchanged()
    {
        const string svg = "<svg><ellipse cx=\"0\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/></svg>";
        var look = new CharacterLook(BloopColour.Mint, BloopHat.PartyHat, PotStyle.SkyGlaze, PalCharacter.Pip);

        Assert.Equal(svg, CharacterSvg.Apply(svg, "pip-idle", look));
        Assert.Equal(svg, CharacterSvg.Apply(svg, "badge-icon", look));
    }

    [Fact]
    public void CharacterSvg_Apply_DefaultLookWithPip_ReturnsUnchanged()
    {
        const string svg = "<svg><ellipse cx=\"0\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/></svg>";
        var look = CharacterLook.Default with { Character = PalCharacter.Pip };

        Assert.Equal(svg, CharacterSvg.Apply(svg, "bloop-idle", look));
    }

    [Fact]
    public void CharacterSvg_Apply_BloopDefaultColourWithHatOnly_KeepsColourAndAddsHat()
    {
        const string svg = "<svg><ellipse cx=\"0\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/></svg>";
        var look = new CharacterLook(BloopColour.Blue, BloopHat.Beanie, PotStyle.Terracotta);

        var result = CharacterSvg.Apply(svg, "bloop-idle", look);

        Assert.Contains("#7FB3E8", result);
        Assert.Contains("translate(0 -36) scale(1)", result);
        Assert.Contains(CharacterSvg.HatMarkup(BloopHat.Beanie), result);
    }

    [Fact]
    public void CharacterSvg_AddHat_NoneOrMissingBodyEllipse_ReturnsUnchanged()
    {
        const string validSvg = "<svg><ellipse cx=\"0\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/></svg>";
        Assert.Equal(validSvg, CharacterSvg.AddHat(validSvg, BloopHat.None));

        const string noEllipse = "<svg><circle cx=\"0\" cy=\"0\" r=\"40\" fill=\"#7FB3E8\"/></svg>";
        Assert.Equal(noEllipse, CharacterSvg.AddHat(noEllipse, BloopHat.PartyHat));

        const string offsetEllipse = "<svg><ellipse cx=\"10\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/></svg>";
        Assert.Equal(offsetEllipse, CharacterSvg.AddHat(offsetEllipse, BloopHat.PartyHat));
    }

    [Fact]
    public void CharacterSvg_AddHat_ScalesWithRx_AndInsertsBeforeClosingSvgWhenOutsideGroup()
    {
        // A prior <g>...</g> is closed before the body ellipse, so the hat must be inserted before </svg>.
        const string svg = "<svg><g><path/></g><ellipse cx=\"0\" cy=\"0\" rx=\"21\" ry=\"18\" fill=\"#7FB3E8\"/></svg>";

        var result = CharacterSvg.AddHat(svg, BloopHat.PartyHat);

        Assert.Contains("translate(0 -18) scale(0.5)", result);
        Assert.EndsWith("</g></svg>", result);
        Assert.True(result.IndexOf("translate(0 -18)", StringComparison.Ordinal) > result.IndexOf("<ellipse", StringComparison.Ordinal));
    }

    [Fact]
    public void CharacterSvg_AddHat_MalformedSvgMissingClosingTag_ReturnsUnchanged()
    {
        const string unclosedGroup = "<svg><g><ellipse cx=\"0\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/>";
        Assert.Equal(unclosedGroup, CharacterSvg.AddHat(unclosedGroup, BloopHat.Beanie));

        const string missingSvgClose = "<svg><ellipse cx=\"0\" cy=\"0\" rx=\"42\" ry=\"36\" fill=\"#7FB3E8\"/>";
        Assert.Equal(missingSvgClose, CharacterSvg.AddHat(missingSvgClose, BloopHat.Beanie));
    }

    [Fact]
    public void CharacterSvg_HatMarkup_ReturnsEmptyForNoneAndDistinctMarkupForEachHat()
    {
        Assert.Equal(string.Empty, CharacterSvg.HatMarkup(BloopHat.None));

        var beanie = CharacterSvg.HatMarkup(BloopHat.Beanie);
        var party = CharacterSvg.HatMarkup(BloopHat.PartyHat);
        var leaf = CharacterSvg.HatMarkup(BloopHat.LeafSprig);

        Assert.NotEmpty(beanie);
        Assert.NotEmpty(party);
        Assert.NotEmpty(leaf);
        Assert.NotEqual(beanie, party);
        Assert.NotEqual(party, leaf);
        Assert.NotEqual(beanie, leaf);
    }
}
