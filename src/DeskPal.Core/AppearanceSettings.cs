using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPal.Core;

public enum ThemeChoice { System, Light, Dark }
// MidnightInk is Desk Pal's own identity colour and the default; Windows follows the Windows accent. New members go last (saved files keep their meaning).
public enum AccentChoice { Windows, Blue, Teal, Violet, Rose, Orange, MidnightInk }
public enum MaterialChoice { Mica, Acrylic, Solid }
public enum CornerChoice { Rounded, Square, ExtraRound }
public enum DensityChoice { Standard, Comfortable, Compact }
public enum MotionChoice { FollowWindows, Reduced, Off }

// Look and feel of the app chrome (windows, settings, panels, cards, tray pop-up). Pet art is content and is not touched.
// Every default equals the look before this section existed. Missing fields in older files load as these defaults.
public sealed class AppearanceSettings
{
    public const int TextStepMin = -1;
    public const int TextStepMax = 3;

    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    // Saved in two fields, see the end of this class.
    [JsonIgnore]
    public AccentChoice Accent
    {
        get => _accent;
        set { _accent = value; AccentFromOldFile = false; }
    }
    public MaterialChoice Material { get; set; } = MaterialChoice.Mica;
    public CornerChoice Corners { get; set; } = CornerChoice.Rounded;
    public DensityChoice Density { get; set; } = DensityChoice.Standard;
    // In-app text size step on top of Windows text scaling; each step is +1 px on the base size.
    public int TextStep { get; set; }
    public MotionChoice Motion { get; set; } = MotionChoice.FollowWindows;

    public bool IsDefault =>
        Theme == ThemeChoice.System && Accent == AccentChoice.MidnightInk && Material == MaterialChoice.Mica
        && Corners == CornerChoice.Rounded && Density == DensityChoice.Standard && TextStep == 0
        && Motion == MotionChoice.FollowWindows;

    // Repairs out-of-range values from a hand-edited file. Returns true when something changed.
    public bool Clamp()
    {
        var changed = false;
        if (!Enum.IsDefined(Theme)) { Theme = ThemeChoice.System; changed = true; }
        if (!Enum.IsDefined(Accent)) { Accent = AccentChoice.MidnightInk; changed = true; }
        if (!Enum.IsDefined(Material)) { Material = MaterialChoice.Mica; changed = true; }
        if (!Enum.IsDefined(Corners)) { Corners = CornerChoice.Rounded; changed = true; }
        if (!Enum.IsDefined(Density)) { Density = DensityChoice.Standard; changed = true; }
        if (!Enum.IsDefined(Motion)) { Motion = MotionChoice.FollowWindows; changed = true; }
        var step = Math.Clamp(TextStep, TextStepMin, TextStepMax);
        if (step != TextStep) { TextStep = step; changed = true; }
        return changed;
    }

    // Appearance only: nothing outside this object is touched.
    public void Reset()
    {
        Theme = ThemeChoice.System;
        Accent = AccentChoice.MidnightInk;
        Material = MaterialChoice.Mica;
        Corners = CornerChoice.Rounded;
        Density = DensityChoice.Standard;
        TextStep = 0;
        Motion = MotionChoice.FollowWindows;
    }

    // The accent in the file. Version 1.3.7 sets a whole settings file aside when it does not know a name in it, so the field it
    // reads only ever gets a name it knows, and a field of its own holds the real choice. The two can come in any order.
    private AccentChoice _accent = AccentChoice.MidnightInk;
    private bool _choiceFieldSeen;
    private bool _choiceFieldUsed;

    // True while the accent comes from a file without the newer field, so from version 1.3.7 or older.
    internal bool AccentFromOldFile { get; private set; }

    [JsonInclude, JsonPropertyName("Accent")]
    internal AccentChoice AccentFieldForOldVersions
    {
        get => _accent is >= AccentChoice.Windows and <= AccentChoice.Orange ? _accent : AccentChoice.Windows;
        set
        {
            if (!_choiceFieldUsed) _accent = value;
            AccentFromOldFile = !_choiceFieldSeen;
        }
    }

    // Anything but a known name is passed over, whatever its type; the older field counts then.
    [JsonInclude, JsonPropertyName("AccentChoice")]
    internal JsonElement AccentChoiceField
    {
        get => JsonSerializer.SerializeToElement(_accent.ToString());
        set
        {
            _choiceFieldSeen = true;
            AccentFromOldFile = false;
            var text = value.GetRawText();
            foreach (var accent in Enum.GetValues<AccentChoice>())
                if (text == $"\"{accent}\"") (_accent, _choiceFieldUsed) = (accent, true);
        }
    }
}
