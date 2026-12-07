using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class FeedbackTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "deskpal-feedback-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static CrashReportRedactor TestRedactor() =>
        new(@"C:\Users\Alice", "Alice", "WORKSTATION-9", @"C:\Apps\DeskPal");

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n\t  ")]
    public void Build_RejectsEmptyOrWhitespaceMessage(string input)
    {
        var draft = new FeedbackDraft(FeedbackType.Idea, input, false, "1.3.3", "home");
        Assert.Null(FeedbackPayloadBuilder.Build(draft, TestRedactor()));
    }

    [Theory]
    [InlineData(FeedbackType.Idea, "idea", "[Idea]")]
    [InlineData(FeedbackType.Problem, "problem", "[Problem]")]
    [InlineData(FeedbackType.Praise, "praise", "[Praise]")]
    public void Build_FormatsTypeTagAndPrefix(FeedbackType type, string expectedTag, string expectedPrefix)
    {
        Assert.Equal(expectedTag, FeedbackPayloadBuilder.FormatTypeTag(type));
        Assert.Equal(expectedPrefix, FeedbackPayloadBuilder.FormatTypePrefix(type));

        var payload = FeedbackPayloadBuilder.Build(
            new FeedbackDraft(type, "Great stretch reminder", false, "1.3.3", "today"),
            TestRedactor());

        Assert.NotNull(payload);
        Assert.Equal($"{expectedPrefix} Great stretch reminder", payload.FormattedMessage);
        Assert.Equal("Great stretch reminder", payload.RedactedMessage);
        Assert.Equal("1.3.3", payload.AppVersion);
        Assert.Equal("today", payload.ActivePage);
    }

    [Fact]
    public void Build_RedactsPathsUserNameMachineNameAndIp()
    {
        var raw = @"Crash for Alice on WORKSTATION-9 at C:\Users\Alice\PrivateDocs\secret.pdf from 192.168.1.42";
        var payload = FeedbackPayloadBuilder.Build(
            new FeedbackDraft(FeedbackType.Problem, raw, false, "1.3.3", "settings"),
            TestRedactor());

        Assert.NotNull(payload);
        Assert.DoesNotContain("Alice", payload.RedactedMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WORKSTATION-9", payload.RedactedMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PrivateDocs", payload.RedactedMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret.pdf", payload.RedactedMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("192.168.1.42", payload.RedactedMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(CrashReportRedactor.UserToken, payload.RedactedMessage);
        Assert.Contains(CrashReportRedactor.MachineToken, payload.RedactedMessage);
        Assert.Contains(CrashReportRedactor.IpToken, payload.RedactedMessage);
    }

    [Fact]
    public void Build_TruncatesMessagesOverMaxLength()
    {
        var longText = new string('a', FeedbackPayloadBuilder.MaxMessageLength + 250);
        var payload = FeedbackPayloadBuilder.Build(
            new FeedbackDraft(FeedbackType.Idea, longText, false, "1.3.3"),
            TestRedactor());

        Assert.NotNull(payload);
        Assert.Equal(FeedbackPayloadBuilder.MaxMessageLength, payload.RedactedMessage.Length);
    }

    [Fact]
    public void Build_IncludesScreenshotOnlyWhenOptedInAndWithinLimit()
    {
        var png = new byte[1024];

        var included = FeedbackPayloadBuilder.Build(
            new FeedbackDraft(FeedbackType.Problem, "Layout clipped", true, "1.3.3"),
            TestRedactor(),
            png);
        Assert.NotNull(included);
        Assert.True(included.HasScreenshot);
        Assert.Equal(1024, included.ScreenshotBytes);

        var optOutShot = FeedbackPayloadBuilder.Build(
            new FeedbackDraft(FeedbackType.Problem, "Layout clipped", false, "1.3.3"),
            TestRedactor(),
            png);
        Assert.NotNull(optOutShot);
        Assert.False(optOutShot.HasScreenshot);
        Assert.Equal(0, optOutShot.ScreenshotBytes);

        var oversized = new byte[FeedbackPayloadBuilder.MaxScreenshotBytes + 1];
        var rejectedOversized = FeedbackPayloadBuilder.Build(
            new FeedbackDraft(FeedbackType.Problem, "Layout clipped", true, "1.3.3"),
            TestRedactor(),
            oversized);
        Assert.NotNull(rejectedOversized);
        Assert.False(rejectedOversized.HasScreenshot);
        Assert.Equal(0, rejectedOversized.ScreenshotBytes);
    }

    [Fact]
    public void CanSendToDeveloper_RespectsOptOut()
    {
        Assert.True(FeedbackPayloadBuilder.CanSendToDeveloper(CrashReportingMode.Always));
        Assert.False(FeedbackPayloadBuilder.CanSendToDeveloper(CrashReportingMode.Never));
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(2048, "2 KB")]
    [InlineData(1572864, "1.5 MB")]
    public void FormatByteSize_FormatsReadableUnits(int bytes, string expected)
    {
        Assert.Equal(expected, FeedbackPayloadBuilder.FormatByteSize(bytes));
    }

    [Fact]
    public void LocalFeedbackStore_AddLoadCapAndClear()
    {
        Directory.CreateDirectory(_tempDir);
        var path = Path.Combine(_tempDir, "feedback-history.json");
        var time = new SteppingTimeProvider(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));
        var store = new LocalFeedbackStore(path, time, maxEntries: 2);

        Assert.Empty(store.Load());

        var p1 = FeedbackPayloadBuilder.Build(new FeedbackDraft(FeedbackType.Idea, "First idea", false, "1.3.3"), TestRedactor())!;
        var p2 = FeedbackPayloadBuilder.Build(new FeedbackDraft(FeedbackType.Problem, "Second problem", true, "1.3.3"), TestRedactor(), new byte[64])!;
        var p3 = FeedbackPayloadBuilder.Build(new FeedbackDraft(FeedbackType.Praise, "Third praise", false, "1.3.3"), TestRedactor())!;

        Assert.True(store.Add(p1, sentToDeveloper: true));
        Assert.True(store.Add(p2, sentToDeveloper: false));
        Assert.True(store.Add(p3, sentToDeveloper: true));

        var loaded = store.Load();
        Assert.Equal(2, loaded.Count);
        Assert.Equal("Third praise", loaded[0].Message);
        Assert.Equal(FeedbackType.Praise, loaded[0].Type);
        Assert.True(loaded[0].SentToDeveloper);
        Assert.False(loaded[0].IncludedScreenshot);

        Assert.Equal("Second problem", loaded[1].Message);
        Assert.Equal(FeedbackType.Problem, loaded[1].Type);
        Assert.False(loaded[1].SentToDeveloper);
        Assert.True(loaded[1].IncludedScreenshot);

        Assert.True(store.Clear());
        Assert.Empty(store.Load());
    }

    private sealed class SteppingTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow()
        {
            var current = _now;
            _now = _now.AddMinutes(1);
            return current;
        }
    }
}
