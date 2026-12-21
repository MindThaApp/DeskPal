using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class DiscoverabilityAndDelightAuditTests
{
    private static readonly Regex SurrogateEmoji = new(@"[\uD800-\uDBFF][\uDC00-\uDFFF]", RegexOptions.Compiled);
    private static readonly Regex RawDoubleAnimation = new(@"\bnew\s+DoubleAnimation\b", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void All20Locales_PreserveUtf8Bom_SingleRoot_AndUniqueKeys()
    {
        var root = RepoRoot();
        var stringsDir = Path.Combine(root, "src", "DeskPal", "Strings");
        var files = Directory.GetFiles(stringsDir, "Resources.resw", SearchOption.AllDirectories);
        Assert.Equal(SupportedLanguages.All.Count, files.Length);

        var expectedNewKeys = new[]
        {
            "Garden_CurrentStage",
            "Home_LastWeekLink_Tip",
            "Home_RecapDismiss_Tip",
            "Pro_SeeMore_Tip",
            "Quick_OpenLink_Tip",
            "Quick_WaterUndo_Tip",
            "Settings_RemoveApp_Tip",
        };

        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                $"Missing UTF-8 BOM in {file}");

            var text = File.ReadAllText(file);
            Assert.Single(Regex.Matches(text, "</root>"));

            var doc = XDocument.Parse(text);
            var names = doc.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToList();
            Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
            foreach (var key in expectedNewKeys)
                Assert.Contains(key, names);
        }
    }

    [Fact]
    public void SourceFiles_ContainZeroRawSurrogateEmojis()
    {
        var root = RepoRoot();
        var dirs = new[] { Path.Combine(root, "src", "DeskPal"), Path.Combine(root, "src", "DeskPal.Core") };
        var hits = new List<string>();
        foreach (var dir in dirs)
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                         .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                                  && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)))
            {
                var content = File.ReadAllText(file);
                if (SurrogateEmoji.IsMatch(content))
                    hits.Add(Path.GetRelativePath(root, file));
            }
        }
        Assert.Empty(hits);
    }

    [Fact]
    public void ChromeFades_RouteThroughMotionSettleToken()
    {
        var root = RepoRoot();
        var uiDir = Path.Combine(root, "src", "DeskPal");
        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(uiDir, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                              && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)))
        {
            if (Path.GetFileName(file) == "Motion.cs") continue;
            if (RawDoubleAnimation.IsMatch(File.ReadAllText(file)))
                hits.Add(Path.GetRelativePath(root, file));
        }
        Assert.Empty(hits);
    }

    [Theory]
    [InlineData("HomePage.xaml")]
    [InlineData("Shell\\DayRibbonView.cs")]
    [InlineData("WeeklyTrendsView.cs")]
    [InlineData("NudgeCardWindow.xaml")]
    [InlineData("EyeCuePillWindow.xaml")]
    [InlineData("QuickPanelWindow.xaml")]
    [InlineData("QuickPanelWindow.xaml.cs")]
    [InlineData("TrayMenuWindow.xaml")]
    [InlineData("LanguageKeepWindow.cs")]
    public void NumericReadouts_UseTabularNumeralAlignment(string fileName)
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", fileName);
        var text = File.ReadAllText(path);
        Assert.Contains("NumeralAlignment", text, StringComparison.Ordinal);
        Assert.Contains("Tabular", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MainWindow.cs", "Keys.Annotate")]
    [InlineData("HomePage.xaml.cs", "SetAcceleratorKey")]
    [InlineData("SettingsPage.xaml.cs", "SetAcceleratorKey")]
    [InlineData("QuickPanelWindow.xaml.cs", "SetAcceleratorKey")]
    [InlineData("NudgeCardWindow.xaml.cs", "Keys.Annotate")]
    [InlineData("TourWindow.cs", "Keys.Annotate")]
    [InlineData("WelcomeWizardWindow.cs", "Keys.Annotate")]
    [InlineData("WhatsNewWindow.cs", "Keys.Annotate")]
    [InlineData("ApprovalCardWindow.cs", "Keys.Annotate")]
    [InlineData("LanguageKeepWindow.cs", "Keys.Annotate")]
    public void PrimaryControls_DeclareAcceleratorKeys(string fileName, string marker)
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", fileName);
        var text = File.ReadAllText(path);
        Assert.Contains(marker, text, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsSearch_IndexesAllInteractiveControlTypes()
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", "SettingsPage.xaml.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("case ToggleSwitch", text, StringComparison.Ordinal);
        Assert.Contains("case NumberBox", text, StringComparison.Ordinal);
        Assert.Contains("case TimePicker", text, StringComparison.Ordinal);
        Assert.Contains("case ItemsControl", text, StringComparison.Ordinal);
    }
}
