using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Exporting to the path chosen in the save picker: the picker's empty file is swapped, anything else is left alone.
public sealed class PickedExportFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-picked-" + Guid.NewGuid().ToString("N"));
    private string Picked => Path.Combine(_dir, "a.json");
    private string Numbered => Path.Combine(_dir, "a (2).json");

    public PickedExportFileTests() => Directory.CreateDirectory(Path.Combine(_dir, "other"));

    // Only the folder this test created.
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string[] Names() => [.. Directory.GetFiles(_dir).Select(f => Path.GetFileName(f)).Order()];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePickedName_GetsTheExport_AndNoOtherFileStays(bool pickerMadeAFile)
    {
        if (pickerMadeAFile) File.WriteAllBytes(Picked, []);
        Assert.Equal(Picked, SettingsTransfer.WriteExportFile(Picked, "{}"));
        Assert.Equal("{}", File.ReadAllText(Picked));
        Assert.Equal(["a.json"], Names());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALink_IsNeverFollowedOrReplaced(bool targetExists)
    {
        var target = Path.Combine(_dir, "other", "target.json");
        if (targetExists) File.WriteAllBytes(target, []);
        try { File.CreateSymbolicLink(Picked, target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // this account may not create links

        Assert.Equal(Numbered, SettingsTransfer.WriteExportFile(Picked, "{}"));
        Assert.Equal(target, new FileInfo(Picked).LinkTarget);
        Assert.Equal(targetExists, File.Exists(target));
        if (targetExists) Assert.Empty(File.ReadAllBytes(target));
    }
}
