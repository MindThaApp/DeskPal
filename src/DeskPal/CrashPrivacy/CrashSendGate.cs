using Sentry;

namespace CrashPrivacy;

/// <summary>
/// Sits between the crash-report library and the network. After <see cref="Close"/> nothing passes any more, for good: a request that
/// is running is cancelled, and every later one is answered with an empty 200 without touching the network, so the library neither
/// tries again nor keeps the report. Reports that already wait in its queue are stopped this way too. One gate per start of the
/// library. Creating and closing a gate never loads the library; only <see cref="Attach"/> does.
/// </summary>
internal sealed class CrashSendGate
{
    // Not disposed: Close may come at any time, also after the library is gone.
    private readonly CancellationTokenSource _stop = new();
    private volatile bool _closed;

    public bool IsClosed => _closed;

    /// <summary>The last line of the options callback: everything the library sends then goes through this gate.</summary>
    public void Attach(SentryOptions options)
    {
        var create = options.CreateHttpMessageHandler;
        var proxy = options.HttpProxy;
        var decompression = options.DecompressionMethods;
        options.CreateHttpMessageHandler = () => new Handler(this, create?.Invoke() ?? Default(proxy, decompression));
    }

    /// <summary>Stops the sending for good, from any thread. May be called again, and before <see cref="Attach"/>.</summary>
    public void Close()
    {
        _closed = true;
        // The token is cancelled when this returns; what hangs on it runs on a worker, so the caller never waits for a connection.
        _ = _stop.CancelAsync();
    }

    // The library sets these two only on a handler it can see, not on one inside another.
    private static HttpClientHandler Default(System.Net.IWebProxy? proxy, System.Net.DecompressionMethods decompression)
    {
        var handler = new HttpClientHandler { AutomaticDecompression = decompression };
        if (proxy is not null) handler.Proxy = proxy;
        return handler;
    }

    private sealed class Handler(CrashSendGate gate, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (gate._closed) return Swallowed(request);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, gate._stop.Token);
            try { return await base.SendAsync(request, either.Token).ConfigureAwait(false); }
            catch (Exception ex) when (IsOurStop(ex, cancellationToken)) { return Swallowed(request); }
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (gate._closed) return Swallowed(request);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, gate._stop.Token);
            try { return base.Send(request, either.Token); }
            catch (Exception ex) when (IsOurStop(ex, cancellationToken)) { return Swallowed(request); }
        }

        private bool IsOurStop(Exception ex, CancellationToken callers) =>
            gate._closed && !callers.IsCancellationRequested && ex is not OutOfMemoryException;

        private static HttpResponseMessage Swallowed(HttpRequestMessage request) =>
            new(System.Net.HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent([]) };
    }
}
