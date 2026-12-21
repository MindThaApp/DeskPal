using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The language sheet in Settings > Language: every shipped locale is in it by its own name, one honest line per state, one Apply.
public class LanguageSheetModelTests
{
    private static Dictionary<string, string> Strings(string locale) =>
        XDocument.Load(Path.Combine(TestRepo.App("Strings"), locale, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);

    private static IEnumerable<string> ShippedLocales() =>
        Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>();

    [Fact]
    public void EveryShippedLocale_IsInTheSheet_WithItsNativeName_AndItsResourcesLoad()
    {
        var rows = LanguageSheetState.Rows("en-US").OfType<LanguageInfo>().ToList();
        var locales = ShippedLocales().ToList();
        Assert.Equal(20, locales.Count);
        foreach (var locale in locales)
        {
            var row = rows.SingleOrDefault(r => r.Tag.Equals(locale, StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(row);
            Assert.False(string.IsNullOrWhiteSpace(row!.NativeName), locale + " has no native name");
            // The native name is not the English name (except English itself): the sheet shows each language as its own speakers write it.
            if (!locale.StartsWith("en", StringComparison.Ordinal)) Assert.NotEqual(row.EnglishName, row.NativeName);
            // The locale's resources load and carry the sheet's own strings.
            var strings = Strings(locale);
            foreach (var key in new[] { "Language_Sheet_Title", "Language_Sheet_Open", "Language_Sheet_Open_Tip", "Language_Sheet_Current", "Language_Sheet_Choice", "Language_Sheet_Blocked", "Language_ApplyButton" })
                Assert.True(strings.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v), $"{locale}: {key}");
            Assert.Contains("{0}", strings["Language_Sheet_Choice"]);
        }
        Assert.Equal(locales.Count, rows.Count);
    }

    [Fact]
    public void TheUsersLanguageComesFirst_ThenEnglish_ThenTheRestAToZ()
    {
        var rows = LanguageSheetState.Rows("de-DE");
        Assert.Equal("de-DE", rows[0]!.Tag);
        Assert.Equal("en-US", rows[1]!.Tag);
        Assert.Null(rows[2]);
        var rest = rows.Skip(3).OfType<LanguageInfo>().Select(r => r.NativeName).ToList();
        Assert.Equal(rest.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase), rest);
    }

    [Fact]
    public void NothingChosen_ShowsTheCurrentLanguage_AndNoApply()
    {
        var s = LanguageSheetState.Evaluate(new("de-DE", null, "de-DE", false));
        Assert.Equal(LanguageSheetKind.Current, s.Kind);
        Assert.Equal("Deutsch", s.Current.NativeName);
        Assert.Null(s.Chosen);
        Assert.Equal("Language_Sheet_Current", s.StatusKey);
        Assert.False(s.ApplyVisible);
        Assert.False(s.ApplyEnabled);
    }

    [Fact]
    public void ChoosingTheLanguageInUse_IsNotAChoice()
    {
        var s = LanguageSheetState.Evaluate(new("de-DE", "de-DE", null, false));
        Assert.Equal(LanguageSheetKind.Current, s.Kind);
        Assert.Null(s.Chosen);
    }

    [Fact]
    public void AnotherLanguage_ShowsTheRestartLine_AndAnEnabledApply()
    {
        var s = LanguageSheetState.Evaluate(new("en-US", "ja-JP", "en-US", false));
        Assert.Equal(LanguageSheetKind.ChoiceWaiting, s.Kind);
        Assert.Equal("日本語", s.Chosen!.NativeName);
        Assert.Equal("Language_Sheet_Choice", s.StatusKey);
        Assert.True(s.ApplyVisible);
        Assert.True(s.ApplyEnabled);
        Assert.Null(s.ApplyDisabledReasonKey);
    }

    [Fact]
    public void ANewerSettingsFile_BlocksTheSwitch_WithItsOwnLine()
    {
        var s = LanguageSheetState.Evaluate(new("en-US", "fr-FR", null, true));
        Assert.Equal(LanguageSheetKind.Blocked, s.Kind);
        Assert.Equal("Language_Sheet_Blocked", s.StatusKey);
        Assert.False(s.ApplyEnabled);
        Assert.Equal("Language_Sheet_Blocked", s.ApplyDisabledReasonKey);
        var idle = LanguageSheetState.Evaluate(new("en-US", null, null, true));
        Assert.Equal(LanguageSheetKind.Blocked, idle.Kind);
        Assert.False(idle.ApplyVisible);
    }

    [Fact]
    public void AnUnknownTag_FallsBackToTheWindowsLanguage_ThenEnglish()
    {
        Assert.Equal("fr-FR", LanguageSheetState.Evaluate(new("xx-XX", null, "fr-FR", false)).Current.Tag);
        Assert.Equal("en-US", LanguageSheetState.Evaluate(new("xx-XX", null, "yy-YY", false)).Current.Tag);
        Assert.Equal("en-US", LanguageSheetState.Evaluate(new("", null, null, false)).Current.Tag);
    }

    [Fact]
    public void TheStatusLines_AreDifferentForEveryState()
    {
        var keys = new[]
        {
            LanguageSheetState.Evaluate(new("en-US", null, null, false)).StatusKey,
            LanguageSheetState.Evaluate(new("en-US", "fr-FR", null, false)).StatusKey,
            LanguageSheetState.Evaluate(new("en-US", "fr-FR", null, true)).StatusKey,
        };
        Assert.Equal(3, keys.Distinct().Count());
    }

    // Fails on the batch 4 tree: the page had the picker inline and no model.
    [Fact]
    public void TheSettingsPage_UsesTheSheet_AndItsModel()
    {
        var code = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("LanguageSheetState.Evaluate", code, StringComparison.Ordinal);
        Assert.Contains("SheetHost.Children.Add(card)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("new Flyout", code, StringComparison.Ordinal);
        Assert.Contains("SettingsLanguageApplyButton", code, StringComparison.Ordinal);
        Assert.Contains("SettingsLanguageSheetLine", code, StringComparison.Ordinal);
        var line = code.IndexOf("var line = new TextBlock", StringComparison.Ordinal);
        Assert.Contains("IsTextSelectionEnabled = true", code[line..code.IndexOf(';', line)], StringComparison.Ordinal);
        Assert.Contains("Loc.IsRightToLeft ? FlowDirection.RightToLeft", code, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(apply", code, StringComparison.Ordinal);
    }
}
