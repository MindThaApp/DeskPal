using System.Text.Json;

namespace DeskPal.Core;

// What the user set in a run that began with defaults because the settings file was locked. Every save the app tries is looked at
// (it is refused, but it says what was just set), so a switch turned on and off again counts as set, although it ends where it began.
internal sealed class SettingsTouched
{
    private readonly HashSet<string> _names = [];
    private readonly Dictionary<string, string> _seen = [];
    private readonly HashSet<string> _removedApps = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _addedApps = [];
    private List<string> _seenApps;

    public SettingsTouched(DeskPalSettings start)
    {
        Changes(start, "", static _ => { });
        _seenApps = [.. start.ApprovedControlApps];
    }

    // For a reset: it sets values that may be there already. A group such as Appearance stands for everything in it.
    public void Add(IEnumerable<string> names) => _names.UnionWith(names);

    public void Look(DeskPalSettings live)
    {
        Changes(live, "", name => _names.Add(name));
        var apps = live.ApprovedControlApps;
        foreach (var app in apps.Except(_seenApps, StringComparer.OrdinalIgnoreCase))
        {
            _addedApps.Add(app);
            _removedApps.Remove(app);
        }
        foreach (var app in _seenApps.Except(apps, StringComparer.OrdinalIgnoreCase))
        {
            _removedApps.Add(app);
            _addedApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
        }
        _seenApps = [.. apps];
    }

    public bool Has(params string[] names) =>
        names.Any(name => _names.Contains(name) || name.IndexOf('.') is > 0 and var dot && _names.Contains(name[..dot]));

    // The apps in the file without the ones removed in this run, then the ones allowed in it.
    public List<string> Apps(IEnumerable<string> saved)
    {
        var apps = saved.Where(a => !_removedApps.Contains(a)).ToList();
        apps.AddRange(_addedApps.Except(apps, StringComparer.OrdinalIgnoreCase).ToList());
        return apps;
    }

    private void Changes(object group, string prefix, Action<string> changed)
    {
        foreach (var p in SettingsMerge.PropertiesOf(group))
        {
            var value = p.GetValue(group);
            var name = prefix + p.Name;
            if (value is not null && SettingsMerge.IsGroup(p)) { Changes(value, name + ".", changed); continue; }
            var text = JsonSerializer.Serialize(value, p.PropertyType);
            if (_seen.TryGetValue(name, out var before) && before == text) continue;
            _seen[name] = text;
            changed(name);
        }
    }
}
