using System;
using System.Collections.Generic;

namespace DeskPal.Services;

/// <summary>Strongly-typed local settings model with defaults and validation.</summary>
public sealed class PortalAppSettings
{
    private readonly Dictionary<string, object?> _store = new(StringComparer.Ordinal);

    public int BreakIntervalMin { get => GetValue(nameof(BreakIntervalMin), 25); set => SetValue(nameof(BreakIntervalMin), Math.Clamp(value, 5, 120)); }
    public int FocusDurationMin { get => GetValue(nameof(FocusDurationMin), 25); set => SetValue(nameof(FocusDurationMin), Math.Clamp(value, 5, 120)); }
    public bool AlwaysOnTop { get => GetValue(nameof(AlwaysOnTop), true); set => SetValue(nameof(AlwaysOnTop), value); }

    private T GetValue<T>(string key, T defaultValue) => _store.TryGetValue(key, out var obj) && obj is T val ? val : defaultValue;
    private void SetValue<T>(string key, T value) => _store[key] = value;
}
