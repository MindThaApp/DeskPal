namespace DeskPal.Core;

// Formats error and status messages with optional technical details for the clipboard ("Copy details").
public static class ErrorDetails
{
    public static string Format(string? title, string message, string? detail = null, string? version = null)
    {
        var lines = new List<string>();
        var t = title?.Trim();
        var m = message?.Trim();

        if (!string.IsNullOrEmpty(t) && !string.Equals(t, m, StringComparison.Ordinal))
            lines.Add(t);
        if (!string.IsNullOrEmpty(m))
            lines.Add(m);

        var extra = new List<string>();
        if (!string.IsNullOrWhiteSpace(detail))
            extra.Add(detail.Trim());
        if (!string.IsNullOrWhiteSpace(version))
            extra.Add("Desk Pal " + version.Trim());

        if (extra.Count > 0)
        {
            if (lines.Count > 0) lines.Add("");
            lines.AddRange(extra);
        }

        return string.Join(Environment.NewLine, lines);
    }
}
