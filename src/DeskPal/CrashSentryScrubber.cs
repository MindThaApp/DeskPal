using DeskPal.Core;
using Sentry;
using Sentry.Protocol;

namespace DeskPal;

/// <summary>
/// Configures privacy-hardened Sentry options and scrubs crash events and breadcrumbs using <see cref="CrashReportRedactor"/>.
/// Kept free of WinUI types so diagnostics tests exercise it directly without launching the app.
/// </summary>
internal static class CrashSentryScrubber
{
    public const string ConsentTag = "dp.consented";
    public const string LogTailName = "log-tail.txt";

    private static readonly string[] KeptContexts = ["os", "runtime"];

    internal static void ConfigureOptions(
        SentryOptions options,
        string dsn,
        CrashReportingMode mode,
        string release,
        string environment,
        string cacheDirectoryPath,
        Func<SentryEvent, SentryHint, SentryEvent?> beforeSend,
        Func<Breadcrumb, Breadcrumb?> beforeBreadcrumb)
    {
        options.Dsn = dsn;
        options.Debug = false;
        options.SendDefaultPii = false;
        options.IsEnvironmentUser = false;
        options.ServerName = string.Empty;
        options.AutoSessionTracking = CrashReportGate.TracksSessions(mode);
        options.IsGlobalModeEnabled = true;
        options.Release = release;
        options.Environment = environment;
        options.CacheDirectoryPath = cacheDirectoryPath;
        options.InitCacheFlushTimeout = TimeSpan.Zero;
        options.ShutdownTimeout = TimeSpan.FromSeconds(2);
        options.AttachStacktrace = true;
        options.AddInAppInclude("DeskPal");
        options.AddInAppInclude("DeskPal.Core");
        options.SendClientReports = false;
        options.ReportAssembliesMode = ReportAssembliesMode.None;
        options.EnableLogs = false;
        options.TracesSampleRate = 0;
        options.MaxBreadcrumbs = 50;
        // App.xaml.cs reports its own handlers with a source tag.
        options.DisableAppDomainUnhandledExceptionCapture();
        options.DisableUnobservedTaskExceptionCapture();
        options.SetBeforeSend(beforeSend);
        options.SetBeforeBreadcrumb(beforeBreadcrumb);
        options.SetBeforeSendTransaction(static _ => null);
        options.SetBeforeSendFeedback(static _ => null);
    }

    internal static SentryEvent? FilterBeforeSend(
        SentryEvent evt,
        SentryHint hint,
        CrashReportingMode mode,
        CrashReportRedactor redactor,
        Func<bool, Func<string>, bool> admit,
        Func<SentryEvent, string> serialize)
    {
        if (!CrashReportGate.StartsReporter(mode))
        {
            return null;
        }

        try
        {
            var consented = evt.Tags.ContainsKey(ConsentTag);
            if (consented) evt.UnsetTag(ConsentTag);

            // No screenshots, no arbitrary files: only our own redacted log tail, re-scrubbed in case any unredacted line entered.
            var keep = hint.Attachments
                .Where(static a => a.FileName == LogTailName)
                .Select(a => ScrubAttachment(a, redactor))
                .ToList();
            hint.Attachments.Clear();
            foreach (var attachment in keep) hint.Attachments.Add(attachment);

            Scrub(evt, redactor);
            return admit(consented, () => serialize(evt)) ? evt : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Unsure what is in it: it does not go.
            return null;
        }
    }

    internal static Breadcrumb? ScrubBreadcrumb(Breadcrumb? crumb, CrashReportRedactor redactor)
    {
        if (crumb is null) return null;
        if (crumb.Message is { } msg && msg.StartsWith("CRASH", StringComparison.Ordinal)) return null;

        try
        {
            var data = crumb.Data?.ToDictionary(static p => p.Key, p => redactor.Redact(p.Value) ?? string.Empty);
            return new Breadcrumb(
                redactor.Redact(crumb.Message) ?? string.Empty,
                crumb.Type ?? "default",
                data,
                redactor.Redact(crumb.Category),
                crumb.Level);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    internal static void Scrub(SentryEvent evt, CrashReportRedactor Redactor)
    {
        evt.ServerName = null;
        evt.User = new SentryUser();
        evt.Request = new SentryRequest();
        evt.Modules.Clear();
        evt.DebugImages?.Clear();

        if (evt.Contexts.ContainsKey("device"))
        {
            evt.Contexts.Device.Name = null;
            evt.Contexts.Device.DeviceUniqueIdentifier = null;
            evt.Contexts.Device.Timezone = null;
            evt.Contexts.Device.BootTime = null;
        }

        foreach (var key in evt.Contexts.Keys.ToList())
        {
            if (!KeptContexts.Contains(key, StringComparer.Ordinal))
            {
                evt.Contexts.Remove(key);
            }
        }

        if (evt.Contexts.ContainsKey("os"))
        {
            evt.Contexts.OperatingSystem.RawDescription = Redactor.Redact(evt.Contexts.OperatingSystem.RawDescription);
        }

        if (evt.Breadcrumbs is ICollection<Breadcrumb> crumbs)
        {
            var kept = crumbs.Select(b => ScrubBreadcrumb(b, Redactor)).Where(static b => b is not null).Cast<Breadcrumb>().ToList();
            crumbs.Clear();
            foreach (var b in kept) crumbs.Add(b);
        }

        evt.TransactionName = Redactor.Redact(evt.TransactionName);
        evt.Logger = Redactor.Redact(evt.Logger);
        if (evt.Message is { } message)
        {
            message.Message = Redactor.Redact(message.Message);
            message.Formatted = Redactor.Redact(message.Formatted);
            message.Params = null;
        }

        foreach (var exception in evt.SentryExceptions ?? [])
        {
            exception.Value = Redactor.Redact(exception.Value);
            exception.Type = Redactor.RedactIdentifier(exception.Type);
            if (!string.IsNullOrEmpty(exception.Module))
            {
                exception.Module = Redactor.RedactIdentifier(exception.Module);
            }

            if (exception.Mechanism is { } mechanism)
            {
                mechanism.Description = Redactor.Redact(mechanism.Description);
                mechanism.Data.Clear();
            }

            RedactFrames(exception.Stacktrace);
        }

        foreach (var thread in evt.SentryThreads ?? [])
        {
            thread.Name = Redactor.Redact(thread.Name);
            RedactFrames(thread.Stacktrace);
        }

        foreach (var (key, value) in evt.Extra.ToList())
        {
            evt.SetExtra(key, value is string text ? Redactor.Redact(text) : value?.ToString() is { } other ? Redactor.Redact(other) : null);
        }

        foreach (var (key, value) in evt.Tags.ToList())
        {
            evt.SetTag(key, Redactor.Redact(value) ?? string.Empty);
        }

        void RedactFrames(SentryStackTrace? stack)
        {
            foreach (var frame in stack?.Frames ?? [])
            {
                frame.FileName = Redactor.Redact(frame.FileName);
                frame.AbsolutePath = Redactor.Redact(frame.AbsolutePath);
                frame.ContextLine = Redactor.Redact(frame.ContextLine);
                frame.Package = Redactor.RedactIdentifier(frame.Package);
                frame.Module = Redactor.RedactIdentifier(frame.Module);
                frame.Function = Redactor.RedactIdentifier(frame.Function);
                frame.PreContext.Clear();
                frame.PostContext.Clear();
                frame.Vars.Clear();
            }
        }
    }

    private static SentryAttachment ScrubAttachment(SentryAttachment attachment, CrashReportRedactor redactor)
    {
        using var stream = attachment.Content.GetStream();
        using var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var scrubbed = redactor.Redact(reader.ReadToEnd()) ?? string.Empty;
        return new SentryAttachment(
            attachment.Type,
            new ByteAttachmentContent(System.Text.Encoding.UTF8.GetBytes(scrubbed)),
            attachment.FileName,
            attachment.ContentType);
    }
}
