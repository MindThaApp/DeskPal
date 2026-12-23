using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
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

    private const string StorePackageVariable = "DESKPAL_STORE_PACKAGE";

    private sealed class StorePackageFactAttribute : FactAttribute
    {
        public StorePackageFactAttribute()
        {
            if (FindStorePackage(RepoRoot()) is null)
            {
                Skip = $"No Store package: set {StorePackageVariable} or build one with tools/Build-StorePackage.ps1.";
            }
        }
    }

    [StorePackageFact]
    public void StorePackage_HoldsNoDebugDataOrLocalPaths()
    {
        var root = RepoRoot();
        var package = FindStorePackage(root)!;
        Assert.True(File.Exists(package), $"Store package not found: {package}");

        var scratch = Path.Combine(Path.GetTempPath(), $"dp-pack-check-{Guid.NewGuid():N}");
        try
        {
            UnpackPackage(package, scratch);
            var files = Directory.GetFiles(scratch, "*", SearchOption.AllDirectories)
                .Where(f => !IsPackageFile(f))
                .ToList();
            Assert.Contains(files, f => Path.GetFileName(f).Equals("DeskPal.dll", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(files, f =>
                f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".appxsym", StringComparison.OrdinalIgnoreCase));

            var needles = BuildLocalPathNeedles(root, FindMainCheckoutRoot(root));
            var hits = ScanBinaryFilesForLeaks(scratch, files, needles);
            Assert.True(hits.Count == 0, "Store package leak(s): " + string.Join(" | ", hits.Take(5)));
        }
        finally
        {
            TryDeleteDirectory(scratch);
        }
    }

    private static string? FindStorePackage(string root)
    {
        var given = Environment.GetEnvironmentVariable(StorePackageVariable);
        if (!string.IsNullOrWhiteSpace(given)) return given;

        var store = Path.Combine(root, "builds", "store");
        return Directory.Exists(store)
            ? Directory.GetFiles(store, "*", SearchOption.AllDirectories)
                .Where(IsPackageFile)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
    }

    private static bool IsPackageFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".msix" or ".msixbundle" or ".msixupload";

    private static void UnpackPackage(string package, string target)
    {
        ZipFile.ExtractToDirectory(package, target);
        foreach (var nested in Directory.GetFiles(target, "*", SearchOption.AllDirectories).Where(IsPackageFile))
        {
            UnpackPackage(nested, nested + ".unpacked");
        }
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
        Assert.Contains("<EnableSourceLink>false</EnableSourceLink>", xml, StringComparison.Ordinal);
        Assert.Contains("<EmbedUntrackedSources>false</EmbedUntrackedSources>", xml, StringComparison.Ordinal);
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
    public void All20LocaleResources_PreserveBomXmlAndKeyParity()
    {
        var root = RepoRoot();
        var stringsDir = Path.Combine(root, "src", "DeskPal", "Strings");
        var files = Directory.GetFiles(stringsDir, "Resources.resw", SearchOption.AllDirectories);
        Assert.Equal(20, files.Length);

        var enPath = Path.Combine(stringsDir, "en-US", "Resources.resw");
        var enDoc = XDocument.Load(enPath);
        var enKeys = enDoc.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(792, enKeys.Count);

        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                $"Missing UTF-8 BOM in {file}");

            var text = File.ReadAllText(file);
            Assert.Single(Regex.Matches(text, "</root>"));

            var doc = XDocument.Parse(text);
            var keys = doc.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToList();
            Assert.Equal(792, keys.Count);
            Assert.True(enKeys.SetEquals(keys), $"Key parity mismatch in {file}");
        }
    }

    [Fact]
    public void TourGardenText_DescribesOnlyWhatTheGardenDoesToday_InAllLocales()
    {
        // The Sprout does not grow yet (SproutStage keeps its default): no locale may promise growth or blooming.
        var stringsDir = Path.Combine(RepoRoot(), "src", "DeskPal", "Strings");
        string Value(string locale) => XDocument.Load(Path.Combine(stringsDir, locale, "Resources.resw")).Root!
            .Elements("data").Single(e => (string)e.Attribute("name")! == "Tour_garden_Body").Element("value")!.Value;

        var en = Value("en-US");
        foreach (var word in new[] { "grow", "bloom", "watch it" })
            Assert.DoesNotContain(word, en, StringComparison.OrdinalIgnoreCase);

        foreach (var dir in Directory.GetDirectories(stringsDir))
        {
            var locale = Path.GetFileName(dir);
            var text = Value(locale);
            Assert.Contains("Sprout", text, StringComparison.Ordinal);
            Assert.Contains("Bloop", text, StringComparison.Ordinal);
            if (locale != "en-US")
                Assert.NotEqual(en, text);
        }

        // The old promise ("a garden that grows as you look after yourself") is gone from the plan too.
        var plan = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "3D-PLAN.md"));
        Assert.Contains("not built yet", plan, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReleasePublish_EmitsZeroPdbsAndZeroRepoPathLeaksAcrossCasings()
    {
        var root = RepoRoot();
        var mainRoot = FindMainCheckoutRoot(root);
        var variants = BuildCasingVariants(root);
        var problems = new List<string>();
        var first = true;

        foreach (var (label, spelledRoot) in variants)
        {
            Assert.True(Directory.Exists(spelledRoot), $"Respelled root does not exist: {spelledRoot}");
            var hits = PublishReleaseAndScanBinaries(spelledRoot, root, mainRoot, rebuild: first);
            first = false;
            if (hits.Count > 0)
            {
                problems.Add($"[{label}] {string.Join(" | ", hits.Take(5))}");
            }
        }

        Assert.True(problems.Count == 0, "Release publish path leak(s): " + string.Join(" || ", problems));
    }

    private static List<(string Label, string Path)> BuildCasingVariants(string root)
    {
        const string devMarker = @"\Dev\";
        var idx = root.IndexOf(devMarker, StringComparison.OrdinalIgnoreCase);
        if (idx == 2)
        {
            var rest = root[(idx + devMarker.Length)..];
            return
            [
                (@"C:\DEV\", @"C:\DEV\" + rest),
                (@"C:\dev\", @"C:\dev\" + rest),
                (@"c:\dev\", @"c:\dev\" + rest),
                (@"C:\Dev\", @"C:\Dev\" + rest),
            ];
        }

        return
        [
            ("native", root),
            ("lowercase", root.ToLowerInvariant()),
        ];
    }

    private static List<string> PublishReleaseAndScanBinaries(
        string spelledRoot,
        string canonicalRoot,
        string mainRoot,
        bool rebuild)
    {
        var scratch = Path.Combine(Path.GetTempPath(), $"dp-pack-rel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        try
        {
            var appCsproj = Path.Combine(spelledRoot, "src", "DeskPal", "DeskPal.csproj");
            var args = rebuild
                ? new[]
                {
                    "msbuild",
                    appCsproj,
                    "-restore",
                    "-t:Rebuild;Publish",
                    "-p:Configuration=Release",
                    "-p:RuntimeIdentifier=win-x64",
                    "-p:_IsPublishing=true",
                    "-p:Platform=x64",
                    "-p:NoPdb=true",
                    "-p:Deterministic=true",
                    $"-p:PublishDir={scratch}\\",
                    "-m:1",
                    "-nr:false",
                    "-v", "q",
                    "-nologo",
                }
                : new[]
                {
                    "publish",
                    appCsproj,
                    "-c", "Release",
                    "-r", "win-x64",
                    "-p:Platform=x64",
                    "-p:NoPdb=true",
                    "-p:Deterministic=true",
                    "-o", scratch,
                    "-m:1",
                    "-nr:false",
                    "-v", "q",
                    "-nologo",
                };

            var (exitCode, stdout, stderr) = RunDotnet(spelledRoot, args);
            Assert.True(exitCode == 0, $"Release publish failed ({spelledRoot}):\n{stdout}\n{stderr}");

            var publishedFiles = Directory.GetFiles(scratch, "*", SearchOption.AllDirectories);
            Assert.NotEmpty(publishedFiles);

            var pdbFiles = publishedFiles.Where(f => f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)).ToList();
            Assert.Empty(pdbFiles);

            var binaryFiles = publishedFiles
                .Where(f =>
                    f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                .ToList();
            Assert.NotEmpty(binaryFiles);

            var needles = BuildLocalPathNeedles(canonicalRoot, mainRoot);
            var hits = ScanBinaryFilesForLeaks(scratch, binaryFiles, needles);
            foreach (var name in new[] { "DeskPal.dll", "DeskPal.Core.dll" })
            {
                if (!HasEmbeddedPdb(File.ReadAllBytes(Path.Combine(scratch, name))))
                {
                    hits.Add($"{name} :: embedded debug data is missing");
                }
            }

            return hits;
        }
        finally
        {
            TryDeleteDirectory(scratch);
        }
    }

    private static string[] BuildLocalPathNeedles(string root, string mainRoot)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\Dev\Projects",
            @"C:/Dev/Projects",
        };

        foreach (var candidate in new[] { root.TrimEnd('\\', '/'), mainRoot.TrimEnd('\\', '/') })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            set.Add(candidate);
            set.Add(candidate.Replace('\\', '/'));

            const string devMarker = @"\Dev\";
            var idx = candidate.IndexOf(devMarker, StringComparison.OrdinalIgnoreCase);
            if (idx == 2 && candidate.Length > idx + devMarker.Length)
            {
                var tail = candidate[(idx + devMarker.Length)..];
                set.Add(tail);
                set.Add(tail.Replace('\\', '/'));
            }
        }

        if (!string.IsNullOrWhiteSpace(Environment.UserName))
        {
            set.Add(Environment.UserName);
        }

        return [.. set];
    }

    private static List<string> ScanBinaryFilesForLeaks(
        string baseDir,
        IEnumerable<string> files,
        string[] needles)
    {
        var hits = new List<string>();
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(baseDir, file);
            var bytes = File.ReadAllBytes(file);

            foreach (var needle in needles)
            {
                if (ContainsAsciiIgnoreCase(bytes, needle) || ContainsUtf16IgnoreCase(bytes, needle))
                {
                    hits.Add($"{rel} :: {needle}");
                }
            }

            if (!string.Equals(Path.GetFileName(file), "Sentry.dll", StringComparison.OrdinalIgnoreCase) &&
                (ContainsAsciiIgnoreCase(bytes, "Sentry.ProjectDirectory") || ContainsUtf16IgnoreCase(bytes, "Sentry.ProjectDirectory")))
            {
                hits.Add($"{rel} :: Sentry.ProjectDirectory");
            }

            var fileName = Path.GetFileName(file);
            if (fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                if (fileName.StartsWith("DeskPal", StringComparison.OrdinalIgnoreCase))
                {
                    hits.AddRange(FindAppDllLeaks(bytes).Select(leak => $"{rel} :: {leak}"));
                }

                foreach (var doc in ReadEmbeddedPdbDocuments(bytes))
                {
                    foreach (var needle in needles)
                    {
                        if (doc.Contains(needle, StringComparison.OrdinalIgnoreCase))
                        {
                            hits.Add($"{rel} [EmbeddedPdb] :: {doc}");
                            break;
                        }
                    }
                }
            }
        }
        return hits;
    }

    private static readonly Guid SourceLinkKind = new("CC110556-A091-4D38-9FEC-25AB9A351A6A");

    // A drive letter with at least one folder below it.
    private static readonly Regex AbsoluteWindowsPath = new(@"(?<![A-Za-z])[A-Za-z]:[\\/][\w .$()-]+[\\/]");

    /// <summary>Absolute or unmapped paths and source link entries in one of the app's own DLLs.</summary>
    internal static List<string> FindAppDllLeaks(byte[] peBytes)
    {
        var leaks = new List<string>();
        foreach (var text in new[]
        {
            Encoding.Latin1.GetString(peBytes),
            Encoding.Unicode.GetString(peBytes),
            Encoding.Unicode.GetString(peBytes, 1, peBytes.Length - 1),
        })
        {
            if (AbsoluteWindowsPath.IsMatch(text)) leaks.Add("absolute Windows path in the file");
        }

        using var stream = new MemoryStream(peBytes, writable: false);
        using var pe = new PEReader(stream);
        foreach (var entry in pe.ReadDebugDirectory())
        {
            if (entry.Type == DebugDirectoryEntryType.CodeView && IsUnmappedPath(pe.ReadCodeViewDebugDirectoryData(entry).Path))
            {
                leaks.Add("unmapped symbol path");
            }

            if (entry.Type != DebugDirectoryEntryType.EmbeddedPortablePdb) continue;

            using var provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
            var reader = provider.GetMetadataReader();
            if (reader.Documents.Any(h => IsUnmappedPath(reader.GetString(reader.GetDocument(h).Name))))
            {
                leaks.Add("unmapped source path in the debug data");
            }

            if (reader.CustomDebugInformation.Any(h => reader.GetGuid(reader.GetCustomDebugInformation(h).Kind) == SourceLinkKind))
            {
                leaks.Add("source link entry");
            }
        }

        return leaks;
    }

    // Relative names (source generator output) are fine; anything rooted must be under a mapped "/_" prefix.
    private static bool IsUnmappedPath(string path) =>
        (path.Length > 1 && path[1] == ':') ||
        path.StartsWith('\\') ||
        (path.StartsWith('/') && !path.StartsWith("/_", StringComparison.Ordinal));

    internal static bool HasEmbeddedPdb(byte[] peBytes)
    {
        using var stream = new MemoryStream(peBytes, writable: false);
        using var pe = new PEReader(stream);
        return pe.ReadDebugDirectory().Any(e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
    }

    private static List<string> ReadEmbeddedPdbDocuments(byte[] peBytes)
    {
        var docs = new List<string>();
        using var stream = new MemoryStream(peBytes, writable: false);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            return docs;
        }

        foreach (var entry in pe.ReadDebugDirectory())
        {
            if (entry.Type != DebugDirectoryEntryType.EmbeddedPortablePdb)
            {
                continue;
            }

            using var provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
            var reader = provider.GetMetadataReader();
            foreach (var handle in reader.Documents)
            {
                docs.Add(reader.GetString(reader.GetDocument(handle).Name));
            }
        }

        return docs;
    }

    private static bool ContainsAsciiIgnoreCase(byte[] data, string needle) =>
        ContainsEncodedIgnoreCase(data, Encoding.UTF8.GetBytes(needle.ToLowerInvariant()), step: 1);

    private static bool ContainsUtf16IgnoreCase(byte[] data, string needle) =>
        ContainsEncodedIgnoreCase(data, Encoding.Unicode.GetBytes(needle.ToLowerInvariant()), step: 2);

    private static bool ContainsEncodedIgnoreCase(byte[] data, byte[] needleLower, int step)
    {
        if (needleLower.Length == 0 || data.Length < needleLower.Length) return false;
        byte f0 = needleLower[0];
        byte f0Upper = f0 is >= (byte)'a' and <= (byte)'z' ? (byte)(f0 - 32) : f0;
        var span = data.AsSpan();
        var pos = 0;
        while (pos <= data.Length - needleLower.Length)
        {
            var idx = f0 == f0Upper
                ? span[pos..].IndexOf(f0)
                : span[pos..].IndexOfAny(f0, f0Upper);
            if (idx < 0) return false;
            var candidate = pos + idx;
            if (candidate + needleLower.Length > data.Length) return false;

            var match = true;
            for (var j = 1; j < needleLower.Length; j++)
            {
                var b = data[candidate + j];
                if ((step == 1 || (j & 1) == 0) && b is >= (byte)'A' and <= (byte)'Z')
                    b = (byte)(b + 32);
                if (b != needleLower[j])
                {
                    match = false;
                    break;
                }
            }
            if (match) return true;
            pos = candidate + 1;
        }
        return false;
    }

    private static string FindMainCheckoutRoot(string repoRoot)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = repoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-C");
        psi.ArgumentList.Add(repoRoot);
        psi.ArgumentList.Add("rev-parse");
        psi.ArgumentList.Add("--git-common-dir");

        using var proc = Process.Start(psi);
        if (proc is not null)
        {
            var stdout = proc.StandardOutput.ReadToEnd();
            if (proc.WaitForExit(10_000) && proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout))
            {
                var commonDir = Path.GetFullPath(Path.Combine(repoRoot, stdout.Trim()));
                var parent = Directory.GetParent(commonDir)?.FullName;
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                {
                    return parent;
                }
            }
        }
        return repoRoot;
    }

    private static (int ExitCode, string Stdout, string Stderr) RunDotnet(string workingDir, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start dotnet.");
        var outTask = proc.StandardOutput.ReadToEndAsync();
        var errTask = proc.StandardError.ReadToEndAsync();
        Assert.True(proc.WaitForExit(300_000), "dotnet publish timed out.");
        return (proc.ExitCode, outTask.GetAwaiter().GetResult(), errTask.GetAwaiter().GetResult());
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }
}
