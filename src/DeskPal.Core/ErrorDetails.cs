namespace DeskPal.Core;

// Formats error and status messages with optional technical details for the clipboard ("Copy details").
public static class ErrorDetails
{
    // For logs: some Windows exceptions carry an empty message, so the type and HRESULT are always named.
    public static string Describe(Exception ex) =>
        $"{ex.GetType().FullName} 0x{ex.HResult:X8}" + (string.IsNullOrWhiteSpace(ex.Message) ? "" : ": " + ex.Message);

    public static string Format(string? title, string message, string? detail = null, string? version = null)
    {
        var lines = new List<string>();
        var t = RedactProfilePaths(title?.Trim());
        var m = RedactProfilePaths(message?.Trim());

        if (!string.IsNullOrEmpty(t) && !string.Equals(t, m, StringComparison.Ordinal))
            lines.Add(t);
        if (!string.IsNullOrEmpty(m))
            lines.Add(m);

        var extra = new List<string>();
        if (!string.IsNullOrWhiteSpace(detail))
            extra.Add(RedactProfilePaths(detail.Trim())!);
        if (!string.IsNullOrWhiteSpace(version))
            extra.Add("Desk Pal " + version.Trim());

        if (extra.Count > 0)
        {
            if (lines.Count > 0) lines.Add("");
            lines.AddRange(extra);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The text with the user's profile folder, and the AppData folders under it, shown as variables, so a copied
    /// error never carries the Windows account name. The longest folder wins; case is ignored.</summary>
    public static string? RedactProfilePaths(string? text) =>
        RedactProfilePaths(
            text,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static string? RedactProfilePaths(string? text, string? userProfile, string? localAppData, string? roamingAppData)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var roots = new List<(string Path, string Token)>();
        void Add(string? path, string token)
        {
            var p = path?.Trim().TrimEnd('\\', '/');
            if (!string.IsNullOrEmpty(p) && p.Length > 2) roots.Add((p, token));
        }
        Add(localAppData, "%LOCALAPPDATA%");
        Add(roamingAppData, "%APPDATA%");
        Add(userProfile, "%USERPROFILE%");
        roots.Sort(static (a, b) => b.Path.Length.CompareTo(a.Path.Length));

        var result = new System.Text.StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            var hit = false;
            foreach (var (path, token) in roots)
            {
                if (i + path.Length > text.Length || string.Compare(text, i, path, 0, path.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                var end = i + path.Length;
                if (end < text.Length && text[end] != '\\' && text[end] != '/') continue;
                if (i > 0 && (char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '%')) continue;
                result.Append(token);
                i = end;
                hit = true;
                break;
            }
            if (!hit) result.Append(text[i++]);
        }
        return result.ToString();
    }
}
