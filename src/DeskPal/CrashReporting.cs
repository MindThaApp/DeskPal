using System.Text;
using System.Text.Json;
using CrashPrivacy;
using DeskPal.Core;
using Sentry;
using Sentry.Protocol;

namespace DeskPal;

/// <summary>
/// Crash reports through Sentry (EU region), behind the consent gate and the redaction in Core, as in Files Portal:
/// On (the default): reports go out as they happen. Off (Never): the SDK is never started and nothing is kept. Reports that were
/// queued while the old "ask first" setting was in force are never sent; they stay in the app's own pending folder until the user turns reporting off. Every event passes <see cref="BeforeSend"/>:
/// paths, the user name and the PC name are replaced, the server name and user details are dropped, and only our own redacted
/// log tail stays attached. No performance tracing, and nothing is sent at a start or an exit.
/// </summary>
internal sealed class CrashReporting
{
    // The project's public client key: it can only submit events.
    private const string Dsn = "https://27eff5636a3fd2ce839b077f4cff6c7a@o4512289248706560.ingest.de.sentry.io/4512413434576976";
    private const string ConsentTag = CrashSentryScrubber.ConsentTag;
    private const string LogTailName = CrashSentryScrubber.LogTailName;
    private const int LogTailLines = 200;

#if DEBUG
    private const bool DevBuild = true;
#else
    private const bool DevBuild = false;
#endif

    private static readonly string BetaTag = System.Reflection.Assembly.GetEntryAssembly()?
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>()
        .FirstOrDefault(static a => a.Key == "DpBetaTag")?.Value ?? string.Empty;

    public static string ReleaseText => CrashReportRelease.Release(System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0", BetaTag);

    private static readonly CrashReportRedactor Redactor = CrashReportRedactor.ForThisPc();
    private static readonly CrashReportOutbox Outbox = new(new PendingCrashReports(Path.Combine(AppData.Dir, "CrashReports", "pending")));
    // Reports an older build could not send were cleaned with older rules, so they are removed before a start and never go out.
    private static readonly CrashReporterRun Run = new(StartSdk, static () => CrashReportCache.RemoveOlder(AppData.Dir), DropWaiting, static line => Logger.Log(line));

    // Only a field of the run: reading it never loads the SDK.
    public static bool IsRunning => Run.IsRunning;

    private static bool TakesReports => Run.TakesReports;

    public static int PendingCount => Outbox.Pending.Count;

    // The user switched reports off: call it before saving that. Nothing leaves any more once this returns; the SDK is stopped and
    // what waited is deleted on a worker. The pipeline check keeps sending whatever the setting says.
    public static void TurnOff()
    {
        if (!AppData.DebugCrash) ApplyInBackground(CrashReportingMode.Never);
    }

    // The user chose on: call it before saving that.
    public static void TurnOn() => Run.TurnOn();

    // For a switch flipped on the UI thread; see CrashReporterRun.ApplyInBackground.
    public static void ApplyInBackground(CrashReportingMode mode) => _ = Run.ApplyInBackground(mode);

    public static void Apply(CrashReportingMode mode) => Run.Apply(mode);

    // With reports on, the SDK still gets its moment to send what waits.
    public static void Shutdown() => Run.Shutdown();

    // Nothing kept: what waited for consent and what the SDK had cached go too.
    private static void DropWaiting()
    {
        Outbox.DiscardPending();
        CrashReportCache.RemoveAll(AppData.Dir);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static IDisposable StartSdk(CrashSendGate gate) => SentrySdk.Init(options =>
    {
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";
        CrashSentryScrubber.ConfigureOptions(
            options,
            Dsn,
            CrashReportRelease.Release(version, BetaTag),
            CrashReportRelease.Environment(DevBuild || AppData.IsDebugRun),
            CrashReportCache.Folder(AppData.Dir),
            BeforeSend,
            RedactBreadcrumb);
        // Last: it wraps what the lines above set.
        gate.Attach(options);
    });

    public static void CaptureCrash(Exception? exception, string source, bool handled)
    {
        if (!TakesReports || exception is null) return;
        try
        {
            Capture(exception, source, handled);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Reporting a crash must never be the next crash.
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Capture(Exception exception, string source, bool handled)
    {
        exception.Data[Mechanism.HandledKey] = handled;
        exception.Data[Mechanism.MechanismKey] = source;
        var tail = ReadLogTail();
        SentrySdk.CaptureException(exception, scope =>
        {
            scope.SetTag("source", source);
            if (tail.Length > 0) scope.AddAttachment(Encoding.UTF8.GetBytes(tail), LogTailName, AttachmentType.Default, "text/plain");
        });
        // A fatal crash ends the process next: let the event leave (or reach the outbox) first.
        if (!handled) SentrySdk.Flush(TimeSpan.FromSeconds(2));
    }

    public static void Breadcrumb(string message)
    {
        if (!TakesReports) return;
        try { AddBreadcrumb(message, "deskpal"); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    public static void StoreBreadcrumb(string message)
    {
        if (!TakesReports) return;
        try { AddBreadcrumb(message, "store"); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void AddBreadcrumb(string message, string category)
    {
        if (message.StartsWith("CRASH", StringComparison.Ordinal)) return;
        var firstLine = message.Split('\n', 2)[0].Trim();
        var line = Redactor.Redact(firstLine) ?? string.Empty;
        SentrySdk.AddBreadcrumb(line.Length > 200 ? line[..200] : line, category);
    }

    private static string ReadLogTail()
    {
        try
        {
            var path = Path.Combine(AppData.Dir, "logs", "deskpal.log");
            if (!File.Exists(path)) return string.Empty;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var queue = new Queue<string>();
            while (reader.ReadLine() is { } line)
            {
                queue.Enqueue(line);
                if (queue.Count > LogTailLines) queue.Dequeue();
            }
            return Redactor.RedactLog(string.Join(Environment.NewLine, queue));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private static SentryEvent? BeforeSend(SentryEvent evt, SentryHint hint) =>
        CrashSentryScrubber.FilterBeforeSend(
            evt,
            hint,
            Run.Mode,
            Redactor,
            (consented, serialize) => Outbox.Admit(Run.Mode, consented, serialize),
            Serialize);

    private static Breadcrumb? RedactBreadcrumb(Breadcrumb crumb) =>
        CrashSentryScrubber.ScrubBreadcrumb(crumb, Redactor);

    private static string Serialize(SentryEvent evt)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            evt.WriteTo(writer, null);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
