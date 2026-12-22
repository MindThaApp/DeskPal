using DeskPal.Models;

namespace DeskPal.Core;

// Maps PortalErrorCode values and IO/JSON exceptions to localized resource keys and redacted diagnostic details.
public static class PortalErrorInfo
{
    public static (string TitleKey, string MessageKey, string RecoveryKey) KeysFor(PortalErrorCode code) =>
        ($"Error_{code}_Title", $"Error_{code}_Message", $"Error_{code}_Recovery");

    public static PortalErrorCode? FromException(Exception? ex) => ex switch
    {
        UnauthorizedAccessException => PortalErrorCode.AccessDenied,
        FileNotFoundException or DirectoryNotFoundException => PortalErrorCode.FileNotFound,
        IOException io when io.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) => PortalErrorCode.DiskFull,
        IOException => PortalErrorCode.FileInUse,
        System.Text.Json.JsonException => PortalErrorCode.SettingsCorrupted,
        _ => null,
    };

    public static string FormatDetails(
        string title,
        string message,
        PortalErrorCode? code,
        string? codeLine,
        string? recovery,
        string? rawDetail,
        CrashReportRedactor redactor)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(title)) lines.Add(title);
        if (!string.IsNullOrWhiteSpace(message)) lines.Add(message);
        if (code is not null && !string.IsNullOrWhiteSpace(codeLine)) lines.Add(codeLine);
        if (!string.IsNullOrWhiteSpace(recovery)) lines.Add(recovery);
        if (!string.IsNullOrWhiteSpace(rawDetail)) lines.Add(rawDetail);
        return redactor.Redact(string.Join(Environment.NewLine + Environment.NewLine, lines));
    }
}
