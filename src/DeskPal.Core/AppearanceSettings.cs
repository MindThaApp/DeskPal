using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPal.Core;

public enum ThemeChoice { System, Light, Dark }
public enum AccentChoice { Windows, Blue, Teal, Violet, Rose, Orange }
public enum MaterialChoice { Mica, Acrylic, Solid }
public enum CornerChoice { Rounded, Square, ExtraRound }
[JsonConverter(typeof(DensityChoiceConverter))]
public enum DensityChoice { Dense, Compact, Comfortable, Spacious }
public enum MotionChoice { FollowWindows, Reduced, Off }

// Serializes DensityChoice as canonical strings and maps the retired v3 default ("Standard") to Compact.
public sealed class DensityChoiceConverter : JsonConverter<DensityChoice>
{
    public override DensityChoice Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Expected string for {nameof(DensityChoice)}.");
        var text = reader.GetString();
        if (string.Equals(text, "Dense", StringComparison.OrdinalIgnoreCase)) return DensityChoice.Dense;
        if (string.Equals(text, "Compact", StringComparison.OrdinalIgnoreCase)) return DensityChoice.Compact;
        if (string.Equals(text, "Comfortable", StringComparison.OrdinalIgnoreCase)) return DensityChoice.Comfortable;
        if (string.Equals(text, "Spacious", StringComparison.OrdinalIgnoreCase)) return DensityChoice.Spacious;
        // Legacy v3 default was "Standard"; migrate it to the new Compact default.
        if (string.Equals(text, "Standard", StringComparison.OrdinalIgnoreCase)) return DensityChoice.Compact;
        throw new JsonException($"Unknown {nameof(DensityChoice)} value '{text}'.");
    }

    public override void Write(Utf8JsonWriter writer, DensityChoice value, JsonSerializerOptions options)
    {
        var canonical = Enum.IsDefined(value) ? value : DensityChoice.Compact;
        writer.WriteStringValue(canonical.ToString());
    }
}

// Look and feel of the app chrome (windows, settings, panels, cards, tray pop-up). Pet art is content and is not touched.
// Missing fields in older files load as these defaults.
public sealed class AppearanceSettings
{
    public const int TextStepMin = -1;
    public const int TextStepMax = 3;

    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public AccentChoice Accent { get; set; } = AccentChoice.Windows;
    public MaterialChoice Material { get; set; } = MaterialChoice.Mica;
    public CornerChoice Corners { get; set; } = CornerChoice.Rounded;
    public DensityChoice Density { get; set; } = DensityChoice.Compact;
    // In-app text size step on top of Windows text scaling; each step is +1 px on the base size.
    public int TextStep { get; set; }
    public MotionChoice Motion { get; set; } = MotionChoice.FollowWindows;

    public bool IsDefault =>
        Theme == ThemeChoice.System && Accent == AccentChoice.Windows && Material == MaterialChoice.Mica
        && Corners == CornerChoice.Rounded && Density == DensityChoice.Compact && TextStep == 0
        && Motion == MotionChoice.FollowWindows;

    // Repairs out-of-range values from a hand-edited file. Returns true when something changed.
    public bool Clamp()
    {
        var changed = false;
        if (!Enum.IsDefined(Theme)) { Theme = ThemeChoice.System; changed = true; }
        if (!Enum.IsDefined(Accent)) { Accent = AccentChoice.Windows; changed = true; }
        if (!Enum.IsDefined(Material)) { Material = MaterialChoice.Mica; changed = true; }
        if (!Enum.IsDefined(Corners)) { Corners = CornerChoice.Rounded; changed = true; }
        if (!Enum.IsDefined(Density)) { Density = DensityChoice.Compact; changed = true; }
        if (!Enum.IsDefined(Motion)) { Motion = MotionChoice.FollowWindows; changed = true; }
        var step = Math.Clamp(TextStep, TextStepMin, TextStepMax);
        if (step != TextStep) { TextStep = step; changed = true; }
        return changed;
    }

    // Appearance only: nothing outside this object is touched.
    public void Reset()
    {
        Theme = ThemeChoice.System;
        Accent = AccentChoice.Windows;
        Material = MaterialChoice.Mica;
        Corners = CornerChoice.Rounded;
        Density = DensityChoice.Compact;
        TextStep = 0;
        Motion = MotionChoice.FollowWindows;
    }
}
