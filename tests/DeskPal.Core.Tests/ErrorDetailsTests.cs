namespace DeskPal.Core.Tests;

public sealed class ErrorDetailsTests
{
    [Fact]
    public void Format_IncludesTitleMessageDetailAndVersion()
    {
        var text = ErrorDetails.Format(
            "Couldn't save settings",
            "The settings file is read-only or locked.",
            @"C:\Data\settings.json",
            "1.3.6");

        var nl = Environment.NewLine;
        Assert.Equal(
            $"Couldn't save settings{nl}The settings file is read-only or locked.{nl}{nl}C:\\Data\\settings.json{nl}Desk Pal 1.3.6",
            text);
    }

    [Fact]
    public void Format_OmitsDuplicateTitleAndBlankDetails()
    {
        var text = ErrorDetails.Format(
            "Same line",
            "Same line",
            "   ",
            null);

        Assert.Equal("Same line", text);
    }

    [Fact]
    public void Format_HandlesNullTitleWithDetail()
    {
        var text = ErrorDetails.Format(null, "Store error", "IOException: timeout", null);
        var nl = Environment.NewLine;
        Assert.Equal($"Store error{nl}{nl}IOException: timeout", text);
    }
}
