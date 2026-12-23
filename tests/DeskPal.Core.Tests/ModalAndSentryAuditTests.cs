using System.Text.RegularExpressions;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class ModalAndSentryAuditTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void NonTestSource_HasZeroNewContentDialogs()
    {
        var srcDir = Path.Combine(RepoRoot(), "src");
        var hits = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadAllLines(file).Select((line, idx) => (file, line: idx + 1, text: line)))
            .Where(x => Regex.IsMatch(x.text, @"\bnew\s+ContentDialog\b"))
            .Select(x => $"{Path.GetRelativePath(srcDir, x.file)}:{x.line}: {x.text.Trim()}")
            .ToList();

        Assert.Empty(hits);
    }

    [Fact]
    public void CommandPaletteFlyout_UsesLightDismissFlyoutWithoutAsyncVoid()
    {
        var root = RepoRoot();
        var flyoutCs = File.ReadAllText(Path.Combine(root, "src", "DeskPal", "CommandPaletteFlyout.cs"));
        Assert.False(File.Exists(Path.Combine(root, "src", "DeskPal", "CommandPaletteDialog.cs")));

        Assert.Contains("new Flyout", flyoutCs, StringComparison.Ordinal);
        Assert.Contains("LightDismissOverlayMode = LightDismissOverlayMode.Off", flyoutCs, StringComparison.Ordinal);
        Assert.Contains("ShouldConstrainToRootBounds = true", flyoutCs, StringComparison.Ordinal);
        Assert.Contains("VirtualKey.Escape", flyoutCs, StringComparison.Ordinal);
        Assert.DoesNotContain("async void", flyoutCs, StringComparison.Ordinal);
        Assert.DoesNotContain("ContentDialog", flyoutCs, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsPage_UsesReversibleLanguageSheetWithoutAsyncVoidOrDialog()
    {
        var settingsCs = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "SettingsPage.xaml.cs"));
        var pickerCs = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "LanguagePicker.cs"));

        // Batch 5: the inline bar became the language sheet (a card over the dimmed page, no pop-up window); it is still reversible
        // (closing it, or picking the current language again, drops the choice, and the switch keeps its 30 second way back) and never a dialog.
        Assert.Contains("SettingsLanguageSheet", settingsCs, StringComparison.Ordinal);
        Assert.Contains("SettingsLanguageApplyButton", settingsCs, StringComparison.Ordinal);
        Assert.Contains("Language_Sheet_Choice", File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal.Core", "LanguageSheetModel.cs")), StringComparison.Ordinal);
        Assert.Contains("Language_ApplyButton", settingsCs, StringComparison.Ordinal);
        Assert.Contains("picker.CurrentSelected", settingsCs, StringComparison.Ordinal);
        Assert.Contains("scrim.Tapped", settingsCs, StringComparison.Ordinal);
        Assert.Contains("CloseLanguageSheetIfOpen", File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "MainWindow.cs")), StringComparison.Ordinal);
        Assert.Contains("switchTo(language.Tag, true)", settingsCs, StringComparison.Ordinal);
        Assert.DoesNotContain("ContentDialog", settingsCs, StringComparison.Ordinal);
        Assert.DoesNotContain("async void", settingsCs, StringComparison.Ordinal);
        Assert.Contains("CurrentSelected", pickerCs, StringComparison.Ordinal);
    }

    [Fact]
    public void CrashReporting_EnablesAttachStacktrace_StoreBreadcrumb_AndScrubsPreservingFilenamesAndMessages()
    {
        var root = RepoRoot();
        var crashCs = File.ReadAllText(Path.Combine(root, "src", "DeskPal", "CrashReporting.cs"))
            + "\n"
            + File.ReadAllText(Path.Combine(root, "src", "DeskPal", "CrashSentryScrubber.cs"));

        Assert.Contains("options.AttachStacktrace = true;", crashCs, StringComparison.Ordinal);
        Assert.Contains("options.AddInAppInclude(\"DeskPal\");", crashCs, StringComparison.Ordinal);
        Assert.Contains("AddBreadcrumb(message, \"store\")", crashCs, StringComparison.Ordinal);
        Assert.Contains("message.Message = Redactor.Redact(message.Message);", crashCs, StringComparison.Ordinal);
        Assert.Contains("foreach (var thread in evt.SentryThreads ?? [])", crashCs, StringComparison.Ordinal);
        Assert.Contains("RedactFrames(thread.Stacktrace);", crashCs, StringComparison.Ordinal);
        Assert.Contains("frame.FileName = Redactor.Redact(frame.FileName);", crashCs, StringComparison.Ordinal);
        Assert.DoesNotContain("frame.FileName = null", crashCs, StringComparison.Ordinal);
        Assert.DoesNotContain("evt.Message = null", crashCs, StringComparison.Ordinal);
    }

    [Fact]
    public void CrashReportRedactor_PreservesDeterministicPathMapPaths_WhileScrubbingLocalPaths()
    {
        var redactor = new CrashPrivacy.CrashReportRedactor("alice", "WORKSTATION");
        Assert.Equal("/_/src/DeskPal/CrashReporting.cs", redactor.Redact("/_/src/DeskPal/CrashReporting.cs"));
        var scrubbed = redactor.Redact(@"Error in C:\Users\alice\source\DeskPal\Foo.cs on WORKSTATION");
        Assert.NotNull(scrubbed);
        Assert.DoesNotContain("alice", scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WORKSTATION", scrubbed, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReleaseBuild_StackTracesCarryMappedPathsAndLineNumbers()
    {
        try
        {
            _ = CommandPalette.Filter(null!, "");
        }
        catch (Exception ex)
        {
            var trace = ex.StackTrace ?? string.Empty;
            Assert.Contains("ReleaseBuild_StackTracesCarryMappedPathsAndLineNumbers", trace, StringComparison.Ordinal);
#if !DEBUG
            Assert.True(
                trace.Contains("/_p/", StringComparison.Ordinal) || trace.Contains("/_/", StringComparison.Ordinal),
                $"Expected deterministic PathMap prefix in Release stacktrace: {trace}");
            Assert.Contains(":line ", trace, StringComparison.Ordinal);
            var core = typeof(CommandPalette).Assembly.Location;
            var coreBytes = File.ReadAllBytes(core);
            Assert.True(DocsAndPackagingTests.HasEmbeddedPdb(coreBytes), "Release carries embedded debug data");
            Assert.Empty(DocsAndPackagingTests.FindAppDllLeaks(coreBytes));
            Assert.False(File.Exists(Path.ChangeExtension(core, ".pdb")), "Symbol files must not reach the output folder");
            Assert.DoesNotContain(@"C:\Dev\", trace, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(@"C:\Users\", trace, StringComparison.OrdinalIgnoreCase);
#endif
        }
    }
}
