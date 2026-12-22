using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class CrashReportRedactorEdgeTests
{
    private static CrashReportRedactor MakeRedactor() =>
        new(@"C:\Users\Alice", "Alice", "WORKSTATION-7", @"C:\Apps\DeskPal", [@"C:\Windows", @"C:\Program Files"]);

    [Fact]
    public void Redact_NullOrEmptyReturnsInputUnchanged()
    {
        var r = MakeRedactor();
        Assert.Equal("", r.Redact(""));
        Assert.Null(r.Redact(null));
    }

    [Fact]
    public void Redact_ReplacesUserProfileAndAppDirectoryAndNames()
    {
        var r = MakeRedactor();
        var input = @"Failed for Alice on WORKSTATION-7 at C:\Users\Alice\Documents\secret.docx in C:\Apps\DeskPal\DeskPal.dll";
        var output = r.Redact(input)!;

        Assert.DoesNotContain("Alice", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WORKSTATION-7", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(CrashReportRedactor.UserToken, output);
        Assert.Contains(CrashReportRedactor.MachineToken, output);
        Assert.Contains(CrashReportRedactor.ProfileToken, output);
        Assert.Contains(CrashReportRedactor.AppToken, output);
        Assert.Contains(".docx", output);
    }

    [Fact]
    public void Redact_PreservesWindowsAndProgramFilesRoots()
    {
        var r = MakeRedactor();
        var input = @"Loaded C:\Windows\System32\kernel32.dll";
        var output = r.Redact(input)!;
        Assert.Contains(@"C:\Windows\System32\kernel32.dll", output);
    }

    [Theory]
    [InlineData("Connected to 192.168.1.42:8080", true)]
    [InlineData("Host 10.0.0.1 failed", true)]
    [InlineData("Peer 2001:db8::1 closed", true)]
    [InlineData("Peer fe80::1ff:fe23:4567:890a closed", true)]
    public void Redact_ScrubsIpv4AndIpv6Addresses(string input, bool shouldContainIpToken)
    {
        var output = MakeRedactor().Redact(input)!;
        Assert.Equal(shouldContainIpToken, output.Contains(CrashReportRedactor.IpToken));
    }

    [Theory]
    [InlineData("DeskPal, Version=1.3.3.0, Culture=neutral")]
    [InlineData("Logged at 12:30:45 UTC")]
    public void Redact_PreservesAssemblyVersionsAndClockTimes(string input)
    {
        var output = MakeRedactor().Redact(input)!;
        Assert.Equal(input, output);
    }

    [Theory]
    [InlineData("Opened 'Quarterly plan.docx'")]
    [InlineData("Opened \u201CQuarterly plan.docx\u201D")]
    [InlineData("Saved \u2018secret notes.txt\u2019")]
    [InlineData("Saved report_2026.pdf")]
    [InlineData("Saved my.secret.pdf")]
    [InlineData("Read Q4.2026.xlsx")]
    [InlineData("Attached holiday-2026[1].jpeg")]
    [InlineData("Read budget.xlsx")]
    [InlineData("Parsed notes.json")]
    [InlineData("Archived backup.zip")]
    [InlineData("Attached photo.png")]
    public void Redact_ScrubsBareAndQuotedDocumentNamesKeepingExtension(string input)
    {
        var output = MakeRedactor().Redact(input)!;
        Assert.Contains(CrashReportRedactor.FileToken, output);
        Assert.DoesNotContain("Quarterly", output);
        Assert.DoesNotContain("secret", output);
        Assert.DoesNotContain("holiday", output);
    }

    [Fact]
    public void Redact_ScrubsEmailsWhilePreservingReleaseTag()
    {
        var output = MakeRedactor().Redact("User alice@contoso.com hit error in deskpal@1.3.6")!;
        Assert.DoesNotContain("alice@contoso.com", output);
        Assert.Contains(CrashReportRedactor.EmailToken, output);
        Assert.Contains("deskpal@1.3.6", output);
    }

    [Fact]
    public void Redact_ScrubsUncServerAndShare()
    {
        var output = MakeRedactor().Redact(@"Could not read \\fileserver01\finance\q4.xlsx")!;
        Assert.DoesNotContain("fileserver01", output);
        Assert.DoesNotContain("finance", output);
        Assert.Contains(CrashReportRedactor.ServerToken, output);
        Assert.Contains(CrashReportRedactor.ShareToken, output);
    }

    [Theory]
    [InlineData(@"Error for Alice on WORKSTATION-7 at C:\Users\Alice\Desktop\tax.pdf from 10.1.2.3")]
    [InlineData(@"User alice@contoso.com opened my.secret.pdf and 'Quarterly plan.docx'")]
    [InlineData(@"UNC \\corp-nas\hr\salaries.xlsx failed")]
    [InlineData(@"Plain message with no PII")]
    [InlineData(@"C:\Windows\System32\ntdll.dll Version=1.0.0.0")]
    public void Redact_IsIdempotent(string input)
    {
        var r = MakeRedactor();
        var once = r.Redact(input);
        var twice = r.Redact(once);
        Assert.Equal(once, twice);
    }
}
