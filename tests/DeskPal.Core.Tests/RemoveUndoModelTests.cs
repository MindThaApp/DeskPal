using System.Security.Cryptography;
using System.Text;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Remove with Undo: nothing is deleted before the commit point; Undo gives the item back byte for byte; closing while a removal
// is pending leaves the item in the settings file.
public sealed class RemoveUndoModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskpal-undo-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    public RemoveUndoModelTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => T0;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    // The same wiring SettingsHub uses for the apps allowed to control Desk Pal, on a real settings file in a temp folder.
    private sealed class Rig
    {
        public SettingsFile File;
        public DeskPalSettings Settings;
        public RemoveUndoModel<string> Model;
        public int DeleteCalls;
        public bool SaveWorks = true;
        public Rig(string path, params string[] apps)
        {
            File = new SettingsFile(path, new FixedTime());
            Settings = new DeskPalSettings();
            Settings.ApprovedControlApps.AddRange(apps);
            Settings.StretchMinutes = 55;
            File.Save(Settings);
            Model = new RemoveUndoModel<string>(
                keyOf: app => app,
                find: app => Settings.ApprovedControlApps.FirstOrDefault(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase)),
                delete: items =>
                {
                    DeleteCalls++;
                    var before = Settings.ApprovedControlApps.ToList();
                    foreach (var item in items) Settings.ApprovedControlApps.RemoveAll(a => string.Equals(a, item, StringComparison.OrdinalIgnoreCase));
                    if (SaveWorks && File.Save(Settings) == SettingsSaveResult.Saved) return true;
                    Settings.ApprovedControlApps.Clear();
                    Settings.ApprovedControlApps.AddRange(before);
                    return false;
                });
        }
        public IReadOnlyList<string> Allowed => Settings.ApprovedControlApps.Where(a => !Model.IsPending(a)).ToList();
    }

    private byte[] Disk => System.IO.File.ReadAllBytes(SettingsPath);

    [Fact]
    public void Remove_TakesTheItemOutOfUse_ButTouchesNeitherTheStoreNorTheFile()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App");
        var before = Disk;
        var removal = rig.Model.Remove("A.App", T0);
        Assert.NotNull(removal);
        Assert.True(rig.Model.IsPending("A.App"));
        Assert.Equal(["B.App"], rig.Allowed);
        Assert.Equal(["A.App", "B.App"], rig.Settings.ApprovedControlApps);
        Assert.Equal(before, Disk);
        Assert.Equal(0, rig.DeleteCalls);
        Assert.Equal(T0 + RemoveUndoModel<string>.DefaultWindow, removal!.ExpiresAt);
    }

    [Fact]
    public void Undo_GivesBackTheVerifiedCopy_AndTheFileIsByteIdentical()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App");
        var before = Disk;
        var removal = rig.Model.Remove("A.App", T0)!;
        var copy = rig.Model.VerifiedCopy(removal.Id);
        Assert.NotNull(copy);
        Assert.Equal(Encoding.UTF8.GetBytes("\"A.App\""), copy);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(copy!)), removal.CopyHash);
        Assert.Equal(RemoveUndoOutcome.Restored, rig.Model.Undo());
        Assert.False(rig.Model.IsPending("A.App"));
        Assert.Equal(["A.App", "B.App"], rig.Allowed);
        Assert.Equal(before, Disk);
        Assert.Equal(0, rig.DeleteCalls);
        // Nothing waits any more: a later tick commits nothing.
        Assert.Empty(rig.Model.Tick(T0 + TimeSpan.FromMinutes(5)));
        Assert.Equal(before, Disk);
    }

    [Fact]
    public void TheCommitPath_DeletesExactlyTheOneEntry_AfterTheToastExpires()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App");
        rig.Model.Remove("A.App", T0);
        Assert.Empty(rig.Model.Tick(T0 + TimeSpan.FromSeconds(7.9)));
        Assert.Equal(0, rig.DeleteCalls);
        var results = rig.Model.Tick(T0 + RemoveUndoModel<string>.DefaultWindow);
        var only = Assert.Single(results);
        Assert.Equal(RemoveUndoOutcome.Committed, only.Outcome);
        Assert.Equal(1, rig.DeleteCalls);
        Assert.Equal(["B.App"], rig.Settings.ApprovedControlApps);
        var onDisk = new SettingsFile(SettingsPath, new FixedTime()).Load();
        Assert.Equal(["B.App"], onDisk.ApprovedControlApps);
        Assert.Equal(55, onDisk.StretchMinutes);
        // Every other setting in the file is exactly as it was.
        Assert.Equal(SettingsTransfer.Export(rig.Settings), SettingsTransfer.Export(onDisk));
    }

    [Fact]
    public void AfterTheCommit_UndoHasNothingToGiveBack()
    {
        var rig = new Rig(SettingsPath, "A.App");
        rig.Model.Remove("A.App", T0);
        rig.Model.Tick(T0 + TimeSpan.FromMinutes(1));
        Assert.Equal(RemoveUndoOutcome.None, rig.Model.Undo());
        Assert.Empty(rig.Settings.ApprovedControlApps);
    }

    [Fact]
    public void ClosingWhilePending_LeavesTheItemRestored_NothingIsLost()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App");
        var before = Disk;
        rig.Model.Remove("A.App", T0);
        rig.Model.Remove("B.App", T0 + TimeSpan.FromSeconds(1));
        // Desk Pal exits (or crashes) now: Abandon is the exit path; a crash runs nothing at all.
        Assert.Equal(2, rig.Model.Abandon());
        Assert.Empty(rig.Model.Pending);
        Assert.Equal(before, Disk);
        Assert.Equal(0, rig.DeleteCalls);
        var nextRun = new SettingsFile(SettingsPath, new FixedTime()).Load();
        Assert.Equal(["A.App", "B.App"], nextRun.ApprovedControlApps);
    }

    [Fact]
    public void ACrashWhilePending_NeedsNoCode_TheFileNeverChanged()
    {
        var rig = new Rig(SettingsPath, "A.App");
        var before = Disk;
        rig.Model.Remove("A.App", T0);
        // No Abandon, no Flush: the process just ends. The next run loads the same bytes.
        Assert.Equal(before, Disk);
        Assert.Equal(["A.App"], new SettingsFile(SettingsPath, new FixedTime()).Load().ApprovedControlApps);
    }

    [Fact]
    public void TwoRemovals_ShowOneToast_UndoTakesTheNewest_AndLeavingCommitsTheRest()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App", "C.App");
        rig.Model.Remove("A.App", T0);
        rig.Model.Remove("B.App", T0 + TimeSpan.FromSeconds(2));
        Assert.Equal("B.App", rig.Model.Latest!.Key);
        Assert.Equal("Remove_Toast_Many", RemoveToastState.Evaluate(rig.Model.Pending.Count).StatusKey);
        Assert.Equal(["C.App"], rig.Allowed);
        Assert.Equal(RemoveUndoOutcome.Restored, rig.Model.Undo());
        Assert.Equal("A.App", rig.Model.Latest!.Key);
        Assert.Equal(["B.App", "C.App"], rig.Allowed);
        Assert.Equal("Remove_Toast_One", RemoveToastState.Evaluate(rig.Model.Pending.Count).StatusKey);
        var flushed = rig.Model.Flush();
        Assert.Equal(RemoveUndoOutcome.Committed, Assert.Single(flushed).Outcome);
        Assert.Equal(["B.App", "C.App"], new SettingsFile(SettingsPath, new FixedTime()).Load().ApprovedControlApps);
    }

    [Fact]
    public void TwoExpiredRemovals_AreDeletedInOneSave()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App", "C.App");
        rig.Model.Remove("A.App", T0);
        rig.Model.Remove("B.App", T0);
        var results = rig.Model.Tick(T0 + TimeSpan.FromSeconds(9));
        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.Equal(RemoveUndoOutcome.Committed, r.Outcome));
        Assert.Equal(1, rig.DeleteCalls);
        Assert.Equal(["C.App"], rig.Settings.ApprovedControlApps);
    }

    [Fact]
    public void UndoById_TakesBackThatRemoval_AndUndoKeyTakesBackByName()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App");
        var a = rig.Model.Remove("A.App", T0)!;
        rig.Model.Remove("B.App", T0);
        Assert.Equal(RemoveUndoOutcome.Restored, rig.Model.Undo(a.Id));
        Assert.True(rig.Model.IsPending("B.App"));
        Assert.Equal(RemoveUndoOutcome.Restored, rig.Model.UndoKey("b.app"));
        Assert.Empty(rig.Model.Pending);
        Assert.Equal(RemoveUndoOutcome.None, rig.Model.UndoKey("B.App"));
        Assert.Equal(RemoveUndoOutcome.None, rig.Model.Undo(12345));
    }

    [Fact]
    public void RemovingAnUnknownItem_OrTheSameItemTwice_DoesNothing()
    {
        var rig = new Rig(SettingsPath, "A.App");
        Assert.Null(rig.Model.Remove("Nope.App", T0));
        Assert.NotNull(rig.Model.Remove("A.App", T0));
        Assert.Null(rig.Model.Remove("a.app", T0));
        Assert.Single(rig.Model.Pending);
    }

    [Fact]
    public void WhenTheSaveFails_NothingIsDeleted_AndTheItemStaysAllowed()
    {
        var rig = new Rig(SettingsPath, "A.App", "B.App") { SaveWorks = false };
        var before = Disk;
        rig.Model.Remove("A.App", T0);
        var only = Assert.Single(rig.Model.Tick(T0 + TimeSpan.FromMinutes(1)));
        Assert.Equal(RemoveUndoOutcome.KeptNotSaved, only.Outcome);
        Assert.Equal(["A.App", "B.App"], rig.Settings.ApprovedControlApps);
        Assert.Equal(before, Disk);
        Assert.Empty(rig.Model.Pending);
        Assert.Equal(["A.App", "B.App"], rig.Allowed);
    }

    [Fact]
    public void WhenTheDeleteThrows_NothingIsLost()
    {
        var store = new List<string> { "A.App" };
        var model = new RemoveUndoModel<string>(a => a, a => store.FirstOrDefault(x => x == a), _ => throw new IOException("disk"));
        model.Remove("A.App", T0);
        Assert.Equal(RemoveUndoOutcome.KeptNotSaved, Assert.Single(model.Flush()).Outcome);
        Assert.Equal(["A.App"], store);
    }

    private sealed class Entry(string name, int level) { public string Name { get; set; } = name; public int Level { get; set; } = level; }

    [Fact]
    public void AnItemThatChangedAfterTheRemoval_IsNotDeleted()
    {
        var store = new List<Entry> { new("X", 1) };
        var deleted = 0;
        var model = new RemoveUndoModel<Entry>(e => e.Name, n => store.FirstOrDefault(e => e.Name == n), items => { deleted++; foreach (var i in items) store.Remove(i); return true; });
        model.Remove(store[0], T0);
        store[0].Level = 2;
        Assert.Equal(RemoveUndoOutcome.KeptChanged, Assert.Single(model.Tick(T0 + TimeSpan.FromMinutes(1))).Outcome);
        Assert.Equal(0, deleted);
        Assert.Single(store);
    }

    [Fact]
    public void AnItemAlreadyGoneFromTheStore_CommitsWithoutADelete()
    {
        var store = new List<string> { "A.App" };
        var deleted = 0;
        var model = new RemoveUndoModel<string>(a => a, a => store.FirstOrDefault(x => x == a), _ => { deleted++; return true; });
        model.Remove("A.App", T0);
        store.Clear();
        Assert.Equal(RemoveUndoOutcome.Committed, Assert.Single(model.Flush()).Outcome);
        Assert.Equal(0, deleted);
    }

    [Fact]
    public void Changed_IsRaised_ForEveryStep()
    {
        var rig = new Rig(SettingsPath, "A.App");
        var raised = 0;
        rig.Model.Changed += () => raised++;
        rig.Model.Remove("A.App", T0);
        rig.Model.Undo();
        rig.Model.Remove("A.App", T0);
        rig.Model.Flush();
        Assert.Equal(4, raised);
    }

    [Fact]
    public void ConcurrentRemovalsAndTicks_NeverLoseOrDuplicateAnItem()
    {
        var apps = Enumerable.Range(0, 40).Select(i => "App" + i).ToArray();
        var rig = new Rig(SettingsPath, apps);
        Parallel.ForEach(apps.Take(30), a => rig.Model.Remove(a, T0));
        Parallel.For(0, 4, _ => rig.Model.Tick(T0 + TimeSpan.FromMinutes(1)));
        Assert.Empty(rig.Model.Pending);
        Assert.Equal(apps.Skip(30), rig.Settings.ApprovedControlApps);
    }

    [Fact]
    public void ToastState_HasOneLinePerCount_AndNoActionWhenNothingWaits()
    {
        Assert.False(RemoveToastState.Evaluate(0).UndoVisible);
        Assert.Equal(RemoveToastKind.None, RemoveToastState.Evaluate(0).Kind);
        Assert.Equal(("Remove_Toast_One", true), (RemoveToastState.Evaluate(1).StatusKey, RemoveToastState.Evaluate(1).UndoVisible));
        Assert.Equal(("Remove_Toast_Many", 3), (RemoveToastState.Evaluate(3).StatusKey, RemoveToastState.Evaluate(3).Count));
    }

    // ---- the wiring in the app (source text, so these fail on the batch 4 tree that removed at once) ----

    [Fact]
    public void TheRemoveButton_GoesThroughTheModel_AndNeverDeletesDirectly()
    {
        var page = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("_hub.Removals.Remove(", page, StringComparison.Ordinal);
        Assert.DoesNotContain("ApprovedControlApps.RemoveAll", page, StringComparison.Ordinal);
        var hub = TestRepo.ReadApp("SettingsHub.cs");
        Assert.Contains("new RemoveUndoModel<string>", hub, StringComparison.Ordinal);
        Assert.Contains("ApprovedControlApps.RemoveAll", hub, StringComparison.Ordinal);
        // Control is refused from the moment of Remove, even though the entry is still in the file.
        Assert.Contains("_hub.IsAllowedApp(appId)", TestRepo.ReadApp("AutomationPortalLink.cs"), StringComparison.Ordinal);
        Assert.Contains("!Removals.IsPending(", hub, StringComparison.Ordinal);
    }

    [Fact]
    public void LeavingAndClosing_AreWired_FlushOnLeave_AbandonOnExit()
    {
        var page = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("_hub.Removals.Flush()", page, StringComparison.Ordinal);
        Assert.Contains("_hub.Removals.Abandon()", page, StringComparison.Ordinal);
        Assert.Contains("_settingsPage?.Exiting()", TestRepo.ReadApp("MainWindow.cs"), StringComparison.Ordinal);
        var xaml = TestRepo.ReadApp("SettingsPage.xaml");
        Assert.Contains("SettingsUndoButton", xaml, StringComparison.Ordinal);
        Assert.Contains("Key=\"Z\"", page.Replace("Windows.System.VirtualKey.Z", "Key=\"Z\""), StringComparison.Ordinal);
    }
}
