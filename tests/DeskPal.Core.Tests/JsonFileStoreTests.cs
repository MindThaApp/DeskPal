using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class JsonFileStoreTests : IDisposable
{
    public class Doc
    {
        public int Value { get; set; }
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-store-" + Guid.NewGuid().ToString("N"));

    public JsonFileStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string P => Path.Combine(_dir, "doc.json");

    [Fact]
    public void CorruptMainWithGoodBackupReturnsBackupAndKeepsIt()
    {
        File.WriteAllText(P, "{ not json");
        File.WriteAllText(P + ".bak", "{ \"Value\": 7 }");
        var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
        Assert.Equal(7, d.Value);
        Assert.True(File.Exists(P + ".bak"));
        Assert.Single(Directory.GetFiles(_dir, "*.corrupt-*"));
    }

    [Fact]
    public void CorruptMainWithoutBackupReturnsDefaultAndQuarantinesOnce()
    {
        File.WriteAllText(P, "{ not json");
        var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
        Assert.Equal(0, d.Value);
        Assert.False(File.Exists(P));
        Assert.Single(Directory.GetFiles(_dir, "*.corrupt-*"));
    }

    [Fact]
    public void SaveThenLoadRoundTrips()
    {
        JsonFileStore.Save(P, new Doc { Value = 3 });
        JsonFileStore.Save(P, new Doc { Value = 4 });
        Assert.Equal(4, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void QuarantineNeverOverwritesExistingCorruptFiles()
    {
        for (var round = 0; round < 3; round++)
        {
            File.WriteAllText(P, "{ bad " + round);
            JsonFileStore.Load<Doc>(P, TimeProvider.System);
        }
        var files = Directory.GetFiles(_dir, "*.corrupt-*");
        Assert.Equal(3, files.Length);
        Assert.Equal(3, files.Select(File.ReadAllText).Distinct().Count());
    }

    [Fact]
    public void LockedFileIsNotQuarantinedAndThrows()
    {
        File.WriteAllText(P, "{ \"Value\": 1 }");
        using (new FileStream(P, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => JsonFileStore.Load<Doc>(P, TimeProvider.System));
        }
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
        Assert.Equal(1, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }
}
