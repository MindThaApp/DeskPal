using CrashPrivacy;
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

    // Stands for the name of a tag, an extra or a breadcrumb value when the name itself held something personal.
    private const string RemovedKey = "removed";

    private static readonly string[] KeptContexts = ["os", "runtime"];

    internal static void ConfigureOptions(
        SentryOptions options,
        string dsn,
        string release,
        string environment,
        string cacheDirectoryPath,
        Func<SentryEvent, SentryHint, SentryEvent?> beforeSend,
        Func<Breadcrumb, Breadcrumb?> beforeBreadcrumb,
        HttpMessageHandler? sender = null)
    {
        options.Dsn = dsn;
        options.Debug = false;
        options.SendDefaultPii = false;
        options.IsEnvironmentUser = false;
        options.ServerName = string.Empty;
        // Nothing goes out at a start or an exit: only a crash or an error sends something.
        options.AutoSessionTracking = false;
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
        // Everything the library sends goes through this one handler.
        if (sender is not null) options.CreateHttpMessageHandler = () => sender;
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
        catch (Exception)
        {
            // Unsure what is in it: it does not go. That includes running out of memory half way.
            return null;
        }
    }

    internal static Breadcrumb? ScrubBreadcrumb(Breadcrumb? crumb, CrashReportRedactor redactor)
    {
        if (crumb is null) return null;
        if (crumb.Message is { } msg && msg.StartsWith("CRASH", StringComparison.Ordinal)) return null;

        try
        {
            var message = redactor.Redact(crumb.Message);
            var type = redactor.Redact(crumb.Type);
            var category = redactor.Redact(crumb.Category);
            var data = crumb.Data is null ? null : ScrubValues(crumb.Data, redactor);
            // A clean one stays as it is, with the time it was made.
            if (message == crumb.Message && type == crumb.Type && category == crumb.Category
                && (data is null || data.SequenceEqual(crumb.Data!))) return crumb;
            return new Breadcrumb(message ?? string.Empty, type ?? "default", data, category, crumb.Level);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // The names can hold as much as the values.
    private static Dictionary<string, string> ScrubValues(IEnumerable<KeyValuePair<string, string>> values, CrashReportRedactor redactor)
    {
        var result = new Dictionary<string, string>();
        foreach (var (key, value) in values) result[CleanKey(key, redactor, result.ContainsKey)] = redactor.Redact(value) ?? string.Empty;
        return result;
    }

    private static string CleanKey(string key, CrashReportRedactor redactor, Func<string, bool> taken)
    {
        if (redactor.Redact(key) == key && !taken(key)) return key;
        var name = RemovedKey;
        for (var i = 2; taken(name); i++) name = $"{RemovedKey}-{i}";
        return name;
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
            evt.Contexts.OperatingSystem.Name = Redactor.Redact(evt.Contexts.OperatingSystem.Name);
            evt.Contexts.OperatingSystem.RawDescription = Redactor.Redact(evt.Contexts.OperatingSystem.RawDescription);
        }

        if (evt.Contexts.ContainsKey("runtime"))
        {
            evt.Contexts.Runtime.Name = Redactor.Redact(evt.Contexts.Runtime.Name);
            evt.Contexts.Runtime.RawDescription = Redactor.Redact(evt.Contexts.Runtime.RawDescription);
            evt.Contexts.Runtime.Identifier = Redactor.Redact(evt.Contexts.Runtime.Identifier);
        }

        // "{{ default }}" and type names stay, so grouping only changes where a fingerprint held something personal.
        if (evt.Fingerprint is { Count: > 0 } fingerprint)
        {
            evt.SetFingerprint(fingerprint.Select(f => Redactor.Redact(f)).ToArray());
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
                mechanism.Type = Redactor.Redact(mechanism.Type);
                mechanism.Description = Redactor.Redact(mechanism.Description);
                mechanism.Source = Redactor.Redact(mechanism.Source);
                mechanism.HelpLink = Redactor.Redact(mechanism.HelpLink);
                mechanism.Meta.Clear();
                mechanism.Data.Clear();
            }

            RedactFrames(exception.Stacktrace);
        }

        foreach (var thread in evt.SentryThreads ?? [])
        {
            thread.Name = Redactor.Redact(thread.Name);
            RedactFrames(thread.Stacktrace);
        }

        // An extra has no public way out but its own dictionary. When that is not there, the event is dropped (see FilterBeforeSend).
        var extras = (IDictionary<string, object?>)evt.Extra;
        var extraValues = extras.ToList();
        extras.Clear();
        foreach (var (key, value) in extraValues)
        {
            extras[CleanKey(key, Redactor, extras.ContainsKey)] = Redactor.Redact(value?.ToString());
        }

        var tags = evt.Tags.ToList();
        foreach (var (key, _) in tags) evt.UnsetTag(key);
        foreach (var (key, value) in ScrubValues(tags, Redactor)) evt.SetTag(key, value);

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
        var scrubbed = redactor.RedactLog(reader.ReadToEnd());
        return new SentryAttachment(
            attachment.Type,
            new ByteAttachmentContent(System.Text.Encoding.UTF8.GetBytes(scrubbed)),
            attachment.FileName,
            attachment.ContentType);
    }
}
