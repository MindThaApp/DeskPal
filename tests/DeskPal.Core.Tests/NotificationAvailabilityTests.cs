using Xunit;

namespace DeskPal.Core.Tests;

// When Windows notifications could not be set up, reminders still show inside Desk Pal and Settings names the real cause.
public sealed class NotificationAvailabilityTests
{
    [Fact]
    public void DataNotice_UsesTheCardWheneverWindowsNotificationsAreNotSetUp()
    {
        Assert.False(NotificationAvailability.DataNoticeInApp(NotificationRegistration.Registered));
        Assert.True(NotificationAvailability.DataNoticeInApp(NotificationRegistration.TestCopy));
        Assert.True(NotificationAvailability.DataNoticeInApp(NotificationRegistration.NotYet));
        Assert.True(NotificationAvailability.DataNoticeInApp(NotificationRegistration.Failed(unchecked((int)0x8007007E), "x")));
    }

    [Fact]
    public void Registered_UsesTheChosenStyleAndShowsNoLine()
    {
        var r = NotificationRegistration.Registered;
        Assert.True(r.ToastsAvailable);
        Assert.True(NotificationAvailability.UseInAppCard(preferCard: true, r));
        Assert.False(NotificationAvailability.UseInAppCard(preferCard: false, r));
        Assert.True(NotificationAvailability.StyleChoiceEnabled(r));
        Assert.Null(NotificationAvailability.StatusLine(r));
        Assert.Null(NotificationAvailability.Details(r));
    }

    [Fact]
    public void Failed_ShowsRemindersInsideTheAppAndNamesTheCode()
    {
        var r = NotificationRegistration.Failed(unchecked((int)0x8007007E), "System.IO.FileNotFoundException 0x8007007E");
        Assert.False(r.ToastsAvailable);
        Assert.True(NotificationAvailability.UseInAppCard(preferCard: false, r));
        Assert.True(NotificationAvailability.UseInAppCard(preferCard: true, r));
        Assert.False(NotificationAvailability.StyleChoiceEnabled(r));
        var line = NotificationAvailability.StatusLine(r);
        Assert.NotNull(line);
        Assert.Equal("Settings_Notifications_Failed", line.Value.Key);
        Assert.Equal("0x8007007E", Assert.Single(line.Value.Args));
        Assert.Contains("0x8007007E", NotificationAvailability.Details(r));
        Assert.Contains("System.IO.FileNotFoundException", NotificationAvailability.Details(r));
    }

    [Fact]
    public void TestCopy_HasItsOwnLine()
    {
        var r = NotificationRegistration.TestCopy;
        Assert.False(r.ToastsAvailable);
        Assert.True(NotificationAvailability.UseInAppCard(preferCard: false, r));
        Assert.False(NotificationAvailability.StyleChoiceEnabled(r));
        var line = NotificationAvailability.StatusLine(r);
        Assert.NotNull(line);
        Assert.Equal("Settings_Notifications_TestCopy", line.Value.Key);
        Assert.Empty(line.Value.Args);
        Assert.Null(NotificationAvailability.Details(r));
    }

    [Fact]
    public void EachCauseHasItsOwnText()
    {
        var failed = NotificationAvailability.StatusLine(NotificationRegistration.Failed(1, "x"))!.Value.Key;
        var test = NotificationAvailability.StatusLine(NotificationRegistration.TestCopy)!.Value.Key;
        Assert.NotEqual(failed, test);
    }

    [Fact]
    public void BeforeTheStartStep_NothingIsClaimed()
    {
        var r = NotificationRegistration.NotYet;
        Assert.False(r.ToastsAvailable);
        Assert.Null(NotificationAvailability.StatusLine(r));
        Assert.True(NotificationAvailability.StyleChoiceEnabled(r));
    }
}
