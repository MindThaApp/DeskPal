using System.Diagnostics;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

/// <summary>
/// Portable privacy and performance verification suite that travels with <see cref="CrashReportRedactor"/>:
/// covers all 25 audit probes, the Meeting hand-found probes, feedback preservation, identifier/root preservation,
/// idempotency, and linear-time scaling on 1 MB inputs.
/// </summary>
public sealed class CrashReportRedactorProbeTests
{
    public static TheoryData<string, string, string, string, string[]> TwentyFiveProbes() => new()
    {
        { "user_apos",   "O'Connor", "WS-OCONNOR", @"Failed for O'Connor opening C:\Users\O'Connor\Documents\Client Brief.pdf", ["O'Connor", "Connor", "Client Brief", ".pdf"] },
        { "user_space",  "Jane Doe", "JANE-PC",    @"Failed for Jane Doe opening C:\Users\Jane Doe\Documents\Client Brief.pdf", ["Jane", "Doe", "Client Brief", ".pdf"] },
        { "user_dot",    "j.doe",    "DEV-01",     @"Failed for j.doe opening C:\Users\j.doe\Desktop\plan.pdf", ["j.doe", ".doe", "plan.pdf"] },
        { "user_latin",  "José",     "PC-JOSE",    @"Failed for José opening C:\Users\José\Desktop\datos.txt", ["José", "datos.txt"] },
        { "user_cyr",    "Иван",     "PC-IVAN",    @"Failed for Иван opening C:\Users\Иван\Documents\отчёт.pdf", ["Иван", "отчёт"] },
        { "other_apos",  "Alice",    "PC-ALICE",   @"Access denied on C:\Users\O'Connor\Documents\secret.pdf and D:\Work\O'Connor\tax.xlsx", ["O'Connor", "Connor", "secret.pdf", "tax.xlsx"] },
        { "onedrive",    "Jane Doe", "JANE-PC",    @"Sync error in C:\Users\Jane Doe\OneDrive - Contoso Corp\Documents\Project Alpha\budget 2026.xlsx", ["Jane", "Doe", "Contoso", "Project Alpha", "budget"] },
        { "onedrive_ap", "Alice",    "PC-ALICE",   @"Open failed: C:\Users\O'Connor\OneDrive - Acme Ltd\Desktop\plan.pdf", ["O'Connor", "Connor", "Acme", "plan.pdf"] },
        { "unc_basic",   "Alice",    "PC-ALICE",   @"Timeout reading \\fileserver\Dept Share\O'Connor\secret.docx", ["fileserver", "Dept Share", "O'Connor", "Connor", "secret.docx"] },
        { "unc_ip",      "Alice",    "PC-ALICE",   @"Cannot open \\192.168.1.50\Finance\Jane Doe\payroll.xlsx", ["192.168.1.50", "Finance", "Jane Doe", "payroll.xlsx"] },
        { "unc_dev",     "Alice",    "PC-ALICE",   @"IO error at \\?\UNC\nas01\team share\José\notes.txt", ["nas01", "team share", "José", "notes.txt"] },
        { "unc_json",    "Alice",    "PC-ALICE",   """Error payload: {"path":"\\\\fileserver\\Dept Share\\O'Connor\\secret.docx","p2":"\\\\fileserver\\Dept Share\\Jane Doe\\doc.pdf"}""", ["fileserver", "Dept Share", "O'Connor", "Connor", "secret.docx", "Jane Doe", "doc.pdf"] },
        { "fwd_drive",   "Jane Doe", "JANE-PC",    @"Path C:/Users/Jane Doe/OneDrive - Contoso Corp/file.pdf and C:/Users/O'Connor/j.doe/test.txt", ["Jane", "Doe", "Contoso", "O'Connor", "Connor", "j.doe", "file.pdf", "test.txt"] },
        { "fwd_unc",     "Alice",    "PC-ALICE",   @"Share //fileserver/Dept Share/Jane Doe/secret.docx failed", ["fileserver", "Dept Share", "Jane Doe", "secret.docx"] },
        { "fwd_unix",    "Alice",    "PC-ALICE",   @"File /Users/O'Connor/OneDrive - Acme/budget.pdf missing", ["O'Connor", "Connor", "Acme", "budget.pdf"] },
        { "file_uri1",   "Jane Doe", "JANE-PC",    @"URI file:///C:/Users/Jane%20Doe/Documents/report.pdf failed", ["Jane", "Doe", "report.pdf"] },
        { "file_uri_ap", "Alice",    "PC-ALICE",   @"URI file:///C:/Users/O'Connor/Desktop/notes.txt and file:///C:/Users/%D0%98%D0%B2%D0%B0%D0%BD/Docs/test.pdf", ["O'Connor", "Connor", "notes.txt", "%D0%98", "test.pdf"] },
        { "file_uri_nc", "Alice",    "PC-ALICE",   @"Network URI file://fileserver/Dept%20Share/Jane%20Doe/secret.docx", ["fileserver", "Dept%20Share", "Jane%20Doe", "secret.docx"] },
        { "trunc_od",    "Jane Doe", "JANE-PC",    @"Failed opening C:\Users\Jane Doe\OneDrive - Con", ["Jane", "Doe", "OneDrive", "Con"] },
        { "trunc_ap",    "Alice",    "PC-ALICE",   @"Error at C:\Users\O'Connor\Documents\My Secr", ["O'Connor", "Connor", "My Secr", "Secr"] },
        { "trunc_uri",   "Jane Doe", "JANE-PC",    @"Loading URI file:///C:/Users/Jane%20Doe/Doc", ["Jane", "Doe", "Doc"] },
        { "trunc_unc",   "Alice",    "PC-ALICE",   @"Reading UNC \\fileserver\Dept Sh", ["fileserver", "Dept", "Sh"] },
        { "trunc_m_ap",  "O'Connor", "WS-OCONNOR", @"Failed reading C:\Users\O'Con", ["O'Con", "'Con"] },
        { "trunc_m_sp",  "Jane Doe", "JANE-PC",    @"Failed reading C:\Users\Jane D", ["Jane", "Jane D"] },
        { "trunc_m_cyr", "Иван",     "PC-IVAN",    @"Failed reading C:\Users\Ив", ["Ив"] },
    };

    [Theory]
    [MemberData(nameof(TwentyFiveProbes))]
    public void All25AuditProbes_AreRedactedWithoutLeaksAndAreIdempotent(
        string id,
        string user,
        string machine,
        string input,
        string[] forbiddenFragments)
    {
        var redactor = new CrashReportRedactor(user, machine);
        var once = redactor.Redact(input);
        var twice = redactor.Redact(once);

        Assert.NotNull(once);
        Assert.Equal(once, twice);

        foreach (var fragment in forbiddenFragments)
        {
            Assert.False(
                once.Contains(fragment, StringComparison.OrdinalIgnoreCase),
                $"Probe '{id}' leaked '{fragment}' in '{once}'");
        }
    }

    [Theory]
    [InlineData(@"openedC:\Users\Anna\pay.wav", "opened<path>")]
    [InlineData("openedC:/Users/Anna/pay.wav", "opened<path>")]
    [InlineData("C://Users/Anna/pay.wav", "<path>")]
    [InlineData(@"C:\Users\Pat\The kids' photos.docx", "<path>")]
    [InlineData(@"Opened C:\Users\Pat\The kids' photos.docx today", "Opened <path> today")]
    [InlineData(@"'C:\Users\Pat\file.docx' is locked", "'<path>' is locked")]
    [InlineData(@"C:\Users\Anna Smith\x.pdf", "<path>")]
    [InlineData(@"openedC:\Users\Anna Smith\x.pdf", "opened<path>")]
    [InlineData("see https://example.com then I pressed Stop", "see https://example.com then I pressed Stop")]
    [InlineData("see https://example.com\nfile D:\\Work\\Anna's plan.docx failed", "see https://example.com\nfile <path> failed")]
    public void AddendumProbes_RemoveAttachedAndApostrophePaths_WhileKeepingWebUrls(string input, string expected)
    {
        var redactor = new CrashReportRedactor("Pat", "DESKTOP-PAT");
        Assert.Equal(expected, redactor.Redact(input));
        Assert.Equal(expected, redactor.Redact(expected));
        Assert.Equal(expected, redactor.RedactIdentifier(input));
    }

    [Theory]
    [InlineData("second line from /home/jdoe99/x", "second line from <path>")]
    [InlineData("error in /home/O'Connor/Documents/notes.txt", "error in <path>")]
    [InlineData("truncated /home/Jane D", "truncated <path>")]
    [InlineData("truncated /Users/O'Con", "truncated <path>")]
    [InlineData("Syncing OneDrive - Contoso Corp failed", "Syncing OneDrive failed")]
    [InlineData(@"OneDrive - Contoso Corp\Documents\budget.xlsx", "<path>")]
    [InlineData("OneDrive - Contoso Corp/Documents/budget.xlsx", "<path>")]
    [InlineData("OneDrive - failed to sync", "OneDrive - failed to sync")]
    public void UnixHomesAndOneDriveOrganisationFolders_AreHandledWithoutFalsePositives(string input, string expected)
    {
        var redactor = new CrashReportRedactor("OwnerUser", "DESKTOP-OWNER");
        var output = redactor.Redact(input);
        Assert.Equal(expected, output);
        Assert.Equal(expected, redactor.Redact(output));
    }

    [Fact]
    public void DottedUsernameWithFileLikeSuffix_IsRedactedAsUserNotFile()
    {
        var redactor = new CrashReportRedactor("j.md", "DEV-01");
        Assert.Equal("Failed for <user> on <machine>", redactor.Redact("Failed for j.md on DEV-01"));
    }

    [Fact]
    public void FeedbackText_PreservesNormalSentencesWebAddressesAndQuotedWords()
    {
        var redactor = new CrashReportRedactor("Pat", "DESKTOP-PAT");
        const string feedback = "See https://example.com/docs/guide.pdf then press \"Stop\" and 'Pause' again. Everything worked well at 12:30:45.";
        Assert.Equal(feedback, redactor.Redact(feedback));
    }

    [Fact]
    public void ExceptionsModulesPackagesLineNumbersAndWindowsRoots_StayIntact()
    {
        var redactor = new CrashReportRedactor("OwnerUser", "DESKTOP-OWNER");

        Assert.Equal("System.Text.Json.JsonException", redactor.RedactIdentifier("System.Text.Json.JsonException"));
        Assert.Equal("Newtonsoft.Json", redactor.RedactIdentifier("Newtonsoft.Json"));
        Assert.Equal("MyApp.Core.SettingsStore+<LoadAsync>d__4", redactor.RedactIdentifier("MyApp.Core.SettingsStore+<LoadAsync>d__4"));
        Assert.Equal("System.Text.Json.JsonException", redactor.Redact("System.Text.Json.JsonException"));

        const string trace =
            "System.IO.FileNotFoundException: Could not find file 'C:\\Users\\OwnerUser\\secret.docx'.\n" +
            "   at MyApp.Core.Settings.Load() in /_/src/MyApp.Core/Settings.cs:line 42";
        var scrubbedTrace = redactor.Redact(trace);
        Assert.Contains("System.IO.FileNotFoundException", scrubbedTrace, StringComparison.Ordinal);
        Assert.Contains("MyApp.Core.Settings.Load()", scrubbedTrace, StringComparison.Ordinal);
        Assert.Contains("/_/src/MyApp.Core/Settings.cs:line 42", scrubbedTrace, StringComparison.Ordinal);
        Assert.DoesNotContain("OwnerUser", scrubbedTrace, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", scrubbedTrace, StringComparison.OrdinalIgnoreCase);

        const string windowsPath = @"Loaded C:\Windows\System32\kernel32.dll and C:\Program Files\MyApp\MyApp.dll and C:\Program Files (x86)\Tool\Tool.dll";
        Assert.Equal(windowsPath, redactor.Redact(windowsPath));
    }

    [Fact]
    public void LongInputs_OneMegabyte_FinishInLinearTime()
    {
        var redactor = new CrashReportRedactor("OwnerUser", "DESKTOP-OWNER");

        // 1 MB of adversarial punctuation (dots, apostrophes, quotes, slashes, colons) + 1 MB of repeated paths.
        var adversarial = string.Concat(Enumerable.Repeat("a.b'c\"d/e:f\\g ", 1024 * 1024 / 14));
        var repeatedPaths = string.Concat(Enumerable.Repeat(@"Error opening C:\Users\OwnerUser\Documents\secret.docx; ", 1024 * 1024 / 54));

        // Warmup JIT/regexes once.
        _ = redactor.Redact("warmup C:\\Users\\OwnerUser\\a.txt");

        var sw = Stopwatch.StartNew();
        var r1 = redactor.Redact(adversarial);
        var r2 = redactor.Redact(repeatedPaths);
        sw.Stop();

        Assert.True(r1.Length > 0);
        Assert.DoesNotContain("OwnerUser", r2, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", r2, StringComparison.OrdinalIgnoreCase);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"Expected linear-time completion on 2 x 1 MB inputs, took {sw.Elapsed}");
    }
}
