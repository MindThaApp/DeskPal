using System.Net;
using System.Text;
using DeskPal.Core;
using Sentry;
using Sentry.Protocol;

namespace DeskPal.Diagnostics.Tests;

public sealed class CrashSentryScrubberTests
{
    private static CrashReportRedactor MakeRedactor() =>
        new(@"C:\Users\Alice", "Alice", "WORKSTATION-7", @"C:\Apps\DeskPal", [@"C:\Windows", @"C:\Program Files"]);

    [Fact]
    public async Task ConfigureOptions_EnforcesPrivacyHardeningAndDropsTransactionsAndFeedback()
    {
        var recorder = new RecordingHandler();
        var options = new SentryOptions
        {
            CreateHttpMessageHandler = () => recorder,
        };
        CrashSentryScrubber.ConfigureOptions(
            options,
            "https://public@example.invalid/1",
            CrashReportingMode.Always,
            "deskpal@1.3.6",
            "beta",
            Path.Combine(Path.GetTempPath(), "dp-outbox-test-" + Guid.NewGuid().ToString("N")),
            (e, _) =>
            {
                CrashSentryScrubber.Scrub(e, MakeRedactor());
                return e;
            },
            b => CrashSentryScrubber.ScrubBreadcrumb(b, MakeRedactor()));

        Assert.False(options.Debug);
        Assert.False(options.SendDefaultPii);
        Assert.False(options.IsEnvironmentUser);
        Assert.Equal(string.Empty, options.ServerName);
        Assert.True(options.AutoSessionTracking); // Always: the same as before the hardening
        Assert.False(options.SendClientReports);
        Assert.Equal(ReportAssembliesMode.None, options.ReportAssembliesMode);
        Assert.False(options.EnableLogs);
        Assert.Equal(0, options.TracesSampleRate);

        using var client = new SentryClient(options);
        client.CaptureFeedback(new SentryFeedback("Alice feedback", "alice@contoso.com"), out var fbResult);
        Assert.NotEqual(CaptureFeedbackResult.Success, fbResult);

        var tx = new SentryTransaction("AliceTx", "ui.load");
        client.CaptureTransaction(tx);

        client.CaptureException(new InvalidOperationException(@"Cannot open C:\Users\Alice\secret.docx"));
        await client.FlushAsync(TimeSpan.FromSeconds(5));

        var payload = recorder.Body;
        Assert.DoesNotContain("Alice", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"modules\"", payload);
        Assert.DoesNotContain("AliceTx", payload);
    }

    [Fact]
    public void Scrub_ClearsModulesDebugImagesUserDeviceIdentifiersAndUnknownContexts()
    {
        var redactor = MakeRedactor();
        var evt = new SentryEvent
        {
            ServerName = "WORKSTATION-7",
            Logger = @"C:\Users\Alice\DeskPal.log",
            TransactionName = @"C:\Users\Alice\notes.txt",
            Message = new SentryMessage
            {
                Message = @"Failed opening 'Quarterly plan.docx' for Alice (alice@contoso.com)",
                Formatted = @"Failed opening 'Quarterly plan.docx' for Alice",
                Params = ["Alice"],
            },
            User = new SentryUser
            {
                Id = "install-guid-1234",
                Username = "Alice",
                Email = "alice@contoso.com",
                IpAddress = "192.168.1.10",
                Other = new Dictionary<string, string> { ["account"] = "Alice" },
            },
            Request = new SentryRequest { Url = "https://example.invalid/secret?token=abc" },
        };
        evt.SetFingerprint(["Alice", @"C:\Users\Alice\secret.docx"]);
        evt.Modules["Private.Plugin"] = "1.0.0";
        evt.DebugImages = [new DebugImage { CodeFile = @"C:\Users\Alice\secret.dll", DebugFile = @"C:\Users\Alice\secret.pdb" }];

        evt.Contexts["os"] = new Sentry.Protocol.OperatingSystem { Name = "Windows", RawDescription = @"Windows on WORKSTATION-7 for Alice" };
        evt.Contexts["runtime"] = new Sentry.Protocol.Runtime { Name = ".NET", Version = "10.0" };
        evt.Contexts["device"] = new Device
        {
            Name = "WORKSTATION-7",
            DeviceUniqueIdentifier = "hw-id-999",
            Timezone = TimeZoneInfo.Utc,
            BootTime = DateTimeOffset.UtcNow,
        };
        evt.Contexts["app"] = new Sentry.Protocol.App { Identifier = "secret-app" };
        evt.Contexts["custom"] = new Dictionary<string, string> { ["path"] = @"C:\Users\Alice\doc.pdf" };

        evt.AddBreadcrumb(new Breadcrumb(
            @"Opened C:\Users\Alice\Documents\budget.xlsx",
            "default",
            new Dictionary<string, string> { ["file"] = "report_2026.pdf" },
            @"C:\Users\Alice"));

        var frame = new SentryStackFrame
        {
            FileName = @"C:\Users\Alice\src\View.cs",
            AbsolutePath = @"C:\Users\Alice\src\View.cs",
            ContextLine = "Open(\"secret.docx\")",
            Package = @"C:\Users\Alice\app.dll",
        };
        frame.PreContext.Add("var u = \"Alice\";");
        frame.PostContext.Add("var p = \"secret.docx\";");
        frame.Vars["user"] = "Alice";

        evt.SentryExceptions =
        [
            new SentryException
            {
                Type = "System.IO.IOException",
                Value = @"Cannot open C:\Users\Alice\Desktop\tax.pdf or secret.docx",
                Module = @"C:\Users\Alice\app.dll",
                Mechanism = new Mechanism
                {
                    Type = "AppDomain.UnhandledException",
                    Description = @"Failed for Alice on WORKSTATION-7",
                    Data = { ["file"] = @"C:\Users\Alice\tax.pdf" },
                },
                Stacktrace = new SentryStackTrace { Frames = [frame] },
            },
        ];
        evt.SentryThreads =
        [
            new SentryThread
            {
                Name = @"Worker for Alice",
                Stacktrace = new SentryStackTrace { Frames = [new SentryStackFrame { FileName = @"C:\Users\Alice\worker.cs" }] },
            },
        ];
        evt.SetExtra("detail", @"User Alice opened C:\Users\Alice\plan.docx");
        evt.SetTag("source", @"C:\Users\Alice\app");

        CrashSentryScrubber.Scrub(evt, redactor);

        Assert.Null(evt.ServerName);
        Assert.Null(evt.User.Id);
        Assert.Null(evt.User.Username);
        Assert.Null(evt.User.Email);
        Assert.Null(evt.User.IpAddress);
        Assert.Empty(evt.User.Other);
        Assert.Null(evt.Request.Url);
        Assert.Equal(["Alice", @"C:\Users\Alice\secret.docx"], evt.Fingerprint); // grouping must not change
        Assert.Empty(evt.Modules);
        Assert.Empty(evt.DebugImages);

        Assert.Equal(["os", "runtime"], evt.Contexts.Keys.OrderBy(static k => k).ToArray());
        Assert.DoesNotContain("Alice", evt.Contexts.OperatingSystem.RawDescription);
        Assert.DoesNotContain("WORKSTATION-7", evt.Contexts.OperatingSystem.RawDescription);
        Assert.Null(evt.Contexts.Device.Name);
        Assert.Null(evt.Contexts.Device.DeviceUniqueIdentifier);
        Assert.Null(evt.Contexts.Device.Timezone);
        Assert.Null(evt.Contexts.Device.BootTime);

        var ex = Assert.Single(evt.SentryExceptions!);
        Assert.DoesNotContain("Alice", ex.Value);
        Assert.DoesNotContain("tax", ex.Value);
        Assert.DoesNotContain("secret", ex.Value);
        Assert.DoesNotContain("Alice", ex.Module);
        Assert.DoesNotContain("Alice", ex.Mechanism!.Description);
        Assert.Empty(ex.Mechanism.Data);

        var scrubbedFrame = Assert.Single(ex.Stacktrace!.Frames);
        Assert.DoesNotContain("Alice", scrubbedFrame.FileName);
        Assert.DoesNotContain("Alice", scrubbedFrame.AbsolutePath);
        Assert.DoesNotContain("secret", scrubbedFrame.ContextLine);
        Assert.DoesNotContain("Alice", scrubbedFrame.Package);
        Assert.Empty(scrubbedFrame.PreContext);
        Assert.Empty(scrubbedFrame.PostContext);
        Assert.Empty(scrubbedFrame.Vars);

        var crumb = Assert.Single(evt.Breadcrumbs);
        Assert.DoesNotContain("Alice", crumb.Message);
        Assert.DoesNotContain("budget", crumb.Message);
        Assert.DoesNotContain("Alice", crumb.Category);
        Assert.DoesNotContain("report_2026", crumb.Data!["file"]);
        Assert.DoesNotContain("Alice", evt.Extra["detail"] as string);
        Assert.DoesNotContain("Alice", evt.Tags["source"]);
    }

    [Fact]
    public void ScrubBreadcrumb_DropsCrashLinesAndRedactsCategoryAndData()
    {
        var redactor = MakeRedactor();
        Assert.Null(CrashSentryScrubber.ScrubBreadcrumb(new Breadcrumb("CRASH AppDomain: Alice", "error"), redactor));

        var scrubbed = CrashSentryScrubber.ScrubBreadcrumb(
            new Breadcrumb(
                @"Opened budget.xlsx at C:\Users\Alice\docs\plan.pdf",
                "default",
                new Dictionary<string, string> { ["user"] = "Alice", ["file"] = "notes.txt" },
                @"C:\Users\Alice"),
            redactor);

        Assert.NotNull(scrubbed);
        Assert.DoesNotContain("Alice", scrubbed!.Message);
        Assert.DoesNotContain("budget", scrubbed.Message);
        Assert.DoesNotContain("plan", scrubbed.Message);
        Assert.DoesNotContain("Alice", scrubbed.Category);
        Assert.DoesNotContain("Alice", scrubbed.Data!["user"]);
        Assert.DoesNotContain("notes", scrubbed.Data["file"]);
    }

    [Fact]
    public void FilterBeforeSend_DropsWhenNeverAndStripsUnexpectedAttachments()
    {
        var redactor = MakeRedactor();
        var evt = new SentryEvent { Message = new SentryMessage { Message = "hello" } };
        var hint = new SentryHint();
        hint.AddAttachment([1, 2, 3], "screenshot.png");
        hint.AddAttachment("log line for Alice at C:\\Users\\Alice\\secret.docx"u8.ToArray(), CrashSentryScrubber.LogTailName);

        var dropped = CrashSentryScrubber.FilterBeforeSend(
            evt, hint, CrashReportingMode.Never, redactor, static (_, _) => true, static _ => "{}");
        Assert.Null(dropped);

        var sent = CrashSentryScrubber.FilterBeforeSend(
            evt, hint, CrashReportingMode.Always, redactor, static (_, _) => true, static _ => "{}");
        Assert.NotNull(sent);
        var kept = Assert.Single(hint.Attachments);
        Assert.Equal(CrashSentryScrubber.LogTailName, kept.FileName);
        using var reader = new StreamReader(kept.Content.GetStream(), Encoding.UTF8);
        var attachmentText = reader.ReadToEnd();
        Assert.DoesNotContain("Alice", attachmentText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret.docx", attachmentText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("System.Text.Json.JsonException")]
    [InlineData("System.Xml.XmlException")]
    [InlineData("System.IO.FileNotFoundException")]
    public void Scrub_LeavesExceptionTypesModulesAndPackagesAlone(string typeName)
    {
        var evt = new SentryEvent();
        var frame = new SentryStackFrame { Package = "Newtonsoft.Json", Module = typeName };
        evt.SentryExceptions =
        [
            new SentryException { Type = typeName, Module = "System.Text.Json", Value = "x", Stacktrace = new SentryStackTrace { Frames = [frame] } },
        ];

        CrashSentryScrubber.Scrub(evt, MakeRedactor());

        var ex = Assert.Single(evt.SentryExceptions!);
        Assert.Equal(typeName, ex.Type);
        Assert.Equal("System.Text.Json", ex.Module);
        Assert.Equal("Newtonsoft.Json", Assert.Single(ex.Stacktrace!.Frames).Package);
    }

    [Theory]
    [InlineData(CrashReportingMode.Always, true)]
    [InlineData(CrashReportingMode.Ask, false)]
    public void ConfigureOptions_TracksSessionsOnlyWhenAlways(CrashReportingMode mode, bool expected)
    {
        var options = new SentryOptions();
        CrashSentryScrubber.ConfigureOptions(options, "https://public@example.invalid/1", mode, "deskpal@1.3.6", "beta",
            Path.Combine(Path.GetTempPath(), "dp-outbox-test-" + Guid.NewGuid().ToString("N")), static (e, _) => e, static b => b);
        Assert.Equal(expected, options.AutoSessionTracking);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly StringBuilder _body = new();
        public string Body => _body.ToString();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                _body.AppendLine(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":\"00000000000000000000000000000000\"}", Encoding.UTF8, "application/json"),
            };
        }
    }
}
