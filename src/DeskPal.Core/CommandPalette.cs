namespace DeskPal.Core;

public sealed record PaletteCommand(string Id, string Title, string Keywords = "", string Shortcut = "");

// Filters and ranks command palette entries: title starts with the query, then a word in the title starts with it,
// then the title contains it, then keywords match. Ties keep the original order. An empty query keeps everything.
public static class CommandPalette
{
    public static IReadOnlyList<PaletteCommand> Filter(IEnumerable<PaletteCommand> commands, string? query)
    {
        var all = commands.ToList();
        var q = (query ?? "").Trim();
        if (q.Length == 0) return all;
        return all
            .Select((c, i) => (c, i, rank: Rank(c, q)))
            .Where(x => x.rank < int.MaxValue)
            .OrderBy(x => x.rank).ThenBy(x => x.i)
            .Select(x => x.c)
            .ToList();
    }

    public static bool IsEmptySearch(int matchCount, string? query) =>
        matchCount == 0 && !string.IsNullOrWhiteSpace(query);

    private static int Rank(PaletteCommand c, string q)
    {
        var cmp = StringComparison.CurrentCultureIgnoreCase;
        if (c.Title.StartsWith(q, cmp)) return 0;
        if (c.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w.StartsWith(q, cmp))) return 1;
        if (c.Title.Contains(q, cmp)) return 2;
        if (c.Keywords.Contains(q, cmp)) return 3;
        return int.MaxValue;
    }
}
