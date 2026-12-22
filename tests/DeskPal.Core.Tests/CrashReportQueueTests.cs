using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class CrashReportQueueTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "deskpal-crashq-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    private PendingCrashReports Pending(string sub = "pending") => new(Path.Combine(_root, sub));

    private sealed class FakeTransport(Func<string, string?> reply) : ICrashReportTransport
    {
        public List<string> Sent { get; } = [];
        public string? Send(string eventJson) { Sent.Add(eventJson); return reply(eventJson); }
    }

    // --- CrashReportGate ---

    [Theory]
    [InlineData(CrashReportingMode.Never, false, CrashGateDecision.Drop)]
    [InlineData(CrashReportingMode.Never, true, CrashGateDecision.Drop)]
    [InlineData(CrashReportingMode.Always, false, CrashGateDecision.Send)]
    [InlineData(CrashReportingMode.Always, true, CrashGateDecision.Send)]
    [InlineData(CrashReportingMode.Ask, false, CrashGateDecision.Queue)]
    [InlineData(CrashReportingMode.Ask, true, CrashGateDecision.Send)]
    public void GateDecisionTable(CrashReportingMode mode, bool consented, CrashGateDecision expected) =>
        Assert.Equal(expected, CrashReportGate.Decide(mode, consented));

    [Theory]
    [InlineData(CrashReportingMode.Always, true)]
    [InlineData(CrashReportingMode.Ask, true)]
    [InlineData(CrashReportingMode.Never, false)]
    public void ReporterStartsUnlessOff(CrashReportingMode mode, bool expected) =>
        Assert.Equal(expected, CrashReportGate.StartsReporter(mode));

    // --- CrashReportCache ---

    private string CacheFile(string folder)
    {
        var dir = Path.Combine(_root, "CrashReports", folder);
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "report.envelope");
        File.WriteAllText(file, "x");
        return file;
    }

    [Fact]
    public void ReportsOfAnOlderBuildAreRemovedAndNothingElseIs()
    {
        var old = CacheFile("Outbox");
        var others = new[] { CacheFile("pending"), CacheFile("Outbox-copy"), CacheFile("Outbox (2)"), CacheFile("OutboxOld") };
        var current = Path.Combine(CrashReportCache.Folder(_root), "report.envelope");
        Directory.CreateDirectory(CrashReportCache.Folder(_root));
        File.WriteAllText(current, "x");
        Assert.NotEqual(Path.GetDirectoryName(old), CrashReportCache.Folder(_root));

        CrashReportCache.RemoveOlder(_root);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(current));
        Assert.All(others, f => Assert.True(File.Exists(f)));

        CrashReportCache.RemoveAll(_root);

        Assert.False(File.Exists(current));
        Assert.All(others, f => Assert.True(File.Exists(f)));
    }

    [Fact]
    public void ALinkedCacheFolderIsNotFollowed()
    {
        var target = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(target);
        var file = Path.Combine(target, "mine.txt");
        File.WriteAllText(file, "x");
        Directory.CreateDirectory(Path.Combine(_root, "CrashReports"));
        try { Directory.CreateSymbolicLink(Path.Combine(_root, "CrashReports", "Outbox"), target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // no right to make links here

        CrashReportCache.RemoveAll(_root);

        Assert.True(File.Exists(file));
    }

    // --- PendingCrashReports ---

    [Fact]
    public void MissingFolderIsEmptyAndNotCreatedByReading()
    {
        var p = Pending();
        Assert.Equal(0, p.Count);
        Assert.Empty(p.Files());
        Assert.False(Directory.Exists(p.Folder));
    }

    [Fact]
    public void AddCreatesFolderAndWritesJsonFile()
    {
        var p = Pending();
        Assert.True(p.Add("{\"a\":1}"));
        var file = Assert.Single(p.Files());
        Assert.StartsWith("pending-", Path.GetFileName(file));
        Assert.EndsWith(".json", file);
        Assert.Equal("{\"a\":1}", File.ReadAllText(file));
    }

    [Fact]
    public void OversizedReportIsRefusedAndWritesNothing()
    {
        var p = Pending();
        Assert.False(p.Add(new string('x', PendingCrashReports.MaxBytes + 1)));
        Assert.Equal(0, p.Count);
    }

    [Fact]
    public void ReportExactlyAtLimitIsAccepted()
    {
        var p = Pending();
        Assert.True(p.Add(new string('x', PendingCrashReports.MaxBytes)));
        Assert.Equal(1, p.Count);
    }

    [Fact]
    public void OnlyNewestTenAreKept()
    {
        var p = Pending();
        for (int i = 0; i < PendingCrashReports.MaxKept + 5; i++) Assert.True(p.Add("{\"n\":" + i + "}"));
        Assert.Equal(PendingCrashReports.MaxKept, p.Count);
        var kept = p.Files().Select(File.ReadAllText).ToList();
        Assert.DoesNotContain("{\"n\":0}", kept);
        Assert.Contains("{\"n\":" + (PendingCrashReports.MaxKept + 4) + "}", kept);
    }

    [Fact]
    public void FilesAreOldestFirst()
    {
        var p = Pending();
        p.Add("first");
        p.Add("second");
        p.Add("third");
        Assert.Equal(["first", "second", "third"], p.Files().Select(File.ReadAllText).ToArray());
    }

    [Fact]
    public void OtherFilesInFolderAreIgnoredAndSurviveClear()
    {
        var p = Pending();
        p.Add("{}");
        var other = Path.Combine(p.Folder, "notes.txt");
        File.WriteAllText(other, "keep");
        Assert.Equal(1, p.Count);
        Assert.Equal(1, p.Clear());
        Assert.True(File.Exists(other));
        Assert.Equal(0, p.Count);
    }

    [Fact]
    public void ClearOnMissingFolderReturnsZero() => Assert.Equal(0, Pending().Clear());

    [Fact]
    public void AddFailsQuietlyWhenFolderPathIsAFile()
    {
        Directory.CreateDirectory(_root);
        var blocker = Path.Combine(_root, "blocked");
        File.WriteAllText(blocker, "x");
        var p = new PendingCrashReports(blocker);
        Assert.False(p.Add("{}"));
        Assert.Empty(p.Files());
    }

    // --- CrashReportOutbox ---

    [Fact]
    public void AdmitSendsWithoutQueueingWhenAlways()
    {
        var box = new CrashReportOutbox(Pending());
        var serialized = false;
        Assert.True(box.Admit(CrashReportingMode.Always, false, () => { serialized = true; return "{}"; }));
        Assert.False(serialized);
        Assert.Equal(0, box.Pending.Count);
    }

    [Fact]
    public void AdmitQueuesWhenAskedAndNotConsented()
    {
        var box = new CrashReportOutbox(Pending());
        Assert.False(box.Admit(CrashReportingMode.Ask, false, () => "{\"q\":1}"));
        Assert.Equal(1, box.Pending.Count);
    }

    [Fact]
    public void AdmitSendsWhenAskedAndConsented()
    {
        var box = new CrashReportOutbox(Pending());
        Assert.True(box.Admit(CrashReportingMode.Ask, true, () => "{}"));
        Assert.Equal(0, box.Pending.Count);
    }

    [Fact]
    public void AdmitDropsWhenNeverAndNeverSerializes()
    {
        var box = new CrashReportOutbox(Pending());
        var serialized = false;
        Assert.False(box.Admit(CrashReportingMode.Never, true, () => { serialized = true; return "{}"; }));
        Assert.False(serialized);
        Assert.Equal(0, box.Pending.Count);
    }

    [Fact]
    public void SendPendingSendsOldestFirstAndDeletesAcknowledged()
    {
        var box = new CrashReportOutbox(Pending());
        box.Pending.Add("A");
        box.Pending.Add("B");
        var t = new FakeTransport(json => "id-" + json);
        var ids = box.SendPending(CrashReportingMode.Always, t);
        Assert.Equal(["id-A", "id-B"], ids);
        Assert.Equal(["A", "B"], t.Sent);
        Assert.Equal(0, box.Pending.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SendPendingKeepsReportsTheTransportDidNotAcknowledge(string? reply)
    {
        var box = new CrashReportOutbox(Pending());
        box.Pending.Add("A");
        var ids = box.SendPending(CrashReportingMode.Always, new FakeTransport(_ => reply));
        Assert.Empty(ids);
        Assert.Equal(1, box.Pending.Count);
    }

    [Fact]
    public void SendPendingMixedResultsKeepsOnlyFailures()
    {
        var box = new CrashReportOutbox(Pending());
        box.Pending.Add("ok1");
        box.Pending.Add("bad");
        box.Pending.Add("ok2");
        var ids = box.SendPending(CrashReportingMode.Ask, new FakeTransport(j => j == "bad" ? null : "id"));
        Assert.Equal(2, ids.Count);
        Assert.Equal("bad", File.ReadAllText(Assert.Single(box.Pending.Files())));
    }

    [Fact]
    public void SendPendingDoesNothingWhenReportingIsOff()
    {
        var box = new CrashReportOutbox(Pending());
        box.Pending.Add("A");
        var t = new FakeTransport(_ => "id");
        Assert.Empty(box.SendPending(CrashReportingMode.Never, t));
        Assert.Empty(t.Sent);
        Assert.Equal(1, box.Pending.Count);
    }

    [Fact]
    public void DiscardPendingClearsAndCounts()
    {
        var box = new CrashReportOutbox(Pending());
        box.Pending.Add("A");
        box.Pending.Add("B");
        Assert.Equal(2, box.DiscardPending());
        Assert.Equal(0, box.DiscardPending());
    }

    // --- CrashReportRelease ---

    [Theory]
    [InlineData("1.0.0", null, "deskpal@1.0.0")]
    [InlineData("1.0.0", "", "deskpal@1.0.0")]
    [InlineData("1.0.0", "beta5", "deskpal@1.0.0-beta5")]
    [InlineData("  1.2.3  ", "BETA5", "deskpal@1.2.3-beta5")]
    [InlineData("1.0.0", "be ta/5!", "deskpal@1.0.0-beta5")]
    [InlineData("1.0.0", "!!!", "deskpal@1.0.0")]
    [InlineData("1.0.0", "rc.1-x", "deskpal@1.0.0-rc.1-x")]
    [InlineData("", "beta1", "deskpal@0.0.0-beta1")]
    [InlineData("   ", null, "deskpal@0.0.0")]
    public void ReleaseName(string version, string? beta, string expected) =>
        Assert.Equal(expected, CrashReportRelease.Release(version, beta));

    [Fact]
    public void ReleaseTagIsCappedAt32Characters()
    {
        var r = CrashReportRelease.Release("1.0.0", new string('a', 50));
        Assert.Equal("deskpal@1.0.0-" + new string('a', 32), r);
    }

    [Fact]
    public void EnvironmentIsDebugOrBetaNeverProduction()
    {
        Assert.Equal("debug", CrashReportRelease.Environment(true));
        Assert.Equal("beta", CrashReportRelease.Environment(false));
    }
}
