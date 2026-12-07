using System.Globalization;

namespace DeskPal.Core;

public enum FeedbackType
{
    Idea,
    Problem,
    Praise,
}

public enum FeedbackSendOutcome
{
    Sent,
    SavedLocallyOnly,
    Failed,
}

public sealed record FeedbackDraft(
    FeedbackType Type,
    string Message,
    bool IncludeWindowScreenshot,
    string AppVersion,
    string? ActivePage = null);

public sealed record FeedbackPayload(
    FeedbackType Type,
    string RedactedMessage,
    string FormattedMessage,
    string AppVersion,
    string? ActivePage,
    bool HasScreenshot,
    int ScreenshotBytes);

/// <summary>
/// Builds and redacts user feedback payloads before preview or submission.
/// All free-form text and page identifiers pass through <see cref="CrashReportRedactor"/>
/// so paths, user names, PC names, and IP addresses never leave the device unredacted.
/// </summary>
public static class FeedbackPayloadBuilder
{
    public const int MaxMessageLength = 2000;
    public const int MaxScreenshotBytes = 2 * 1024 * 1024;
    public const string ScreenshotAttachmentName = "feedback-window.png";

    public static string FormatTypeTag(FeedbackType type) => type switch
    {
        FeedbackType.Idea => "idea",
        FeedbackType.Problem => "problem",
        FeedbackType.Praise => "praise",
        _ => "idea",
    };

    public static string FormatTypePrefix(FeedbackType type) => type switch
    {
        FeedbackType.Idea => "[Idea]",
        FeedbackType.Problem => "[Problem]",
        FeedbackType.Praise => "[Praise]",
        _ => "[Idea]",
    };

    public static bool CanSendToDeveloper(CrashReportingMode mode) => CrashReportGate.StartsReporter(mode);

    public static FeedbackPayload? Build(FeedbackDraft draft, CrashReportRedactor redactor, byte[]? screenshotPng = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(redactor);

        var normalized = NormalizeMessage(draft.Message);
        if (normalized.Length == 0)
        {
            return null;
        }

        if (normalized.Length > MaxMessageLength)
        {
            normalized = normalized[..MaxMessageLength];
        }

        var redactedMessage = redactor.Redact(normalized) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(redactedMessage))
        {
            return null;
        }

        var version = string.IsNullOrWhiteSpace(draft.AppVersion) ? "0.0.0" : redactor.Redact(draft.AppVersion.Trim()) ?? "0.0.0";
        var page = string.IsNullOrWhiteSpace(draft.ActivePage) ? null : redactor.Redact(draft.ActivePage.Trim());
        var hasScreenshot = draft.IncludeWindowScreenshot
            && screenshotPng is { Length: > 0 and <= MaxScreenshotBytes };
        var screenshotBytes = hasScreenshot ? screenshotPng!.Length : 0;

        var formatted = $"{FormatTypePrefix(draft.Type)} {redactedMessage}";
        return new FeedbackPayload(
            draft.Type,
            redactedMessage,
            formatted,
            version,
            page,
            hasScreenshot,
            screenshotBytes);
    }

    public static string FormatByteSize(int bytes)
    {
        if (bytes <= 0) return "0 B";
        if (bytes < 1024) return string.Create(CultureInfo.InvariantCulture, $"{bytes} B");
        if (bytes < 1024 * 1024) return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB");
        return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.##} MB");
    }

    private static string NormalizeMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return string.Empty;
        return message.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
    }
}

public sealed class LocalFeedbackEntry
{
    public DateTimeOffset TimestampUtc { get; set; }
    public FeedbackType Type { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool IncludedScreenshot { get; set; }
    public bool SentToDeveloper { get; set; }
}

public sealed class LocalFeedbackHistory
{
    public List<LocalFeedbackEntry> Entries { get; set; } = [];
}

/// <summary>
/// Local-only log of submitted feedback stored in the app's own data root.
/// Viewable and clearable from Settings &gt; Feedback &amp; learning.
/// </summary>
public sealed class LocalFeedbackStore
{
    public const int DefaultMaxEntries = 100;

    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly int _maxEntries;

    public LocalFeedbackStore(string path, TimeProvider? time = null, int maxEntries = DefaultMaxEntries)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Feedback store path is required.", nameof(path));
        _path = path;
        _time = time ?? TimeProvider.System;
        _maxEntries = Math.Max(1, maxEntries);
    }

    public string FilePath => _path;

    public IReadOnlyList<LocalFeedbackEntry> Load()
    {
        var history = JsonFileStore.Load<LocalFeedbackHistory>(_path, _time);
        return history.Entries
            .Where(static e => e is not null && !string.IsNullOrWhiteSpace(e.Message))
            .OrderByDescending(static e => e.TimestampUtc)
            .Take(_maxEntries)
            .ToList();
    }

    public bool Add(FeedbackPayload payload, bool sentToDeveloper)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var entries = Load().ToList();
        entries.Insert(0, new LocalFeedbackEntry
        {
            TimestampUtc = _time.GetUtcNow(),
            Type = payload.Type,
            Message = payload.RedactedMessage,
            IncludedScreenshot = payload.HasScreenshot,
            SentToDeveloper = sentToDeveloper,
        });
        if (entries.Count > _maxEntries)
        {
            entries.RemoveRange(_maxEntries, entries.Count - _maxEntries);
        }

        return TrySave(new LocalFeedbackHistory { Entries = entries });
    }

    public bool Clear() => TrySave(new LocalFeedbackHistory());

    private bool TrySave(LocalFeedbackHistory history)
    {
        if (JsonFileStore.IsWriteProtected(_path)) return false;
        try
        {
            JsonFileStore.Save(_path, history);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
