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

    [Fact]
    public void RedactProfilePaths_ShowsTheProfileAndAppDataFoldersAsVariables()
    {
        const string profile = @"C:\Users\Alex Doe";
        const string local = @"C:\Users\Alex Doe\AppData\Local";
        const string roaming = @"C:\Users\Alex Doe\AppData\Roaming";

        Assert.Equal(@"%LOCALAPPDATA%\DeskPal\settings.json", ErrorDetails.RedactProfilePaths(@"C:\Users\Alex Doe\AppData\Local\DeskPal\settings.json", profile, local, roaming));
        Assert.Equal(@"%APPDATA%\DeskPal\x.log", ErrorDetails.RedactProfilePaths(@"c:\users\alex doe\appdata\roaming\DeskPal\x.log", profile, local, roaming));
        Assert.Equal(@"Saved to %USERPROFILE%\Documents\a.txt and %USERPROFILE%/b.txt.", ErrorDetails.RedactProfilePaths(@"Saved to C:\Users\Alex Doe\Documents\a.txt and C:\Users\Alex Doe/b.txt.", profile, local, roaming));
        // Another folder with the same start, and text without a profile path, stay as they are.
        Assert.Equal(@"C:\Users\Alex Doe2\x", ErrorDetails.RedactProfilePaths(@"C:\Users\Alex Doe2\x", profile, local, roaming));
        Assert.Equal(@"D:\Data\settings.json", ErrorDetails.RedactProfilePaths(@"D:\Data\settings.json", profile, local, roaming));
        Assert.Null(ErrorDetails.RedactProfilePaths(null, profile, local, roaming));
    }

    [Fact]
    public void Format_RedactsTheProfileInTheDetailAndTheMessage()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.False(string.IsNullOrEmpty(profile));

        var text = ErrorDetails.Format("Couldn't save", "Failed at " + profile + @"\x.json", Path.Combine(local, "DeskPal", "settings.json"), "1.0");

        Assert.DoesNotContain(profile, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%USERPROFILE%\x.json", text, StringComparison.Ordinal);
        Assert.Contains(@"%LOCALAPPDATA%\DeskPal\settings.json", text, StringComparison.Ordinal);
    }
}
