using DeskPal.Core.Integration;
using Xunit;

namespace DeskPal.Core.Tests;

// A start from a toast click (or any COM start) must not read the activation arguments: Windows App SDK ends the
// process when they are read before the notification manager is registered, and a second copy never registers.
public sealed class NotificationStartOrderTests
{
    [Theory]
    [InlineData("----AppNotificationActivated:")]
    [InlineData("----AppNotificationActivated:action=open&id=6f1c2a7e-0b7d-4d4e-9a55-1f0f3c2b9d10")]
    [InlineData("-Embedding")]
    [InlineData("/Embedding")]
    [InlineData("-EMBEDDING")]
    public void Toast_or_com_start_never_reads_activation(string arg)
    {
        Assert.False(DeskPalLink.MayReadActivation([arg]));
        Assert.False(DeskPalLink.MayReadActivation(["--offscreen", arg]));
    }

    [Theory]
    [InlineData]
    [InlineData("--offscreen")]
    [InlineData("--restart-after", "1234")]
    public void Plain_or_protocol_start_may_read_activation(params string[] args) =>
        Assert.True(DeskPalLink.MayReadActivation(args));
}
