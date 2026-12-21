using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Raw resource keys on screen ("Home_EyeNow.Content" as a button label).
public sealed class ResourceKeyTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    private static string AppDir() => Path.Combine(RepoRoot(), "src", "DeskPal");

    private static IEnumerable<string> AppSourceFiles() =>
        Directory.EnumerateFiles(AppDir(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
                && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    [Theory]
    [InlineData("Home_EyeNow.Content", "Home_EyeNow/Content")]
    [InlineData("Home_WaterAdd.Text", "Home_WaterAdd/Text")]
    [InlineData("Palette_Stretch", "Palette_Stretch")]
    public void PropertyKeys_AreAskedForAsPaths(string key, string asked)
    {
        Assert.Equal(asked, ResourceKeys.ToPriName(key));
        Assert.Equal(key.Contains('.'), ResourceKeys.IsPropertyKey(key));
    }

    // What ResourceLoader really does: a name written with a dot in the .resw is stored as a path, and asking for the dotted
    // text returns an empty string. Loc.Get goes through ResourceKeys.Resolve with the loader's call as the lookup.
    private static Func<string, string?> Loader(params (string Path, string Text)[] stored)
    {
        var map = stored.ToDictionary(s => s.Path, s => s.Text, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out var text) ? text : "";
    }

    [Fact]
    public void Resolve_FindsDottedKeys_InAStoreThatKeepsPaths()
    {
        var lookup = Loader(("Home_EyeNow/Content", "Eye break now"), ("Home_WaterAdd/Text", "Add a glass"), ("Palette_Stretch", "Stretch now"));
        Assert.Equal("Eye break now", ResourceKeys.Resolve("Home_EyeNow.Content", lookup));
        Assert.Equal("Add a glass", ResourceKeys.Resolve("Home_WaterAdd.Text", lookup));
        Assert.Equal("Stretch now", ResourceKeys.Resolve("Palette_Stretch", lookup));
        // A missing key is still shown as itself.
        Assert.Equal("Nope_Missing.Content", ResourceKeys.Resolve("Nope_Missing.Content", lookup));
    }

    // The earlier behaviour passed the key to the loader unchanged. Against the same store it returns the raw key,
    // which is what was drawn on the Today page.
    [Fact]
    public void TheOldPassThrough_ReturnsTheRawKey_ForTheSameStore()
    {
        var lookup = Loader(("Home_EyeNow/Content", "Eye break now"));
        static string Old(string key, Func<string, string?> find) { var v = find(key); return string.IsNullOrEmpty(v) ? key : v; }
        Assert.Equal("Home_EyeNow.Content", Old("Home_EyeNow.Content", lookup));
        Assert.Equal("Eye break now", ResourceKeys.Resolve("Home_EyeNow.Content", lookup));
    }

    [Fact]
    public void LocGet_GoesThroughResolve()
    {
        var loc = File.ReadAllText(Path.Combine(AppDir(), "Loc.cs"));
        Assert.Contains("ResourceKeys.Resolve(key, _loader.GetString)", loc, StringComparison.Ordinal);
        Assert.DoesNotContain("_loader.GetString(key)", loc, StringComparison.Ordinal);
    }

    // No code asks the loader for a name directly except Loc.Get (through Resolve): a dotted literal there would be a raw key.
    [Fact]
    public void NoCodePassesADottedKeyToResourceLoaderDirectly()
    {
        var direct = new Regex(@"(?:[Ll]oader|ResourceLoader\w*\([^)]*\))\s*\.\s*GetString\(\s*""[^""]*\.[^""]*""", RegexOptions.Compiled);
        var offenders = new List<string>();
        foreach (var file in AppSourceFiles().Where(f => f.EndsWith(".cs", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            if (direct.IsMatch(text)) offenders.Add(Path.GetFileName(file));
            if (!file.EndsWith("Loc.cs", StringComparison.Ordinal))
                Assert.DoesNotContain("ResourceLoader", text.Replace("Microsoft.Windows.ApplicationModel.Resources", ""), StringComparison.Ordinal);
        }
        Assert.True(offenders.Count == 0, string.Join(", ", offenders));
    }

    private static HashSet<string> Names(string resw) =>
        XDocument.Load(resw).Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);

    // Every key the code asks for by a literal, and every x:Uid in XAML, exists in every shipped locale.
    [Fact]
    public void EveryLiteralKeyAndXUid_ExistsInEveryShippedLocale()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        var uids = new SortedSet<string>(StringComparer.Ordinal);
        var code = new Regex(@"Loc\.(?:Get|Format)\(\s*""([A-Za-z][A-Za-z0-9_.]*)""", RegexOptions.Compiled);
        var uid = new Regex(@"x:Uid=""([A-Za-z][A-Za-z0-9_.]*)""", RegexOptions.Compiled);
        foreach (var file in AppSourceFiles())
        {
            var text = File.ReadAllText(file);
            // A literal that ends in "_" is the front half of a key built at run time.
            foreach (Match m in code.Matches(text)) if (!m.Groups[1].Value.EndsWith('_')) keys.Add(m.Groups[1].Value);
            foreach (Match m in uid.Matches(text)) uids.Add(m.Groups[1].Value);
        }
        Assert.True(keys.Count > 50 && uids.Count > 10, $"The scan found {keys.Count} keys and {uids.Count} x:Uid values.");
        var locales = Directory.EnumerateDirectories(Path.Combine(AppDir(), "Strings")).Select(d => Path.Combine(d, "Resources.resw")).ToList();
        Assert.True(locales.Count >= 20);
        var problems = new List<string>();
        foreach (var resw in locales)
        {
            var names = Names(resw);
            var locale = Path.GetFileName(Path.GetDirectoryName(resw))!;
            foreach (var k in keys.Where(k => !names.Contains(k))) problems.Add($"{locale}: key {k}");
            foreach (var u in uids.Where(u => !names.Contains(u) && !names.Any(n => n.StartsWith(u + ".", StringComparison.Ordinal)))) problems.Add($"{locale}: x:Uid {u}");
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems.Take(12)) + $" ({problems.Count} problems)");
    }
}
