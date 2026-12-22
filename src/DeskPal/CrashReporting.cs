using System.Text;
using System.Text.Json;
using DeskPal.Core;
using Sentry;
using Sentry.Protocol;

namespace DeskPal;

/// <summary>
/// Crash reports through Sentry (EU region), behind the consent gate and the redaction in Core, as in Files Portal:
/// On (the default): reports go out as they happen. Off (Never): the SDK is never started and nothing is kept. Reports that were
/// queued while the old "ask first" setting was in force are never sent; they stay in the app's own pending folder until the user turns reporting off. Every event passes <see cref="BeforeSend"/>:
/// paths, the user name and the PC name are replaced, the server name and user details are dropped, and only our own redacted
/// log tail stays attached. No performance tracing.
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

    private static readonly object Gate = new();
    private static readonly object ChainGate = new();
    private static Task _chain = Task.CompletedTask;
    private static readonly CrashReportRedactor Redactor = CrashReportRedactor.ForThisPc(AppContext.BaseDirectory);
    private static readonly CrashReportOutbox Outbox = new(new PendingCrashReports(Path.Combine(AppData.Dir, "CrashReports", "pending")));
    private static readonly string OutboxFolder = Path.Combine(AppData.Dir, "CrashReports", "Outbox");
    private static IDisposable? _sdk;
    private static CrashReportingMode _mode = CrashReportingMode.Never;
    private static bool _shutDown;

    // Only our own field: reading it never loads the SDK.
    public static bool IsRunning => _sdk is not null;

    public static int PendingCount => Outbox.Pending.Count;

    // For a switch flipped on the UI thread: the SDK shutdown waits up to 2 s to flush, so it runs on a worker. Calls run
    // one after the other in the order made, so the last mode wins.
    public static void ApplyInBackground(CrashReportingMode mode)
    {
        lock (ChainGate)
        {
            _chain = _chain.ContinueWith(_ =>
            {
                try { Apply(mode); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Logger.Log("crash reporting change failed: " + ex.GetType().Name); }
            }, TaskScheduler.Default);
        }
    }

    public static void Apply(CrashReportingMode mode)
    {
        lock (Gate)
        {
            if (_shutDown) return;
            if (_sdk is not null && _mode == mode) return;
            _mode = mode;
            _sdk?.Dispose();
            _sdk = null;

            if (!CrashReportGate.StartsReporter(mode))
            {
                // Nothing kept: what waited for consent and what the SDK had cached go too.
                Outbox.DiscardPending();
                TryDeleteFolder(OutboxFolder);
                return;
            }

            try { _sdk = StartSdk(mode); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Logger.Log("crash reporting failed to start: " + ex.GetType().Name);
            }
        }
    }

    public static void Shutdown()
    {
        lock (Gate)
        {
            _shutDown = true;
            try { _sdk?.Dispose(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Logger.Log("crash reporting shutdown failed: " + ex.GetType().Name); }
            _sdk = null;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static IDisposable StartSdk(CrashReportingMode mode) => SentrySdk.Init(options =>
    {
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";
        CrashSentryScrubber.ConfigureOptions(
            options,
            Dsn,
            mode,
            CrashReportRelease.Release(version, BetaTag),
            CrashReportRelease.Environment(DevBuild || AppData.IsDebugRun),
            OutboxFolder,
            BeforeSend,
            RedactBreadcrumb);
    });

    public static void CaptureCrash(Exception? exception, string source, bool handled)
    {
        if (!IsRunning || !CrashReportGate.StartsReporter(_mode) || exception is null) return;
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
        if (!IsRunning || !CrashReportGate.StartsReporter(_mode)) return;
        try { AddBreadcrumb(message, "deskpal"); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    public static void StoreBreadcrumb(string message)
    {
        if (!IsRunning || !CrashReportGate.StartsReporter(_mode)) return;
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
            return Redactor.Redact(string.Join(Environment.NewLine, queue)) ?? string.Empty;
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
            _mode,
            Redactor,
            (consented, serialize) => Outbox.Admit(_mode, consented, serialize),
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

    // Only the SDK cache folder this app created.
    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
