using System.Runtime.InteropServices;

namespace DeskPal.Core.Tests;

// Windows refuses some change subscriptions in an unpackaged run (AccessibilitySettings.HighContrastChanged throws
// COMException 0x80070490 with an empty message). One refused subscription must not stop the others, and the log
// line must name the exception type and HRESULT.
public sealed class SystemWatchTests
{
    [Fact]
    public void Describe_NamesTypeAndHResult_WhenMessageIsEmpty()
    {
        var ex = new COMException("", unchecked((int)0x80070490));
        var text = ErrorDetails.Describe(ex);
        Assert.Contains("System.Runtime.InteropServices.COMException", text);
        Assert.Contains("0x80070490", text);
    }

    [Fact]
    public void Describe_KeepsTheMessage_WhenThereIsOne()
    {
        var text = ErrorDetails.Describe(new InvalidOperationException("boom"));
        Assert.Contains("System.InvalidOperationException", text);
        Assert.Contains("boom", text);
    }

    [Fact]
    public void SubscribeEach_ARefusedSubscriptionDoesNotStopTheNext()
    {
        var log = new List<string>();
        var colourSubscribed = false;
        var ok = SystemWatch.SubscribeEach(log.Add,
            ("high contrast", () => throw new COMException("", unchecked((int)0x80070490))),
            ("colour values", () => colourSubscribed = true));

        Assert.True(colourSubscribed);
        Assert.Equal(1, ok);
        var line = Assert.Single(log);
        Assert.Contains("high contrast", line);
        Assert.Contains("0x80070490", line);
    }

    [Fact]
    public void SubscribeEach_LogsNothingWhenAllSucceed()
    {
        var log = new List<string>();
        var ok = SystemWatch.SubscribeEach(log.Add, ("a", () => { }), ("b", () => { }));
        Assert.Equal(2, ok);
        Assert.Empty(log);
    }
}
