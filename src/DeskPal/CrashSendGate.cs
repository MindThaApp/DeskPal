namespace DeskPal;

/// <summary>
/// Sits between the crash-report library and the network. After <see cref="Close"/> nothing passes any more, for good: a request that
/// is running is cancelled, and every later one is answered with an empty 200 without touching the network, so the library neither
/// tries again nor keeps the report. Reports that already wait in its queue are stopped this way too.
/// </summary>
internal sealed class CrashSendGate(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    // Not disposed: Close may come after the library has disposed this handler.
    private readonly CancellationTokenSource _stop = new();
    private volatile bool _closed;

    public void Close()
    {
        _closed = true;
        // The token is cancelled when this returns; what hangs on it runs on a worker, so the caller never waits for a connection.
        _ = _stop.CancelAsync();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_closed) return Swallowed(request);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        try { return await base.SendAsync(request, either.Token).ConfigureAwait(false); }
        catch (Exception ex) when (IsOurStop(ex, cancellationToken)) { return Swallowed(request); }
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_closed) return Swallowed(request);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        try { return base.Send(request, either.Token); }
        catch (Exception ex) when (IsOurStop(ex, cancellationToken)) { return Swallowed(request); }
    }

    private bool IsOurStop(Exception ex, CancellationToken callers) =>
        _closed && !callers.IsCancellationRequested && ex is not OutOfMemoryException;

    private static HttpResponseMessage Swallowed(HttpRequestMessage request) =>
        new(System.Net.HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent([]) };
}
