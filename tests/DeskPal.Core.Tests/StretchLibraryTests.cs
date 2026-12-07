using System.Globalization;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class StretchLibraryTests : IDisposable
{
    private sealed class LastStretchState
    {
        public string? LastId { get; set; }
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-stretches-" + Guid.NewGuid().ToString("N"));

    public StretchLibraryTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void All_ContainsEightUniqueStretchesWithValidMetadata()
    {
        var all = StretchLibrary.All;

        Assert.Equal(8, all.Count);
        Assert.Equal(all.Count, all.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(all, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Id));
            Assert.False(string.IsNullOrWhiteSpace(s.Name));
            Assert.False(string.IsNullOrWhiteSpace(s.BodyArea));
            Assert.False(string.IsNullOrWhiteSpace(s.Instruction));
            Assert.False(string.IsNullOrWhiteSpace(s.AssetName));
            Assert.True(s.DurationSeconds > 0);
        });
    }

    [Fact]
    public void All_ContainsExpectedCanonicalIdsAndAssets()
    {
        var all = StretchLibrary.All;
        var ids = all.Select(s => s.Id).ToArray();

        Assert.Equal(
            ["overhead-reach", "side-bend", "shoulder-shrug", "neck-roll", "seated-twist", "wrist-stretch", "hip-flexor", "calf-raises"],
            ids);

        Assert.Equal("bloop-stretch-overhead-reach", all[0].AssetName);
        Assert.Equal("bloop-stretch-side-bend", all[1].AssetName);
        Assert.Equal("bloop-stretch-shoulder-shrug", all[2].AssetName);
        Assert.All(all.Skip(3), s => Assert.Equal("bloop-idle", s.AssetName));
    }

    [Fact]
    public void All_CachesInstanceWhenUiCultureIsUnchanged()
    {
        var first = StretchLibrary.All;
        var second = StretchLibrary.All;

        Assert.Same(first, second);
    }

    [Fact]
    public void All_RebuildsWhenUiCultureChanges()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var english = StretchLibrary.All;

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            var german = StretchLibrary.All;

            Assert.NotSame(english, german);
            Assert.Equal(english.Count, german.Count);
            Assert.Equal(english.Select(s => s.Id), german.Select(s => s.Id));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
            _ = StretchLibrary.All;
        }
    }

    [Fact]
    public void NewLibrary_WithNullLastId_StartsAtFirstStretchAndUpdatesLastId()
    {
        var lib = new StretchLibrary();
        Assert.Null(lib.LastId);

        var first = lib.Next();

        Assert.Equal(StretchLibrary.All[0].Id, first.Id);
        Assert.Equal(first.Id, lib.LastId);
    }

    [Theory]
    [InlineData("unknown-stretch")]
    [InlineData("")]
    [InlineData("OVERHEAD-REACH")]
    public void NewLibrary_WithUnknownOrWrongCaseLastId_FallsBackToFirstStretch(string initialLastId)
    {
        var lib = new StretchLibrary(initialLastId);
        Assert.Equal(initialLastId, lib.LastId);

        var next = lib.Next();

        Assert.Equal(StretchLibrary.All[0].Id, next.Id);
        Assert.Equal(next.Id, lib.LastId);
    }

    [Fact]
    public void Next_NeverRepeatsSameBodyAreaConsecutively_AcrossMultipleCycles()
    {
        var lib = new StretchLibrary();
        StretchInfo? previous = null;

        for (var i = 0; i < StretchLibrary.All.Count * 3; i++)
        {
            var current = lib.Next();
            if (previous is not null)
            {
                Assert.NotEqual(previous.BodyArea, current.BodyArea);
                Assert.NotEqual(previous.Id, current.Id);
            }
            Assert.Equal(current.Id, lib.LastId);
            previous = current;
        }
    }

    [Fact]
    public void Next_FromLastStretchInList_WrapsAroundToBeginning()
    {
        var last = StretchLibrary.All[^1];
        var lib = new StretchLibrary(last.Id);

        var next = lib.Next();

        Assert.NotEqual(last.Id, next.Id);
        Assert.NotEqual(last.BodyArea, next.BodyArea);
        Assert.Equal(StretchLibrary.All[0].Id, next.Id);
    }

    [Fact]
    public void Next_FromEveryKnownStretch_AdvancesToDifferentStretchAndBodyArea()
    {
        foreach (var start in StretchLibrary.All)
        {
            var lib = new StretchLibrary(start.Id);
            var next = lib.Next();

            Assert.NotEqual(start.Id, next.Id);
            Assert.NotEqual(start.BodyArea, next.BodyArea);
            Assert.Equal(next.Id, lib.LastId);
        }
    }

    [Fact]
    public void LastId_PersistedThroughJsonFileStore_ResumesWithoutRepeatingBodyArea()
    {
        var path = Path.Combine(_dir, "stretch-state.json");
        var lib1 = new StretchLibrary();
        var first = lib1.Next();
        var second = lib1.Next();

        JsonFileStore.Save(path, new LastStretchState { LastId = lib1.LastId });
        var loaded = JsonFileStore.Load<LastStretchState>(path, TimeProvider.System);

        var lib2 = new StretchLibrary(loaded.LastId);
        var third = lib2.Next();

        Assert.Equal(second.Id, loaded.LastId);
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(second.Id, third.Id);
        Assert.NotEqual(second.BodyArea, third.BodyArea);
    }
}
