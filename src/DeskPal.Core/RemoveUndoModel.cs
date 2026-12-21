using System.Security.Cryptography;
using System.Text.Json;

namespace DeskPal.Core;

public enum RemoveUndoOutcome
{
    // The removal is pending: the item is out of use now and still in the store.
    Pending,
    // The item was put back (the user pressed Undo, or the app was closed before the removal was committed).
    Restored,
    // The window ran out (or the user left): the item was deleted from the store.
    Committed,
    // The store item changed after it was removed from view, or the delete could not be saved: nothing was deleted.
    KeptChanged,
    KeptNotSaved,
    // Nothing to do (unknown item, already settled).
    None,
}

public sealed record PendingRemoval<T>(long Id, string Key, T Item, byte[] Copy, string CopyHash, DateTimeOffset RemovedAt, DateTimeOffset ExpiresAt);

// Remove with Undo for a list the app keeps in its own settings store (for example the apps allowed to control Desk Pal).
// The removal is two steps, and nothing is lost between them:
//   1. Remove: the item is taken out of use at once (IsPending: lists hide it, permission checks refuse it) but it stays in
//      the store, and a copy of its bytes is kept with a SHA-256 hash.
//   2. After the toast has run out, or on leaving the surface, the commit step checks that the store still holds exactly the
//      copied bytes (hash and length) and only then deletes that one item from the store and saves.
// Undo before step 2 verifies the copy and drops the removal: the store was never changed, so the item comes back
// byte for byte. Closing the app while a removal is pending never commits it (Abandon): the item is still in the store.
// The model keeps no timers; the host calls Tick with the clock. All members are safe to call from any thread.
public sealed class RemoveUndoModel<T>
{
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(8);

    private readonly object _gate = new();
    private readonly List<PendingRemoval<T>> _pending = [];
    private readonly Func<T, string> _keyOf;
    private readonly Func<T, byte[]> _copyOf;
    private readonly Func<string, T?> _find;
    private readonly Func<IReadOnlyList<T>, bool> _delete;
    private readonly TimeSpan _window;
    private long _nextId = 1;

    // find looks an item up in the store by key (null when it is gone); delete removes those items from the store and saves,
    // answering whether the save worked. Both are the app's own settings store.
    public RemoveUndoModel(Func<T, string> keyOf, Func<string, T?> find, Func<IReadOnlyList<T>, bool> delete,
        TimeSpan? window = null, Func<T, byte[]>? copyOf = null)
    {
        _keyOf = keyOf;
        _find = find;
        _delete = delete;
        _window = window ?? DefaultWindow;
        _copyOf = copyOf ?? (item => JsonSerializer.SerializeToUtf8Bytes(item));
    }

    public event Action? Changed;

    public IReadOnlyList<PendingRemoval<T>> Pending
    {
        get { lock (_gate) return [.. _pending]; }
    }

    // The newest pending removal: the one the toast names and Undo (or Ctrl+Z) takes back.
    public PendingRemoval<T>? Latest
    {
        get { lock (_gate) return _pending.Count == 0 ? null : _pending[^1]; }
    }

    public bool IsPending(string key)
    {
        lock (_gate) return _pending.Any(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    // Takes the item out of use. Returns the removal, or null when that key is already pending or the item is not in the store.
    public PendingRemoval<T>? Remove(T item, DateTimeOffset now)
    {
        var key = _keyOf(item);
        PendingRemoval<T> removal;
        lock (_gate)
        {
            if (_pending.Any(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))) return null;
            var stored = _find(key);
            if (stored is null) return null;
            var copy = _copyOf(stored);
            removal = new PendingRemoval<T>(_nextId++, key, stored, copy, Hash(copy), now, now + _window);
            _pending.Add(removal);
        }
        Changed?.Invoke();
        return removal;
    }

    // Takes the newest removal back, or the one with this id. Restored when it was pending; the copy is verified first.
    public RemoveUndoOutcome Undo(long? id = null)
    {
        lock (_gate)
        {
            var removal = id is null ? (_pending.Count == 0 ? null : _pending[^1]) : _pending.FirstOrDefault(p => p.Id == id);
            if (removal is null) return RemoveUndoOutcome.None;
            _pending.Remove(removal);
        }
        Changed?.Invoke();
        return RemoveUndoOutcome.Restored;
    }

    // Takes back the pending removal of this key (an app allowed again while its toast was still showing).
    public RemoveUndoOutcome UndoKey(string key)
    {
        long? id;
        lock (_gate) id = _pending.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))?.Id;
        return id is null ? RemoveUndoOutcome.None : Undo(id);
    }

    // The bytes an Undo would give back for a pending removal, after checking them against the hash taken at removal time.
    public byte[]? VerifiedCopy(long id)
    {
        lock (_gate)
        {
            var removal = _pending.FirstOrDefault(p => p.Id == id);
            return removal is not null && Hash(removal.Copy) == removal.CopyHash ? removal.Copy : null;
        }
    }

    // Commits every removal whose window has run out. Returns what happened to each.
    public IReadOnlyList<(PendingRemoval<T> Removal, RemoveUndoOutcome Outcome)> Tick(DateTimeOffset now)
    {
        List<PendingRemoval<T>> due;
        lock (_gate) due = _pending.Where(p => p.ExpiresAt <= now).ToList();
        return Commit(due);
    }

    // Leaving the surface: everything pending is committed now.
    public IReadOnlyList<(PendingRemoval<T> Removal, RemoveUndoOutcome Outcome)> Flush()
    {
        List<PendingRemoval<T>> all;
        lock (_gate) all = [.. _pending];
        return Commit(all);
    }

    // Closing the app: pending removals are dropped without touching the store, so every item is still there next time.
    public int Abandon()
    {
        int n;
        lock (_gate) { n = _pending.Count; _pending.Clear(); }
        if (n > 0) Changed?.Invoke();
        return n;
    }

    private IReadOnlyList<(PendingRemoval<T> Removal, RemoveUndoOutcome Outcome)> Commit(List<PendingRemoval<T>> due)
    {
        var results = new List<(PendingRemoval<T>, RemoveUndoOutcome)>();
        if (due.Count == 0) return results;
        var toDelete = new List<PendingRemoval<T>>();
        lock (_gate)
        {
            foreach (var removal in due)
            {
                if (!_pending.Contains(removal)) continue; // undone between the read and now
                var stored = _find(removal.Key);
                if (stored is null)
                {
                    // Already gone from the store: nothing to delete, nothing to lose.
                    _pending.Remove(removal);
                    results.Add((removal, RemoveUndoOutcome.Committed));
                    continue;
                }
                var copy = _copyOf(stored);
                // The store must still hold exactly what was copied at removal time. If it does not, it is left alone.
                if (copy.Length != removal.Copy.Length || Hash(copy) != removal.CopyHash || Hash(removal.Copy) != removal.CopyHash)
                {
                    _pending.Remove(removal);
                    results.Add((removal, RemoveUndoOutcome.KeptChanged));
                    continue;
                }
                toDelete.Add(removal);
            }
            if (toDelete.Count > 0)
            {
                bool saved;
                try { saved = _delete(toDelete.Select(r => r.Item).ToList()); }
                catch (Exception) { saved = false; }
                foreach (var removal in toDelete)
                {
                    _pending.Remove(removal);
                    results.Add((removal, saved ? RemoveUndoOutcome.Committed : RemoveUndoOutcome.KeptNotSaved));
                }
            }
        }
        Changed?.Invoke();
        return results;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}

public enum RemoveToastKind { None, Pending, Several }

// The Undo toast: one line for the newest removal ("Removed {0}"), "and N more" when several are pending, and one action.
public sealed record RemoveToastState(RemoveToastKind Kind, string StatusKey, int Count, bool UndoVisible)
{
    public static RemoveToastState Evaluate(int pendingCount) => pendingCount switch
    {
        <= 0 => new(RemoveToastKind.None, "", 0, false),
        1 => new(RemoveToastKind.Pending, "Remove_Toast_One", 1, true),
        _ => new(RemoveToastKind.Several, "Remove_Toast_Many", pendingCount, true),
    };
}
