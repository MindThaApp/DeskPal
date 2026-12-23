using System.Net;
using CrashPrivacy;
using DeskPal.Core;
using Sentry;

namespace DeskPal.Diagnostics.Tests;

// The library keeps one global client, so these tests never run next to others.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SentrySdkCollection
{
    public const string Name = "Sentry SDK";
}

// Takes the place of the network: counts what would have been sent. With hold, a request stays open until it is cancelled.
internal sealed class FakeNetwork(bool hold = false) : HttpMessageHandler
{
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _requests;

    public int Requests => Volatile.Read(ref _requests);
    public Task Entered => _entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
    public Task Cancelled => _cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requests);
        _entered.TrySetResult();
        try { await Task.Delay(hold ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(20), cancellationToken); }
        catch (OperationCanceledException) { _cancelled.TrySetResult(); throw; }
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requests);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
    }
}

// A data folder of its own in the temp folder; removed at the end.
internal sealed class TempDataRoot : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dp-send-test-" + Guid.NewGuid().ToString("N"));
    public string Cache => CrashReportCache.Folder(Path);

    public void Dispose()
    {
        try { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

internal static class SentrySendHarness
{
    public const string Dsn = "https://public@example.invalid/1";

    // The app's own options, with the fake network behind the gate. Without a cache folder reports wait in memory only.
    public static IDisposable Start(CrashSendGate gate, HttpMessageHandler network, string? cacheFolder) => SentrySdk.Init(options =>
    {
        CrashSentryScrubber.ConfigureOptions(options, Dsn, "deskpal@1.3.8", "debug", cacheFolder!, static (e, _) => e, static b => b);
        if (cacheFolder is null) options.DisableFileWrite = true; // else the library writes files of its own in the user's folders
        options.CreateHttpMessageHandler = () => network;
        gate.Attach(options);
    });

    public static void Report(int count)
    {
        for (var i = 0; i < count; i++) SentrySdk.CaptureException(new InvalidOperationException("report " + i));
    }

    // Never "await SentrySdk.FlushAsync()": what follows would run on the library's own sending thread, where closing sends nothing.
    public static Task Flush(int seconds) => Task.Run(() => SentrySdk.Flush(TimeSpan.FromSeconds(seconds)));
}
