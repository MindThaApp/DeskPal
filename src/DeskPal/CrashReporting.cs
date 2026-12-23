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

    private static readonly object Gate = new();
    private static readonly object ChainGate = new();
    private static Task _chain = Task.CompletedTask;
    private static readonly CrashReportRedactor Redactor = CrashReportRedactor.ForThisPc();
    private static readonly CrashReportOutbox Outbox = new(new PendingCrashReports(Path.Combine(AppData.Dir, "CrashReports", "pending")));
    private static IDisposable? _sdk;
    private static CrashReportingMode _mode = CrashReportingMode.Never;
    // What was asked for last, under ChainGate; _mode follows when its turn comes.
    private static CrashReportingMode? _asked;
    // The SDK was asked to start and did not. Only the user's own "on" tries that again (see TurnOn), not every settings change.
    private static volatile bool _startFailed;
    private static readonly CrashSendSwitch Sender = new();
    private static bool _shutDown;

    // Only our own field: reading it never loads the SDK.
    public static bool IsRunning => _sdk is not null;

    private static bool TakesReports => IsRunning && Sender.IsOpen && CrashReportGate.StartsReporter(_mode);

    public static int PendingCount => Outbox.Pending.Count;

    // The user switched reports off: call it before saving that. Nothing leaves any more once this returns; the SDK is stopped and
    // what waited is deleted on a worker. The pipeline check keeps sending whatever the setting says.
    public static void TurnOff()
    {
        if (!AppData.DebugCrash) ApplyInBackground(CrashReportingMode.Never);
    }

    // The user chose on: call it before saving that. When the last start failed, the change that follows starts the SDK again, although
    // on was asked for before.
    public static void TurnOn()
    {
        lock (ChainGate)
            if (_startFailed && _asked == CrashReportingMode.Always) _asked = null;
    }

    // For a switch flipped on the UI thread: starting and stopping the SDK takes time, so it runs on a worker. Calls run
    // one after the other in the order made, so the last mode wins. Only the sending stops at once, on the caller's thread.
    public static void ApplyInBackground(CrashReportingMode mode)
    {
        lock (ChainGate)
        {
            if (_asked == mode) return;
            _asked = mode;
            var ask = Sender.Ask(CrashReportGate.StartsReporter(mode));
            _chain = _chain.ContinueWith(_ =>
            {
                try { ApplyNow(mode, ask); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Logger.Log("crash reporting change failed: " + ex.GetType().Name); }
            }, TaskScheduler.Default);
        }
    }

    public static void Apply(CrashReportingMode mode)
    {
        int ask;
        lock (ChainGate)
        {
            _asked = mode;
            ask = Sender.Ask(CrashReportGate.StartsReporter(mode));
        }
        ApplyNow(mode, ask);
    }

    private static void ApplyNow(CrashReportingMode mode, int ask)
    {
        lock (Gate)
        {
            if (_shutDown) return;
            // An SDK whose gate was closed never sends again, so it is not kept.
            if (_sdk is not null && _mode == mode && Sender.IsOpen) return;
            _mode = mode;
            _startFailed = false;
            StopSdk();

            if (!CrashReportGate.StartsReporter(mode))
            {
                DropWaiting();
                return;
            }

            // Reports an older build could not send were cleaned with older rules, so they never go out.
            CrashReportCache.RemoveOlder(AppData.Dir);
            // The gate is in place before the start, which can already send. None when reports were switched off meanwhile.
            if (Sender.Open(ask) is not { } gate) return;
            _startFailed = true; // until it has started, whatever goes wrong
            try
            {
                _sdk = StartSdk(gate);
                _startFailed = false;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Logger.Log("crash reporting failed to start: " + ex.GetType().Name);
            }
        }
    }

    // With reports on, the SDK still gets its moment to send what waits.
    public static void Shutdown()
    {
        bool off;
        lock (ChainGate) off = _asked == CrashReportingMode.Never;
        lock (Gate)
        {
            _shutDown = true;
            StopSdk();
            // Switched off just before the exit: the worker had no turn yet, and nothing may wait for the next start.
            if (off && _mode != CrashReportingMode.Never) DropWaiting();
        }
    }

    // Under Gate. Without a closed gate the SDK first sends its queue, for up to ShutdownTimeout.
    private static void StopSdk()
    {
        var sdk = _sdk;
        _sdk = null;
        try { sdk?.Dispose(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Logger.Log("crash reporting shutdown failed: " + ex.GetType().Name); }
    }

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
}
