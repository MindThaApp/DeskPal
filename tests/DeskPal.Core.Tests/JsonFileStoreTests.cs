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
    public void LockedMainReturnsDefaultsDoesNotThrowAndBlocksSave()
    {
        File.WriteAllText(P, "{ \"Value\": 1 }");
        using (new FileStream(P, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
            Assert.Equal(0, d.Value);
            Assert.True(JsonFileStore.IsWriteProtected(P));
            Assert.ThrowsAny<IOException>(() => JsonFileStore.Save(P, new Doc { Value = 99 }));
        }
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
        Assert.Equal(1, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
        Assert.False(JsonFileStore.IsWriteProtected(P));
        JsonFileStore.Save(P, new Doc { Value = 2 });
        Assert.Equal(2, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void CorruptMainAndCorruptBackupKeepsACopyOfTheBackup()
    {
        File.WriteAllText(P, "{ bad");
        File.WriteAllText(P + ".bak", "{ also bad");
        var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
        Assert.Equal(0, d.Value);
        JsonFileStore.Save(P, new Doc { Value = 1 });
        JsonFileStore.Save(P, new Doc { Value = 2 }); // second save overwrites the .bak
        Assert.Single(Directory.GetFiles(_dir, "*.corrupt-*"));
        var kept = Directory.GetFiles(_dir, "*.bak-corrupt-*");
        Assert.Single(kept);
        Assert.Equal("{ also bad", File.ReadAllText(kept[0]));
    }

    [Fact]
    public void LockedBackupBlocksSaveSoItIsNotOverwritten()
    {
        File.WriteAllText(P, "{ bad");
        File.WriteAllText(P + ".bak", "{ \"Value\": 5 }");
        using (new FileStream(P + ".bak", FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
            Assert.Equal(0, d.Value);
            Assert.True(JsonFileStore.IsWriteProtected(P));
            Assert.ThrowsAny<IOException>(() => JsonFileStore.Save(P, new Doc { Value = 9 }));
        }
        Assert.Equal("{ \"Value\": 5 }", File.ReadAllText(P + ".bak"));
        Assert.False(File.Exists(P));
        // Next start (backup no longer locked): the user's data comes back, nothing was lost.
        Assert.Equal(5, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
        Assert.False(JsonFileStore.IsWriteProtected(P));
    }

    [Fact]
    public void MissingMainWithGoodBackupRecoversAndSurvivesTwoSaves()
    {
        File.WriteAllText(P + ".bak", "{ \"Value\": 8 }");
        var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
        Assert.Equal(8, d.Value);
        Assert.Equal(8, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value); // exit before any save, start again
        JsonFileStore.Save(P, d);
        JsonFileStore.Save(P, new Doc { Value = 9 });
        Assert.Equal(9, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
        Assert.Equal(8, System.Text.Json.JsonSerializer.Deserialize<Doc>(File.ReadAllText(P + ".bak"))!.Value);
    }

    [Fact]
    public void LockReleasedWithinTheRetryWindowStillLoads()
    {
        File.WriteAllText(P, "{ \"Value\": 6 }");
        var gate = new FileStream(P, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(() => { Thread.Sleep(350); gate.Dispose(); });
        Assert.Equal(6, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
        release.Wait();
        Assert.False(JsonFileStore.IsWriteProtected(P));
    }

    [Fact]
    public void RecoveredBackupContentIsUnchangedAndMainIsRestoredOnSave()
    {
        File.WriteAllText(P, "{ bad");
        File.WriteAllText(P + ".bak", "{ \"Value\": 7 }");
        var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
        Assert.Equal("{ \"Value\": 7 }", File.ReadAllText(P + ".bak"));
        JsonFileStore.Save(P, d);
        Assert.Equal(7, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void ConcurrentSavesNeverCorruptTheFileOrLeaveTempFiles()
    {
        JsonFileStore.Save(P, new Doc { Value = 0 });
        Parallel.For(1, 200, i => JsonFileStore.Save(P, new Doc { Value = i }));
        var d = JsonFileStore.Load<Doc>(P, TimeProvider.System);
        Assert.InRange(d.Value, 1, 199);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
    }

    [Fact]
    public void FailedSaveRemovesItsTempFileAndKeepsTheOldFile()
    {
        JsonFileStore.Save(P, new Doc { Value = 3 });
        using (new FileStream(P, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => JsonFileStore.Save(P, new Doc { Value = 4 }));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.Equal(3, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void NewerValidTempIsFoundAndRestoredWithMainKeptAsBackup()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        var tmp = P + ".abcd1234.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 2 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(tmp, JsonFileStore.FindNewerTemp<Doc>(P));
        Assert.True(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(2, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
        Assert.Equal(1, System.Text.Json.JsonSerializer.Deserialize<Doc>(File.ReadAllText(P + ".bak"))!.Value);
        Assert.False(File.Exists(tmp));
    }

    [Fact]
    public void OlderOrBrokenTempIsIgnored()
    {
        File.WriteAllText(P, "{ \"Value\": 1 }");
        var old = P + ".aaaaaaaa.tmp";
        File.WriteAllText(old, "{ \"Value\": 2 }");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddMinutes(-5));
        var broken = P + ".bbbbbbbb.tmp";
        File.WriteAllText(broken, "{ half");
        File.SetLastWriteTimeUtc(broken, DateTime.UtcNow.AddMinutes(5));
        Assert.Null(JsonFileStore.FindNewerTemp<Doc>(P));
        Assert.True(File.Exists(old) && File.Exists(broken)); // nothing is deleted
    }

    [Fact]
    public void ForeignNamedTempIsNotOffered()
    {
        File.WriteAllText(P, "{ \"Value\": 1 }");
        var foreign = P + ".not-hex!.tmp";
        File.WriteAllText(foreign, "{ \"Value\": 2 }");
        File.SetLastWriteTimeUtc(foreign, DateTime.UtcNow.AddMinutes(5));
        Assert.Null(JsonFileStore.FindNewerTemp<Doc>(P));
        Assert.True(File.Exists(foreign));
    }

    [Fact]
    public void TempIsOfferedWhenMainIsMissing()
    {
        var tmp = P + ".cccccccc.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 4 }");
        Assert.Equal(tmp, JsonFileStore.FindNewerTemp<Doc>(P));
        Assert.True(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(4, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void BlockWritesStopsSave()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        JsonFileStore.BlockWrites(P);
        Assert.ThrowsAny<IOException>(() => JsonFileStore.Save(P, new Doc { Value = 2 }));
        Assert.Equal(1, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void TempOlderThanTheBackupIsNotOfferedWhenMainIsMissing()
    {
        File.WriteAllText(P + ".bak", "{ \"Value\": 1 }");
        var tmp = P + ".dddddddd.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 0 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddHours(-1));
        Assert.Null(JsonFileStore.FindNewerTemp<Doc>(P));
        Assert.False(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(1, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void RestoreKeepsBothCurrentCopiesUnderTheirOwnNames()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        JsonFileStore.Save(P, new Doc { Value = 2 }); // main 2, bak 1
        var tmp = P + ".eeeeeeee.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 3 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(5));
        Assert.True(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        JsonFileStore.Save(P, new Doc { Value = 4 });
        JsonFileStore.Save(P, new Doc { Value = 5 }); // rotates the .bak again
        var kept = Directory.GetFiles(_dir, "*.before-restore-*").Select(File.ReadAllText).ToList();
        Assert.Equal(2, kept.Count);
        Assert.Contains(kept, k => k.Contains("\"Value\": 1"));
        Assert.Contains(kept, k => k.Contains("\"Value\": 2"));
    }

    [Fact]
    public void ADamagedFileAtARestore_IsKeptUnderItsOwnName_AndTheGoodBackupStays()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        JsonFileStore.Save(P, new Doc { Value = 2 }); // main 2, bak 1
        File.WriteAllText(P, "{ half");
        var bak = File.ReadAllBytes(P + ".bak");
        var tmp = P + ".eeeeeeee.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 3 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(4));
        Assert.True(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(3, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
        Assert.Equal(bak, File.ReadAllBytes(P + ".bak"));
        Assert.Equal("{ half", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "*.corrupt-*.json"))));
    }

    [Fact]
    public void ARestoreThatFailsAgain_AddsNoFurtherCopies()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        JsonFileStore.Save(P, new Doc { Value = 2 }); // main 2, bak 1
        var tmp = P + ".eeeeeeee.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 3 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(4));
        using (new FileStream(P, FileMode.Open, FileAccess.Read, FileShare.Read)) // can be read, not replaced
            for (var click = 0; click < 3; click++)
                Assert.False(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(2, Directory.GetFiles(_dir, "*.before-restore-*").Length); // one of the file, one of its .bak
        Assert.True(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(2, Directory.GetFiles(_dir, "*.before-restore-*").Length);
        Assert.Equal(3, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void ARestoreThatFails_BecauseAnotherProgramHasTheFileOpenForWriting_CopiesItOnce()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        var tmp = P + ".eeeeeeee.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 3 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(4));
        using (new FileStream(P, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) // can be read, not replaced
            for (var click = 0; click < 3; click++)
                Assert.False(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Single(Directory.GetFiles(_dir, "*.before-restore-*"));
        Assert.Equal(1, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void RestoreRefusesWhenTheMainFileHasBecomeNewer()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        var tmp = P + ".ffffffff.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 2 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(-1));
        Assert.False(JsonFileStore.RestoreFromTemp<Doc>(P, tmp));
        Assert.Equal(1, JsonFileStore.Load<Doc>(P, TimeProvider.System).Value);
    }

    [Fact]
    public void TempWithAFutureTimestampIsIgnored()
    {
        JsonFileStore.Save(P, new Doc { Value = 1 });
        var tmp = P + ".99999999.tmp";
        File.WriteAllText(tmp, "{ \"Value\": 2 }");
        File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddDays(3));
        Assert.Null(JsonFileStore.FindNewerTemp<Doc>(P));
    }
}
