namespace DeskPal.Core;

// Which quick-action tiles the tray pop-up shows, in what order, and how big the grid is. Saved with the settings.
// Every default equals the first tile layout; missing or damaged fields in older files load as these defaults.
public sealed class TrayTileSettings
{
    public const string Stretch = "stretch";
    public const string Eye = "eye";
    public const string Pause = "pause";
    public const string Water = "water";

    public const int ColumnsMin = 2;
    public const int ColumnsMax = 4;
    public const int RowsMin = 1;
    public const int RowsMax = 4;

    public static readonly string[] All = [Stretch, Eye, Pause, Water];

    // Every known tile id exactly once, in display order (hidden ones included).
    public List<string> Order { get; set; } = [.. All];
    public List<string> Hidden { get; set; } = [];
    public int Columns { get; set; } = 3;
    // Rows shown before the grid scrolls; the cut always falls between whole tiles.
    public int Rows { get; set; } = 2;

    public bool IsDefault =>
        Columns == 3 && Rows == 2 && Hidden.Count == 0 && Order.SequenceEqual(All);

    // Repairs a hand-edited or older file: unknown and repeated ids go, missing ids are appended, sizes are clamped.
    // Returns true when something changed.
    public bool Clamp()
    {
        var changed = false;
        var order = (Order ?? []).Where(id => Array.IndexOf(All, id) >= 0).Distinct().ToList();
        foreach (var id in All) if (!order.Contains(id)) order.Add(id);
        if (Order is null || !order.SequenceEqual(Order)) { Order = order; changed = true; }
        var hidden = (Hidden ?? []).Where(id => Array.IndexOf(All, id) >= 0).Distinct().ToList();
        // Never hide everything: an empty pop-up would have no way back except Settings.
        if (hidden.Count >= All.Length) hidden.Remove(Order[0]);
        if (Hidden is null || !hidden.SequenceEqual(Hidden)) { Hidden = hidden; changed = true; }
        var cols = Math.Clamp(Columns, ColumnsMin, ColumnsMax);
        if (cols != Columns) { Columns = cols; changed = true; }
        var rows = Math.Clamp(Rows, RowsMin, RowsMax);
        if (rows != Rows) { Rows = rows; changed = true; }
        return changed;
    }

    public void Reset()
    {
        Order = [.. All];
        Hidden = [];
        Columns = 3;
        Rows = 2;
    }

    public bool IsHidden(string id) => Hidden.Contains(id);

    // Tiles in display order. Hidden tiles are left out unless includeHidden (edit mode); tiles the app cannot offer
    // right now (for example water while water reminders are off) are left out through isAvailable.
    public List<string> Visible(Func<string, bool>? isAvailable = null, bool includeHidden = false) =>
        Order.Where(id => (includeHidden || !IsHidden(id)) && (isAvailable?.Invoke(id) ?? true)).ToList();

    // Shows or hides a tile. The last visible tile cannot be hidden. Returns whether anything changed.
    public bool SetHidden(string id, bool hidden)
    {
        if (Array.IndexOf(All, id) < 0 || IsHidden(id) == hidden) return false;
        if (hidden)
        {
            if (All.Count(a => !IsHidden(a)) <= 1) return false;
            Hidden.Add(id);
        }
        else Hidden.Remove(id);
        return true;
    }

    // Moves a tile one place earlier (-1) or later (+1) among the tiles in `among` (the ones the user sees), keeping
    // the order of the others. Returns whether it moved.
    public bool Move(string id, int delta, IReadOnlyList<string> among)
    {
        var at = among.ToList().IndexOf(id);
        var to = at + Math.Sign(delta);
        if (at < 0 || to < 0 || to >= among.Count) return false;
        var a = Order.IndexOf(id);
        var b = Order.IndexOf(among[to]);
        if (a < 0 || b < 0) return false;
        Order.RemoveAt(a);
        Order.Insert(b, id);
        return true;
    }

    // Sets the grid size, clamped. Returns whether it changed.
    public bool Resize(int columns, int rows)
    {
        columns = Math.Clamp(columns, ColumnsMin, ColumnsMax);
        rows = Math.Clamp(rows, RowsMin, RowsMax);
        if (columns == Columns && rows == Rows) return false;
        Columns = columns;
        Rows = rows;
        return true;
    }

    // Rows the given number of tiles take at this column count.
    public static int RowsFor(int tiles, int columns) => tiles <= 0 ? 0 : (tiles + Math.Max(1, columns) - 1) / Math.Max(1, columns);

    // Row of the grid's visible window: never more than the stored Rows, never more than the tiles need.
    public int VisibleRows(int tiles) => Math.Min(Rows, RowsFor(tiles, Columns));
}
