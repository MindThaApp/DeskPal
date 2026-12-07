using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DeskPal.Core;

public enum TrayRegistrationState
{
    Pending,
    Registered,
    Retrying,
    Unavailable,
}

public sealed record TrayAttemptOutcome(
    bool Succeeded,
    bool ShouldScheduleRetry,
    TimeSpan RetryDelay,
    bool ShouldOpenMainFallback,
    bool ShouldReportFailure);

/// <summary>
/// Coordinates non-blocking tray icon registration retries (1 s, 2 s, 5 s, then every 30 s),
/// MainWindow fallback, and deterministic per-install tray icon identity when Shell_NotifyIcon /
/// TrayIcon.ForceCreate fails transiently or persistently.
/// </summary>
public sealed class TrayStartupCoordinator : IDisposable
{
    private static readonly Guid TrayNamespaceId = new("8F4D3C2B-6A1E-4E7B-9C5D-2A8E4F1B3D70");

    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
    ];

    public static readonly TimeSpan DefaultSteadyRetryDelay = TimeSpan.FromSeconds(30);

    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private readonly TimeSpan _steadyRetryDelay;
    private int _retryIndex;
    private bool _fallbackSignalled;
    private bool _failureReported;
    private bool _disposed;

    public TrayStartupCoordinator(
        IReadOnlyList<TimeSpan>? retryDelays = null,
        TimeSpan? steadyRetryDelay = null)
    {
        _retryDelays = retryDelays ?? DefaultRetryDelays;
        _steadyRetryDelay = steadyRetryDelay ?? DefaultSteadyRetryDelay;
    }

    public TrayRegistrationState State { get; private set; } = TrayRegistrationState.Pending;
    public bool IsRegistered => State == TrayRegistrationState.Registered;
    public bool CanHideToTray => IsRegistered;
    public int Attempts { get; private set; }
    public Exception? LastError { get; private set; }

    public static bool IsExpectedCreationException(Exception? exception) =>
        exception is InvalidOperationException or COMException;

    /// <summary>
    /// Derives a deterministic, non-empty GUID scoped to DeskPal's executable path and data directory.
    /// Keeps an install's tray identity stable across restarts while avoiding duplicate-GUID collisions
    /// across side-by-side instances, debug data roots, or relocated binaries.
    /// </summary>
    public static Guid CreateInstallTrayId(string? processPath, string? dataDir)
    {
        var normalizedProcess = NormalizeIdentityPart(processPath, fallback: "DeskPal");
        var normalizedData = NormalizeIdentityPart(dataDir, fallback: "default");
        var payload = Encoding.UTF8.GetBytes($"{normalizedProcess}\0{normalizedData}");
        var input = new byte[16 + payload.Length];
        TrayNamespaceId.TryWriteBytes(input.AsSpan(0, 16), bigEndian: true, out _);
        payload.CopyTo(input, 16);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(input, hash);
        Span<byte> uuid = hash[..16];
        // Set RFC 9562 UUIDv8 + RFC 4122 variant bits so the derived GUID is always valid and non-empty.
        uuid[6] = (byte)((uuid[6] & 0x0F) | 0x80);
        uuid[8] = (byte)((uuid[8] & 0x3F) | 0x80);
        return new Guid(uuid, bigEndian: true);
    }

    /// <summary>
    /// Runs one registration attempt without throwing expected tray creation exceptions.
    /// </summary>
    public TrayAttemptOutcome TryAttempt(Func<bool> tryCreate)
    {
        ArgumentNullException.ThrowIfNull(tryCreate);
        if (_disposed)
            return new(false, false, TimeSpan.Zero, false, false);
        if (State == TrayRegistrationState.Registered)
            return new(true, false, TimeSpan.Zero, false, false);

        Attempts++;
        try
        {
            if (tryCreate())
            {
                MarkRegisteredCore();
                return new(true, false, TimeSpan.Zero, false, false);
            }
        }
        catch (Exception ex) when (IsExpectedCreationException(ex))
        {
            LastError = ex;
        }

        if (_retryIndex < _retryDelays.Count)
        {
            var delay = _retryDelays[_retryIndex++];
            State = TrayRegistrationState.Retrying;
            return new(false, true, delay, false, false);
        }

        State = TrayRegistrationState.Unavailable;
        var openFallback = !_fallbackSignalled;
        _fallbackSignalled = true;
        var reportFailure = !_failureReported;
        _failureReported = true;
        var hasSteadyRetry = _steadyRetryDelay > TimeSpan.Zero;
        return new(false, hasSteadyRetry, hasSteadyRetry ? _steadyRetryDelay : TimeSpan.Zero, openFallback, reportFailure);
    }

    /// <summary>
    /// Marks the tray icon as created (for example when TrayIcon.Created fires from TaskbarCreated).
    /// </summary>
    public bool MarkCreated()
    {
        if (_disposed || State == TrayRegistrationState.Registered)
            return false;
        MarkRegisteredCore();
        return true;
    }

    /// <summary>
    /// Resets initial retry ramp when the shell broadcasts TaskbarCreated while the icon is not created.
    /// Returns true if the caller should run a fresh registration attempt.
    /// </summary>
    public bool PrepareForTaskbarCreated(bool isCurrentlyCreated)
    {
        if (_disposed)
            return false;
        if (isCurrentlyCreated)
        {
            MarkCreated();
            return false;
        }
        State = TrayRegistrationState.Pending;
        _retryIndex = 0;
        return true;
    }

    /// <summary>
    /// Stops any further registration attempts during shutdown.
    /// </summary>
    public void Dispose() => _disposed = true;

    private void MarkRegisteredCore()
    {
        State = TrayRegistrationState.Registered;
        LastError = null;
        _retryIndex = 0;
    }

    private static string NormalizeIdentityPart(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;
        var trimmed = value.Trim();
        if (Path.IsPathRooted(trimmed))
        {
            try { trimmed = Path.GetFullPath(trimmed); }
            catch { }
        }
        return trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
    }
}
