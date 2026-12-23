using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

/// <summary>Going back to version 1.3.7 must not cost the user their settings: it sets a whole file aside for one name it does not know.</summary>
public sealed class SettingsDowngradeTests : IDisposable
{
    private const string NewField = "AccentChoice";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-downgrade-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");
    private string StatePath => Path.Combine(_dir, "state.json");

    public SettingsDowngradeTests() => Directory.CreateDirectory(_dir);

    // Only the folder this test created.
    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // What 1.3.7 reads and writes. Frozen: never change it to match today's classes. A name, number or type it does not
    // know makes the reading throw, as it did in 1.3.7 (which also took numbers for names; here they fail too).
    private static class V137
    {
        public static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } };

        public enum WaterMode { WithBreaks, Hourly, Off }
        public enum CrashReportingMode { Ask, Always, Never }
        public enum Day { Sunday, Monday, Tuesday, Wednesday, Thursday, Friday, Saturday }
        public enum ThemeChoice { System, Light, Dark }
        public enum AccentChoice { Windows, Blue, Teal, Violet, Rose, Orange }
        public enum MaterialChoice { Mica, Acrylic, Solid }
        public enum CornerChoice { Rounded, Square, ExtraRound }
        public enum DensityChoice { Standard, Comfortable, Compact }
        public enum MotionChoice { FollowWindows, Reduced, Off }

        public static readonly string[] BloopColours = ["Blue", "Mint", "Peach", "Lilac", "Sunny", "Bubblegum"];
        public static readonly string[] Hats = ["None", "Beanie", "PartyHat", "LeafSprig"];
        public static readonly string[] Pots = ["Terracotta", "SkyGlaze", "Cream"];
        public static readonly string[] Characters = ["Bloop", "Pip"];

        public sealed class Settings
        {
            public int SettingsVersion { get; set; }
            public bool MovementEnabled { get; set; } = true;
            public int StretchMinutes { get; set; } = 30;
            public bool EyesEnabled { get; set; } = true;
            public int EyesMinutes { get; set; } = 20;
            public WaterMode Water { get; set; }
            public int WaterGoalMl { get; set; } = 2000;
            public int WalkAfterStretches { get; set; } = 3;
            public bool SitStandEnabled { get; set; }
            public int SitStandMinutes { get; set; } = 30;
            public WorkingHours WorkingHours { get; set; } = new();
            public string AvatarStyle { get; set; } = "flat";
            public string Language { get; set; } = "";
            public string? PendingLanguageRevert { get; set; }
            public DateTimeOffset? PendingLanguageRevertAt { get; set; }
            public PromptText? PendingLanguageRevertText { get; set; }
            public int SproutStage { get; set; } = 2;
            public bool UseNudgeCard { get; set; } = true;
            public int HideNudgeSeconds { get; set; } = 20;
            public bool AnimateTray { get; set; } = true;
            public bool InteractionSounds { get; set; } = true;
            public CrashReportingMode CrashReports { get; set; } = CrashReportingMode.Always;
            public bool CrashNoticePending { get; set; }
            public bool ShareEventsWithAutomationPortal { get; set; }
            public bool AllowExternalControl { get; set; }
            public List<string> ApprovedControlApps { get; set; } = [];
            public Licence Pro { get; set; } = new();
            public Look Look { get; set; } = new();
            public Appearance Appearance { get; set; } = new();
            public Tiles TrayTiles { get; set; } = new();
        }

        public sealed class WorkingHours
        {
            public Day[] Days { get; set; } = [Day.Monday];
            public TimeOnly Start { get; set; } = new(9, 0);
            public TimeOnly End { get; set; } = new(17, 30);
        }

        public sealed class PromptText
        {
            public string Title { get; set; } = "";
            public string Body { get; set; } = "";
            public string Countdown { get; set; } = "";
            public string Keep { get; set; } = "";
            public string GoBack { get; set; } = "";
        }

        public sealed class Licence
        {
            public DateTimeOffset? TrialStartedAt { get; set; }
            public bool StoreOwned { get; set; }
            public DateTimeOffset? StoreCheckedAt { get; set; }
            public bool EndingToastShown { get; set; }
            public bool ExpirySummaryShown { get; set; }
        }

        public sealed class Look
        {
            public string BloopColour { get; set; } = "";
            public string Hat { get; set; } = "";
            public string Pot { get; set; } = "";
            public string Character { get; set; } = "";
        }

        public sealed class Appearance
        {
            public ThemeChoice Theme { get; set; }
            public AccentChoice Accent { get; set; }
            public MaterialChoice Material { get; set; }
            public CornerChoice Corners { get; set; }
            public DensityChoice Density { get; set; }
            public int TextStep { get; set; }
            public MotionChoice Motion { get; set; }
        }

        public sealed class Tiles
        {
            public List<string> Order { get; set; } = [];
            public List<string> Hidden { get; set; } = [];
            public int Columns { get; set; } = 3;
            public int Rows { get; set; } = 2;
        }

        public sealed class Export
        {
            public string? Format { get; set; }
            public int Version { get; set; }
            public Settings? Settings { get; set; }
        }

        public sealed class State
        {
            public List<Hold> Holds { get; set; } = [];
            public int StretchesCompleted { get; set; }
            public string? LastStretchId { get; set; }
            public DateOnly CountersDate { get; set; }
            public int StretchesToday { get; set; }
            public int EyeBreaksToday { get; set; }
            public int WalksToday { get; set; }
            public int WaterMlToday { get; set; }
            public int CarePoints { get; set; }
            public Streaks Streaks { get; set; } = new();
            public Window Ui { get; set; } = new();
        }

        public sealed record Hold(string Source, string Reason, DateTimeOffset Until, bool Seated = false);

        public sealed class Streaks
        {
            public List<DayRecord> History { get; set; } = [];
            public int[] Bests { get; set; } = [];
            public int[] Celebrated { get; set; } = [];
            public DateOnly PausedDate { get; set; }
            public DateOnly RecapShownWeek { get; set; }
        }

        public sealed class DayRecord
        {
            public DateOnly Date { get; set; }
            public int Stretches { get; set; }
            public int EyeBreaks { get; set; }
            public int Walks { get; set; }
            public int GoalStretches { get; set; }
            public int GoalEyes { get; set; }
            public int GoalWalks { get; set; }
            public int WaterMl { get; set; }
            public int GoalWaterMl { get; set; }
            public bool Relaxed { get; set; }
        }

        public sealed class Window
        {
            public bool FirstRunShown { get; set; }
            public bool CloseHintShown { get; set; }
            public bool DiscoverTipSeen { get; set; }
            public string WhatsNewSeen { get; set; } = "";
            public int X { get; set; }
            public int Y { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
        }
    }

    private static T ReadAs137<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), V137.Json)!;

    // Every saved enum in the object, its groups and its lists.
    private static IEnumerable<(string Name, object Owner, PropertyInfo Property, Type Enum)> SavedEnums(object group, string prefix = "")
    {
        foreach (var p in group.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanWrite || p.GetIndexParameters().Length > 0) continue;
            var name = prefix + p.Name;
            var type = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType.GetElementType() ?? p.PropertyType;
            if (type.IsEnum) { yield return (name, group, p, type); continue; }
            Assert.False(type.GetGenericArguments().Any(a => a.IsEnum), name + ": this test does not cover a list of enums yet");
            var value = p.GetValue(group);
            IEnumerable parts = (value is IEnumerable list and not string) ? list : new[] { value };
            foreach (var part in parts)
                if (part is not null && part.GetType().Assembly == typeof(DeskPalSettings).Assembly)
                    foreach (var e in SavedEnums(part, name + ".")) yield return e;
        }
    }

    // Saves the object once for every value of every enum in it and reads the file and its .bak as 1.3.7 does.
    private static List<string> SaveEveryEnumValue<TOld>(object saved, string path, Action save)
    {
        var enums = SavedEnums(saved).ToList();
        foreach (var (name, owner, property, type) in enums)
        {
            var before = property.GetValue(owner);
            foreach (var value in Enum.GetValues(type))
            {
                object set = value;
                if (property.PropertyType.IsArray)
                {
                    var array = Array.CreateInstance(type, 1);
                    array.SetValue(value, 0);
                    set = array;
                }
                property.SetValue(owner, set);
                save();
                foreach (var file in new[] { path, path + ".bak" }.Where(File.Exists))
                {
                    var error = Record.Exception(() => { ReadAs137<TOld>(file); });
                    Assert.True(error is null, $"1.3.7 cannot read {Path.GetFileName(file)} with {name} = {value}: {error?.Message}");
                }
            }
            property.SetValue(owner, before);
        }
        return enums.Select(e => e.Name).ToList();
    }

    [Fact]
    public void EverySavedChoice_IsReadableByTheOldVersion_InSettings()
    {
        var settings = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, PendingLanguageRevertText = new LanguagePromptText() };
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        var names = SaveEveryEnumValue<V137.Settings>(settings, SettingsPath, () => Assert.Equal(SettingsSaveResult.Saved, file.Save(settings)));
        foreach (var name in new[] { "Water", "CrashReports", "WorkingHours.Days", "Appearance.Theme", "Appearance.Accent", "Appearance.Motion" })
            Assert.Contains(name, names);
    }

    [Fact]
    public void EverySavedChoice_IsReadableByTheOldVersion_InState()
    {
        var at = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var state = new DeskPalState
        {
            Holds = [new Hold("manual", "Paused", at)],
            BreakLog = [new BreakLogEntry(at, NudgeKind.Eyes, BreakOutcome.Done)],
            HoldSpans = [new HoldSpan("manual", "Paused", at, at.AddHours(1))],
            HoldStarts = { ["manual"] = at },
            CarePoints = 340,
        };
        state.Streaks.History.Add(new DayRecord { Date = new DateOnly(2026, 12, 21), Stretches = 3 });
        var file = new StateFile(StatePath, TimeProvider.System);
        var names = SaveEveryEnumValue<V137.State>(state, StatePath, () => Assert.Equal(SettingsSaveResult.Saved, file.Save(state)));
        Assert.Contains("BreakLog.Outcome", names);

        var old = ReadAs137<V137.State>(StatePath);
        Assert.Equal((340, 3, "manual"), (old.CarePoints, old.Streaks.History.Single().Stretches, old.Holds.Single().Source));
    }

    // The look is saved as text. 1.3.7 loads an unknown name as the default, but refuses to import a file with one.
    [Fact]
    public void EveryLookName_IsKnownToTheOldImport()
    {
        Assert.Empty(Enum.GetNames<BloopColour>().Except(V137.BloopColours));
        Assert.Empty(Enum.GetNames<BloopHat>().Except(V137.Hats));
        Assert.Empty(Enum.GetNames<PotStyle>().Except(V137.Pots));
        Assert.Empty(Enum.GetNames<PalCharacter>().Except(V137.Characters));
    }

    private void Save(AccentChoice accent)
    {
        var settings = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion, StretchMinutes = 45 };
        settings.Appearance.Accent = accent;
        Assert.Equal(SettingsSaveResult.Saved, new SettingsFile(SettingsPath, TimeProvider.System).Save(settings));
    }

    // As at a start of the app. Every file here has StretchMinutes 45, so defaults would show.
    private DeskPalSettings Start(bool migrates = false)
    {
        var settings = new SettingsFile(SettingsPath, TimeProvider.System).Load();
        Assert.Equal(migrates, settings.Migrate());
        Assert.Equal(45, settings.StretchMinutes);
        Assert.Empty(Directory.GetFiles(_dir, "*corrupt*"));
        return settings;
    }

    private void WriteFile(string appearance, int version = 4) =>
        File.WriteAllText(SettingsPath, $$"""{ "SettingsVersion": {{version}}, "StretchMinutes": 45, "CrashReports": "Always", "Appearance": { {{appearance}} } }""");

    private (string? Old, string? New) FieldsOnDisk()
    {
        var appearance = JsonNode.Parse(File.ReadAllText(SettingsPath))!["Appearance"]!;
        return ((string?)appearance["Accent"], (string?)appearance[NewField]);
    }

    [Fact]
    public void EveryAccent_ComesBackAfterARestart()
    {
        foreach (var accent in Enum.GetValues<AccentChoice>())
        {
            Save(accent);
            Assert.Equal((accent == AccentChoice.MidnightInk ? "Windows" : accent.ToString(), accent.ToString()), FieldsOnDisk());
            Assert.Equal(accent, Start().Appearance.Accent);
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("true")]
    [InlineData("\"\"")]
    [InlineData("\"Gold\"")]
    [InlineData("\"3\"")]
    [InlineData("\"Blue, Rose\"")]
    [InlineData("\"\\ud800\"")]
    [InlineData("{ \"Name\": \"Blue\" }")]
    [InlineData("[ \"Blue\" ]")]
    public void ANewFieldThatCannotBeUsed_LeavesTheOldOne(string value)
    {
        foreach (var old in new[] { AccentChoice.Teal, AccentChoice.Windows })
        {
            WriteFile($"\"Accent\": \"{old}\", \"{NewField}\": {value}");
            Assert.Equal(old, Start().Appearance.Accent);
            WriteFile($"\"{NewField}\": {value}, \"Accent\": \"{old}\"");
            Assert.Equal(old, Start().Appearance.Accent);
        }
    }

    [Theory]
    [InlineData("Violet", "Windows")]
    [InlineData("MidnightInk", "Windows")]
    [InlineData("Windows", "Blue")]
    public void TheNewFieldWins_InEitherOrder(string chosen, string old)
    {
        WriteFile($"\"Accent\": \"{old}\", \"{NewField}\": \"{chosen}\"");
        Assert.Equal(chosen, Start().Appearance.Accent.ToString());
        WriteFile($"\"{NewField}\": \"{chosen}\", \"Accent\": \"{old}\"");
        Assert.Equal(chosen, Start().Appearance.Accent.ToString());
    }

    [Fact]
    public void AnOldFieldWithMidnightInk_StillLoads()
    {
        WriteFile("\"Accent\": \"MidnightInk\"");
        Assert.Equal(AccentChoice.MidnightInk, Start().Appearance.Accent);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void AFileOfTheOldVersionOnWindows_MovesToMidnightInkOnce(int version)
    {
        WriteFile("\"Accent\": \"Windows\"", version);
        var settings = Start(migrates: true);
        Assert.Equal(AccentChoice.MidnightInk, settings.Appearance.Accent);

        new SettingsFile(SettingsPath, TimeProvider.System).Save(settings);
        Assert.Equal(("Windows", "MidnightInk"), FieldsOnDisk());
        settings = Start();
        settings.Appearance.Accent = AccentChoice.Windows;
        new SettingsFile(SettingsPath, TimeProvider.System).Save(settings);
        Assert.Equal(AccentChoice.Windows, Start().Appearance.Accent);
    }

    [Fact]
    public void AfterARunOfTheOldVersion_ItsChoiceCounts()
    {
        Save(AccentChoice.MidnightInk);
        var old = ReadAs137<V137.Settings>(SettingsPath);
        Assert.Equal((V137.AccentChoice.Windows, 45), (old.Appearance.Accent, old.StretchMinutes));

        // It saves without the field it does not know.
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(old, V137.Json));
        Assert.Equal(AccentChoice.MidnightInk, Start(migrates: true).Appearance.Accent);

        old.Appearance.Accent = V137.AccentChoice.Blue;
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(old, V137.Json));
        Assert.Equal(AccentChoice.Blue, Start().Appearance.Accent);
    }

    [Fact]
    public void ACopyOfAnOldFile_IsNotAnOldFile()
    {
        WriteFile("\"Accent\": \"Windows\"");
        var copy = SettingsTransfer.Snapshot(new SettingsFile(SettingsPath, TimeProvider.System).Load());
        copy.Migrate();
        Assert.Equal(AccentChoice.Windows, copy.Appearance.Accent);
    }

    [Fact]
    public void AnExport_IsReadableByTheOldVersion_AndKeepsTheAccentHere()
    {
        foreach (var accent in Enum.GetValues<AccentChoice>())
        {
            var settings = new DeskPalSettings { StretchMinutes = 45 };
            settings.Appearance.Accent = accent;
            var json = SettingsTransfer.Export(settings);

            var old = JsonSerializer.Deserialize<V137.Export>(json, V137.Json)!;
            Assert.Equal((SettingsTransfer.FormatName, 1, 45), (old.Format, old.Version, old.Settings!.StretchMinutes));
            Assert.Equal(accent == AccentChoice.MidnightInk ? "Windows" : accent.ToString(), old.Settings.Appearance.Accent.ToString());

            Assert.True(SettingsTransfer.TryImport(json, new DeskPalSettings(), out var imported));
            Assert.Equal(accent, imported.Appearance.Accent);
        }
    }

    [Fact]
    public void AnExportOfTheOldVersion_KeepsWindows()
    {
        var json = JsonSerializer.Serialize(new V137.Export { Format = "deskpal-settings", Version = 1, Settings = new V137.Settings { StretchMinutes = 45 } }, V137.Json);
        Assert.True(SettingsTransfer.TryImport(json, new DeskPalSettings(), out var imported));
        Assert.Equal((AccentChoice.Windows, 45), (imported.Appearance.Accent, imported.StretchMinutes));
    }

    // Merging and the record of what the user touched go over the public settings.
    [Fact]
    public void TheAppearanceHasOneAccent_AndNoOtherNewSetting() =>
        Assert.Equal("Accent Corners Density Material Motion TextStep Theme", string.Join(' ',
            typeof(AppearanceSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite).Select(p => p.Name).Order(StringComparer.Ordinal)));

    [Theory]
    [InlineData(false, AccentChoice.MidnightInk)]
    [InlineData(true, AccentChoice.Windows)]
    public void AFileThatOpensLater_GivesItsAccent_UnlessTheUserPickedOne(bool picked, AccentChoice expected)
    {
        WriteFile("\"Accent\": \"Windows\"");
        var file = new SettingsFile(SettingsPath, TimeProvider.System);
        DeskPalSettings live;
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None)) live = file.Load();
        Assert.True(file.IsUnreadable);
        live.Appearance.Accent = picked ? AccentChoice.Windows : live.Appearance.Accent;

        Assert.Equal(SettingsResumeResult.Resumed, file.TryResume(live, DateTimeOffset.UtcNow));
        Assert.Equal((expected, 45), (live.Appearance.Accent, live.StretchMinutes));
        file.Save(live);
        Assert.Equal(("Windows", expected.ToString()), FieldsOnDisk());
        Assert.Equal(expected, Start().Appearance.Accent);
    }
}
