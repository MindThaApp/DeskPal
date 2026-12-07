using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml.Media;

namespace DeskPal;

/// <summary>
/// Opt-in startup benchmark probe for isolated off-screen runs (--offscreen --data-root=...).
/// Active only when DESKPAL_PERF_TRACE is set to an output file path.
/// </summary>
internal static class StartupPerfProbe
{
    private const string EnvVar = "DESKPAL_PERF_TRACE";
    private static readonly DateTime ProcessStartUtc = GetProcessStartUtc();
    private static long _mainTimestamp;

    public static string? TracePath { get; private set; }

    public static bool IsEnabled => AppData.IsIsolatedRun && !string.IsNullOrEmpty(TracePath);

    private static readonly List<(string Name, double SinceStartMs, double SinceMainMs)> Phases = [];

    public static void MarkMainEntry()
    {
        _mainTimestamp = Stopwatch.GetTimestamp();
        TracePath = Environment.GetEnvironmentVariable(EnvVar);
    }

    public static double SinceProcessStartMs => (DateTime.UtcNow - ProcessStartUtc).TotalMilliseconds;

    public static double SinceMainMs => _mainTimestamp == 0 ? 0 : Stopwatch.GetElapsedTime(_mainTimestamp).TotalMilliseconds;

    public static void Mark(string phase)
    {
        if (!IsEnabled) return;
        lock (Phases)
        {
            Phases.Add((phase, SinceProcessStartMs, SinceMainMs));
        }
    }

    public static async Task RunAsync(MainWindow window, Func<Task> waitReady, Action shutdown)
    {
        if (!IsEnabled || TracePath is not { } outPath) return;

        var lines = new StringBuilder();
        try
        {
            await NextFrameAsync();
            await NextFrameAsync();

            var firstPaintMs = SinceProcessStartMs;
            var firstPaintMainMs = SinceMainMs;
            var pageLoaded = window.IsHomeLoadedForPerf;

            lines.AppendLine(CultureInfo.InvariantCulture, $"start.firstpaint={firstPaintMs:0.0}");
            lines.AppendLine(CultureInfo.InvariantCulture, $"start.firstpaint.main={firstPaintMainMs:0.0}");
            lines.AppendLine(CultureInfo.InvariantCulture, $"start.page_loaded={(pageLoaded ? 1 : 0)}");

            await waitReady();
            await NextFrameAsync();

            var readyMs = SinceProcessStartMs;
            var readyMainMs = SinceMainMs;
            lines.AppendLine(CultureInfo.InvariantCulture, $"start.ready={readyMs:0.0}");
            lines.AppendLine(CultureInfo.InvariantCulture, $"start.ready.main={readyMainMs:0.0}");

            lock (Phases)
            {
                foreach (var (name, sinceStart, sinceMain) in Phases)
                {
                    lines.AppendLine(CultureInfo.InvariantCulture, $"phase.{name}={sinceStart:0.0} (main+{sinceMain:0.0})");
                }
            }
            lines.AppendLine("status=ok");
        }
        catch (Exception ex)
        {
            lines.AppendLine($"status=error:{ex.GetType().Name}:{ex.Message}");
        }
        finally
        {
            try
            {
                var dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outPath, lines.ToString());
            }
            catch (IOException)
            {
            }
            shutdown();
        }
    }

    private static Task NextFrameAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<object>? handler = null;
        handler = (_, _) =>
        {
            CompositionTarget.Rendering -= handler;
            done.TrySetResult();
        };
        CompositionTarget.Rendering += handler;
        return done.Task;
    }

    private static DateTime GetProcessStartUtc()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            return p.StartTime.ToUniversalTime();
        }
        catch (Exception)
        {
            return DateTime.UtcNow;
        }
    }
}
