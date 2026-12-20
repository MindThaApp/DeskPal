using System.Globalization;
using System.Text.RegularExpressions;

namespace DeskPal.Core;

/// <summary>
/// What a personal build says about itself in About: the short commit and the build date. The build writes both as assembly
/// metadata (keys below); a value that is missing or not in the expected shape is left out instead of being shown wrong.
/// </summary>
public static partial class BuildStamp
{
    public const string CommitKey = "DeskPalBuildCommit";
    public const string DateKey = "DeskPalBuildDate";

    [GeneratedRegex("^[0-9a-f]{4,12}$")]
    private static partial Regex CommitShape();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DateShape();

    /// <summary>"abc1234 · 2026-12-20", just the part that is known, or "" when neither is.</summary>
    public static string Describe(string? commit, string? date)
    {
        var parts = new List<string>(2);
        var c = commit?.Trim().ToLowerInvariant();
        if (c is not null && CommitShape().IsMatch(c)) parts.Add(c);
        var d = date?.Trim();
        if (d is not null && DateShape().IsMatch(d)
            && DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) parts.Add(d);
        return string.Join(" · ", parts);
    }

    /// <summary>The extra About line: "" for a Store build, otherwise the notice followed by the stamp when there is one.</summary>
    public static string AboutLine(bool isPersonal, string personalNotice, string? commit, string? date)
    {
        if (!isPersonal) return "";
        var stamp = Describe(commit, date);
        return stamp.Length == 0 ? personalNotice : $"{personalNotice} · {stamp}";
    }
}
