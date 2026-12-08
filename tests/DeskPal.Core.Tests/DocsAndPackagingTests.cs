using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class DocsAndPackagingTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    private static (int ExitCode, string Stdout, string Stderr) RunPwsh(string workingDir, params string[] args)
    {
        var psi = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start pwsh.");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        Assert.True(proc.WaitForExit(30_000), "pwsh timed out.");
        return (proc.ExitCode, stdout, stderr);
    }

    [Fact]
    public void BuildStorePackageScript_HasValidPowerShellAstAndPassesDryRun()
    {
        var root = RepoRoot();
        var scriptPath = Path.Combine(root, "tools", "Build-StorePackage.ps1");
        Assert.True(File.Exists(scriptPath));

        var escapedPath = scriptPath.Replace("'", "''");
        var astCommand =
            $"$errors = $null; $tokens = $null; " +
            $"[void][System.Management.Automation.Language.Parser]::ParseFile('{escapedPath}', [ref]$tokens, [ref]$errors); " +
            $"if ($errors -and $errors.Count -gt 0) {{ $errors | ForEach-Object {{ $_.ToString() }}; exit 1 }}";

        var astResult = RunPwsh(root, "-NoProfile", "-Command", astCommand);
        Assert.True(astResult.ExitCode == 0, $"AST parse failed: {astResult.Stdout}{astResult.Stderr}");

        var dryRun = RunPwsh(root, "-NoProfile", "-File", scriptPath, "-DryRun");
        Assert.True(dryRun.ExitCode == 0, $"DryRun failed: {dryRun.Stdout}{dryRun.Stderr}");
        Assert.Contains("DryRun OK:", dryRun.Stdout, StringComparison.Ordinal);
        Assert.Contains("Locales=20", dryRun.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void DirectoryBuildProps_ConfiguresDeterministicPathMapAndNoPdb()
    {
        var propsPath = Path.Combine(RepoRoot(), "Directory.Build.props");
        var doc = XDocument.Load(propsPath);
        var xml = doc.ToString();

        Assert.Contains("<Deterministic>true</Deterministic>", xml, StringComparison.Ordinal);
        Assert.Contains("MSBuildProjectDirectory", xml, StringComparison.Ordinal);
        Assert.Contains(@"C:\Dev\", xml, StringComparison.Ordinal);
        Assert.Contains("USERPROFILE", xml, StringComparison.Ordinal);
        Assert.Contains("<NoPdb", xml, StringComparison.Ordinal);
        Assert.Contains("<DebugType>embedded</DebugType>", xml, StringComparison.Ordinal);
        Assert.Contains("<DebugSymbols>true</DebugSymbols>", xml, StringComparison.Ordinal);
        Assert.Contains("<CopyOutputSymbolsToPublishDirectory>false</CopyOutputSymbolsToPublishDirectory>", xml, StringComparison.Ordinal);
        Assert.Contains("<CopyOutputSymbolsToOutputDirectory>false</CopyOutputSymbolsToOutputDirectory>", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void DeskPalCsproj_HardensPackagingAndAlignsManifestVersion()
    {
        var root = RepoRoot();
        var csprojDoc = XDocument.Load(Path.Combine(root, "src", "DeskPal", "DeskPal.csproj"));
        var csprojText = csprojDoc.ToString();

        Assert.Contains("<CopyDebugSymbolFilesFromPackages>false</CopyDebugSymbolFilesFromPackages>", csprojText, StringComparison.Ordinal);
        Assert.Contains("<AppxSymbolPackageEnabled>false</AppxSymbolPackageEnabled>", csprojText, StringComparison.Ordinal);
        Assert.Contains("<SentryDisableSourceGenerator>true</SentryDisableSourceGenerator>", csprojText, StringComparison.Ordinal);
        Assert.Contains("DpDropSkiaSymbols", csprojText, StringComparison.Ordinal);
        Assert.Contains("DpDropStoreOutputSymbols", csprojText, StringComparison.Ordinal);

        var csprojVersion = csprojDoc.Root!
            .Elements("PropertyGroup")
            .Elements("Version")
            .Select(e => e.Value.Trim())
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));
        Assert.False(string.IsNullOrEmpty(csprojVersion));

        var manifestDoc = XDocument.Load(Path.Combine(root, "src", "DeskPal", "Package.appxmanifest"));
        XNamespace ns = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        var identityVersion = (string?)manifestDoc.Root!.Element(ns + "Identity")!.Attribute("Version");
        Assert.Equal($"{csprojVersion}.0", identityVersion);
    }

    [Fact]
    public void UserGuide_CoversVerifiedShortcutsRoutesAndFeatures()
    {
        var guidePath = Path.Combine(RepoRoot(), "docs", "USER-GUIDE.md");
        Assert.True(File.Exists(guidePath), "docs/USER-GUIDE.md must exist.");
        var guide = File.ReadAllText(guidePath);

        string[] requiredTokens =
        [
            "Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4", "Ctrl+5", "Ctrl+6", "Ctrl+,",
            "Ctrl+K", "Ctrl+Shift+P", "Ctrl+F",
            "Home", "Today", "Weekly trends", "Bloop", "Garden", "Desk Pal Evolution", "About", "Settings",
            "Quick Panel", "Tray Menu",
            "Movement / Stretch", "Eyes (20-20-20)", "Hydration (Water)", "Walk", "Sit / Stand",
            "High Contrast", "Reduced",
            "DESKPAL-PIPE-CONTRACT.md", "AutomationPortal-", "DeskPal-",
            @"%APPDATA%\DeskPal", "DESKPAL_DEBUG_DATA_DIR",
        ];

        foreach (var token in requiredTokens)
        {
            Assert.Contains(token, guide, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(@"C:\Dev\", guide, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void All20LocaleResources_PreserveBomXmlAnd614KeyParity()
    {
        var root = RepoRoot();
        var stringsDir = Path.Combine(root, "src", "DeskPal", "Strings");
        var files = Directory.GetFiles(stringsDir, "Resources.resw", SearchOption.AllDirectories);
        Assert.Equal(20, files.Length);

        var enPath = Path.Combine(stringsDir, "en-US", "Resources.resw");
        var enDoc = XDocument.Load(enPath);
        var enKeys = enDoc.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(632, enKeys.Count);

        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                $"Missing UTF-8 BOM in {file}");

            var text = File.ReadAllText(file);
            Assert.Single(Regex.Matches(text, "</root>"));

            var doc = XDocument.Parse(text);
            var keys = doc.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToList();
            Assert.Equal(632, keys.Count);
            Assert.True(enKeys.SetEquals(keys), $"Key parity mismatch in {file}");
        }
    }
}
