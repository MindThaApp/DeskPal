using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class ResourceParityTests
{
    private static readonly Regex Placeholder = new(@"\{[^{}]*\}", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, string> Load(string path)
    {
        var doc = XDocument.Load(path);
        return doc.Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");
    }

    private static string Signature(string value) =>
        string.Join("|", Placeholder.Matches(value).Select(m => m.Value).OrderBy(s => s, StringComparer.Ordinal));

    public static IEnumerable<object[]> Languages() =>
        SupportedLanguages.All.Where(l => l.Tag != SupportedLanguages.Fallback).Select(l => new object[] { l.Tag });

    private static void Check(string englishPath, string path, List<string> problems)
    {
        if (!File.Exists(path)) { problems.Add("missing file " + path); return; }
        var english = Load(englishPath);
        var other = Load(path);
        var name = Path.GetFileName(Path.GetDirectoryName(path)!) + "/" + Path.GetFileName(path);
        foreach (var key in english.Keys.Except(other.Keys)) problems.Add($"{name}: missing key {key}");
        foreach (var key in other.Keys.Except(english.Keys)) problems.Add($"{name}: extra key {key}");
        foreach (var (key, value) in other)
        {
            if (string.IsNullOrWhiteSpace(value)) { problems.Add($"{name}: empty value {key}"); continue; }
            if (english.TryGetValue(key, out var en) && Signature(en) != Signature(value))
                problems.Add($"{name}: placeholders differ in {key}");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void AppStrings_MatchEnglish(string tag)
    {
        var root = RepoRoot();
        var problems = new List<string>();
        Check(Path.Combine(root, "src", "DeskPal", "Strings", "en-US", "Resources.resw"),
            Path.Combine(root, "src", "DeskPal", "Strings", tag, "Resources.resw"), problems);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(10)) + $" ({problems.Count} problems)");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void CoreStrings_MatchNeutral(string tag)
    {
        var root = RepoRoot();
        var problems = new List<string>();
        Check(Path.Combine(root, "src", "DeskPal.Core", "Strings.resx"),
            Path.Combine(root, "src", "DeskPal.Core", $"Strings.{tag}.resx"), problems);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(10)) + $" ({problems.Count} problems)");
    }

    // Keys whose English value is legitimately identical in every locale (brand names, pure format placeholders, SI units).
    private static readonly HashSet<string> UniversalIdenticalKeys = new(StringComparer.Ordinal)
    {
        "Main_Title", "Main_Nav_Bloop", "Bloop_Title", "Home_SproutHit.AutomationProperties.Name",
        "Approval_Title", "Buddy_Title", "App_TrayTooltip", "Settings_Section_Portal",
        "Settings_NameDash", "Main_Nav_Pro", "Pro_Badge", "Pro_Title", "Trends_BestDayValue",
        "Trends_BreakdownItem", "Trends_DateRange", "Trends_Percent", "Appearance_Theme_System",
        "Appearance_Material_Mica", "Tour_bloop_Title", "Tour_pro_Title", "Pro_Chip_Plain",
        "Ribbon_Bead_Name", "Appearance_Accent_MidnightInk",
        "Nudge_Combined", "Nudge_Stretch_Text",
        "Trends_BreakdownWater", "Trends_BreakdownWaterNoGoal", "Settings_WaterGoalMl",
    };

    // Per-locale true cognates (identical spelling in the target language, e.g. "Water" in Dutch, "Standard" in German/French/Italian/Swedish).
    private static readonly Dictionary<string, HashSet<string>> LocaleCognateKeys = new(StringComparer.Ordinal)
    {
        ["de-DE"] = new(StringComparer.Ordinal) { "About_Version", "Nudge_CountdownSeconds", "Settings_Seconds", "Appearance_Accent_Orange", "Appearance_Density_Standard" },
        ["es-ES"] = new(StringComparer.Ordinal) { "Bloop_Style_3d", "Tray_Pause30", "Nudge_CountdownSeconds", "Settings_Minutes", "Settings_Seconds" },
        ["fr-FR"] = new(StringComparer.Ordinal) { "About_Version", "Common_Pause30", "Tray_Pause", "Tray_Pause30", "Tray_Style", "Nudge_CountdownSeconds", "Settings_Minutes", "Settings_Seconds", "Appearance_Accent_Violet", "Appearance_Accent_Rose", "Appearance_Accent_Orange", "Appearance_Density_Standard", "Appearance_Density_Compact", "Wizard_Time_Minute" },
        ["id-ID"] = new(StringComparer.Ordinal) { "Bloop_Style_3d" },
        ["it-IT"] = new(StringComparer.Ordinal) { "Main_Nav_Home", "Bloop_Style_3d", "Tray_Pause30", "Nudge_CountdownSeconds", "Settings_Section_Privacy", "Settings_Minutes", "Settings_Seconds", "Custom_Pot_Terracotta", "Appearance_Density_Standard", "Settings_Section_Backup", "Tour_privacy_Title" },
        ["nl-NL"] = new(StringComparer.Ordinal) { "Tray_Pause30", "Toast_Start", "Nudge_CountdownSeconds", "Settings_Section_Privacy", "Settings_Water_Name", "Settings_Minutes", "Settings_Seconds", "Custom_Pot_Terracotta", "Appearance_Accent_Violet", "Appearance_Density_Compact", "Quick_Stat_Water", "Home_WaterHeader.Text", "Ribbon_Family_Water", "Tour_privacy_Title", "Nudge_Hold_Focus" },
        ["pl-PL"] = new(StringComparer.Ordinal) { "Bloop_Style_3d", "Tray_Pause30", "Nudge_CountdownSeconds", "Settings_Minutes", "Settings_Seconds" },
        ["pt-BR"] = new(StringComparer.Ordinal) { "Bloop_Style_3d", "Tray_Pause30", "Nudge_CountdownSeconds", "Settings_Minutes", "Settings_Seconds", "Settings_Section_Backup" },
        ["sv-SE"] = new(StringComparer.Ordinal) { "Bloop_Style_3d", "About_Version", "Tray_Pause30", "Nudge_CountdownSeconds", "Settings_Minutes", "Settings_Seconds", "Settings_Start", "Appearance_Accent_Orange", "Appearance_Density_Standard" },
        ["tr-TR"] = new(StringComparer.Ordinal) { "Bloop_Style_3d" },
        ["vi-VN"] = new(StringComparer.Ordinal) { "Bloop_Style_3d" },
    };

    [Theory]
    [MemberData(nameof(Languages))]
    public void NonEnglishLocales_HaveNoUntranslatedEnglishStrings(string tag)
    {
        var root = RepoRoot();
        var cognates = LocaleCognateKeys.GetValueOrDefault(tag);
        var problems = new List<string>();

        void Scan(string enPath, string locPath, string kind)
        {
            var en = Load(enPath);
            var loc = Load(locPath);
            foreach (var (key, enVal) in en)
            {
                if (!loc.TryGetValue(key, out var locVal)) continue;
                if (!string.Equals(enVal, locVal, StringComparison.Ordinal)) continue;
                if (UniversalIdenticalKeys.Contains(key)) continue;
                if (cognates is not null && cognates.Contains(key)) continue;
                problems.Add($"{tag} ({kind}): {key} is still English ({enVal})");
            }
        }

        Scan(Path.Combine(root, "src", "DeskPal", "Strings", "en-US", "Resources.resw"),
             Path.Combine(root, "src", "DeskPal", "Strings", tag, "Resources.resw"), "app");
        Scan(Path.Combine(root, "src", "DeskPal.Core", "Strings.resx"),
             Path.Combine(root, "src", "DeskPal.Core", $"Strings.{tag}.resx"), "core");

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(15)) + $" ({problems.Count} untranslated)");
    }
}
