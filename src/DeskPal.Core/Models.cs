namespace DeskPal.Core;

public enum NudgeKind { Stretch, Eyes, Water, Walk, Breathe }

public sealed record StretchInfo(string Id, string Name, string BodyArea, int DurationSeconds, string Instruction, string AssetName);

public sealed record Hold(string Source, string Reason, DateTimeOffset Until, bool Seated = false)
{
    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; init; }
}

public enum BreakOutcome { Done, Skipped }

// A break the user answered today: when, which kind (Stretch and Walk are Move, Eyes, Water) and what they did.
public sealed record BreakLogEntry(DateTimeOffset At, NudgeKind Kind, BreakOutcome Outcome)
{
    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; init; }
}

// A stretch of the day in which no reminders came, and why. Active = still running (it ends at its planned end).
public sealed record HoldSpan(string Source, string Reason, DateTimeOffset From, DateTimeOffset Until, bool Active = false)
{
    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; init; }
}

public sealed record Nudge(
    Guid Id,
    IReadOnlyList<NudgeKind> Kinds,
    NudgeKind Primary,
    string Title,
    string Message,
    string? Instruction,
    StretchInfo? Stretch,
    int? TimedSeconds,
    string AssetName,
    bool IsTest,
    DateTimeOffset ShownAt,
    bool WasSnoozed = false,
    bool IsLongCall = false);

public enum SchedulerEventType { NudgeShown, NudgeDone, NudgeSkipped, NudgeSnoozed, HoldStarted, HoldEnded, EyeCue }

public sealed record SchedulerEvent(SchedulerEventType Type, Nudge? Nudge = null, Hold? Hold = null, int Points = 0);

public abstract record Command;
// Completion is the share of a timed exercise done when Done was clicked (1 = the full countdown or an untimed reminder).
public sealed record DoneCommand(Guid? NudgeId = null, double Completion = 1.0) : Command;
public sealed record SnoozeCommand(Guid? NudgeId = null) : Command;
public sealed record SkipCommand(Guid? NudgeId = null) : Command;
public sealed record TestNudgeCommand : Command;
public sealed record PauseCommand(int? Minutes = null, bool UntilTomorrow = false) : Command;
public sealed record ResumeCommand : Command;
// Shows a break of this kind now (Stretch, Water, Eyes or Walk), outside the usual timers. Refused while a nudge is showing.
public sealed record BreakNowCommand(NudgeKind Kind) : Command;
// Focus is a hold of its own source, so it ends by itself and doesn't cancel a pause.
public sealed record FocusCommand(int Minutes) : Command;
public sealed record FocusOffCommand : Command;

public interface ICommandRouter
{
    bool Execute(Command command);
}
