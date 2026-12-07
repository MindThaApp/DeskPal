using System.Text;
using DeskPal.Core.Integration;

namespace DeskPal.Core.Tests;

public sealed class PipeLinesEdgeTests : IDisposable
{
    private readonly string _tempDir;

    public PipeLinesEdgeTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "deskpal-pipelines-edge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void Utf8_encoding_has_no_bom_preamble()
    {
        Assert.Empty(PipeLines.Utf8.GetPreamble());
    }

    [Fact]
    public async Task ReadLineAsync_returns_empty_on_zero_byte_stream()
    {
        using var ms = new MemoryStream();
        var (status, line) = await PipeLines.ReadLineAsync(ms, 1024, TimeSpan.FromSeconds(2), CancellationToken.None);

        Assert.Equal(PipeLines.ReadStatus.Empty, status);
        Assert.Null(line);
    }

    [Theory]
    [InlineData("hello\n", "hello")]
    [InlineData("hello\r\n", "hello")]
    [InlineData("hello\r", "hello")]
    [InlineData("hello", "hello")]
    [InlineData("a\rb\n", "a\rb")]
    [InlineData("\n", "")]
    [InlineData("\r\n", "")]
    [InlineData("first\nsecond\n", "first")]
    public async Task ReadLineAsync_handles_line_endings_and_eof_variants(string payload, string expected)
    {
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(payload));
        var (status, line) = await PipeLines.ReadLineAsync(ms, 1024, TimeSpan.FromSeconds(2), CancellationToken.None);

        Assert.Equal(PipeLines.ReadStatus.Line, status);
        Assert.Equal(expected, line);
    }

    [Fact]
    public async Task ReadLineAsync_accepts_exact_max_bytes_and_rejects_one_byte_over()
    {
        var exact = new string('a', 16) + "\n";
        using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(exact)))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.Line, status);
            Assert.Equal(16, line!.Length);
        }

        var over = new string('a', 17) + "\n";
        using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(over)))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.TooLarge, status);
            Assert.Null(line);
        }
    }

    [Fact]
    public async Task ReadLineAsync_counts_trailing_cr_toward_max_bytes_before_stripping()
    {
        var fits = new string('b', 15) + "\r\n";
        using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(fits)))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.Line, status);
            Assert.Equal(new string('b', 15), line);
        }

        var exceedsWithCr = new string('b', 16) + "\r\n";
        using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(exceedsWithCr)))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.TooLarge, status);
            Assert.Null(line);
        }
    }

    [Fact]
    public async Task ReadLineAsync_reassembles_multibyte_utf8_across_one_byte_chunks()
    {
        const string expected = "{\"msg\":\"Café 日本語 🌿\"}";
        using var stream = new ChunkedReadStream(Encoding.UTF8.GetBytes(expected + "\r\n"), chunkSize: 1);

        var (status, line) = await PipeLines.ReadLineAsync(stream, 1024, TimeSpan.FromSeconds(2), CancellationToken.None);

        Assert.Equal(PipeLines.ReadStatus.Line, status);
        Assert.Equal(expected, line);
    }

    [Fact]
    public async Task ReadLineAsync_enforces_max_bytes_on_utf8_byte_length_not_char_length()
    {
        var emojiBytes = Encoding.UTF8.GetBytes("🌿\n"); // 4 UTF-8 bytes + \n

        using (var ms = new MemoryStream(emojiBytes))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 3, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.TooLarge, status);
            Assert.Null(line);
        }

        using (var ms = new MemoryStream(emojiBytes))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 4, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.Line, status);
            Assert.Equal("🌿", line);
        }
    }

    [Fact]
    public async Task ReadLineAsync_handles_line_larger_than_8kb_internal_buffer()
    {
        var large = new string('z', 20 * 1024);
        var bytes = Encoding.UTF8.GetBytes(large + "\n");

        using (var ms = new MemoryStream(bytes))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 24 * 1024, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.Line, status);
            Assert.Equal(large, line);
        }

        using (var ms = new MemoryStream(bytes))
        {
            var (status, line) = await PipeLines.ReadLineAsync(ms, 10 * 1024, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(PipeLines.ReadStatus.TooLarge, status);
            Assert.Null(line);
        }
    }

    [Fact]
    public async Task ReadLineAsync_returns_timed_out_when_stream_stalls()
    {
        using var stalled = new BlockingReadStream();

        var (status, line) = await PipeLines.ReadLineAsync(stalled, 1024, TimeSpan.FromMilliseconds(40), CancellationToken.None);

        Assert.Equal(PipeLines.ReadStatus.TimedOut, status);
        Assert.Null(line);
    }

    [Fact]
    public async Task ReadLineAsync_propagates_caller_cancellation_instead_of_timed_out()
    {
        using var stalled = new BlockingReadStream();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => PipeLines.ReadLineAsync(stalled, 1024, TimeSpan.FromSeconds(5), cts.Token));
    }

    [Fact]
    public async Task WriteLineAsync_writes_utf8_without_bom_appends_lf_and_flushes()
    {
        using var stream = new TrackingMemoryStream();
        await PipeLines.WriteLineAsync(stream, "{\"ok\":true,\"note\":\"café\"}", TimeSpan.FromSeconds(2), CancellationToken.None);

        Assert.True(stream.FlushCount >= 1);
        var written = stream.ToArray();
        Assert.NotEqual(0xEF, written[0]);
        Assert.Equal((byte)'\n', written[^1]);
        Assert.Equal("{\"ok\":true,\"note\":\"café\"}\n", Encoding.UTF8.GetString(written));
    }

    [Fact]
    public async Task WriteLineAsync_and_ReadLineAsync_round_trip_unicode_payload()
    {
        const string payload = "{\"event\":\"deskpal.focus.on\",\"label\":\"集中タイム ⏱️\"}";
        using var ms = new MemoryStream();
        await PipeLines.WriteLineAsync(ms, payload, TimeSpan.FromSeconds(2), CancellationToken.None);
        ms.Position = 0;

        var (status, line) = await PipeLines.ReadLineAsync(ms, 4096, TimeSpan.FromSeconds(2), CancellationToken.None);

        Assert.Equal(PipeLines.ReadStatus.Line, status);
        Assert.Equal(payload, line);
    }

    [Fact]
    public async Task WriteLineAsync_respects_pre_cancelled_token()
    {
        using var ms = new MemoryStream();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => PipeLines.WriteLineAsync(ms, "{}", TimeSpan.FromSeconds(2), cts.Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t  ")]
    public void PipeNames_with_root_returns_base_name_when_root_is_blank(string? root)
    {
        Assert.Equal("DeskPal-S-1-5-21-9", PipeNames.WithRoot("DeskPal-S-1-5-21-9", root));
    }

    [Fact]
    public void PipeNames_with_root_normalizes_trailing_slashes_case_and_dot_segments()
    {
        var sub = Path.Combine(_tempDir, "DebugRoot");
        Directory.CreateDirectory(sub);

        var canonical = PipeNames.DeskPal("S-1-5-21-1", sub);
        var trailingBackslash = PipeNames.DeskPal("S-1-5-21-1", sub + "\\");
        var trailingSlash = PipeNames.DeskPal("S-1-5-21-1", sub + "/");
        var upper = PipeNames.DeskPal("S-1-5-21-1", sub.ToUpperInvariant());
        var withDotDot = PipeNames.DeskPal("S-1-5-21-1", Path.Combine(sub, "child", ".."));

        Assert.Matches("^DeskPal-S-1-5-21-1-[0-9A-F]{8}$", canonical);
        Assert.Equal(canonical, trailingBackslash);
        Assert.Equal(canonical, trailingSlash);
        Assert.Equal(canonical, upper);
        Assert.Equal(canonical, withDotDot);
    }

    [Fact]
    public void PipeNames_with_root_distinguishes_different_directories()
    {
        var dirA = Path.Combine(_tempDir, "alpha");
        var dirB = Path.Combine(_tempDir, "beta");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);

        var nameA = PipeNames.DeskPal("S-1-5-21-1", dirA);
        var nameB = PipeNames.DeskPal("S-1-5-21-1", dirB);

        Assert.NotEqual(nameA, nameB);
    }

    [Fact]
    public void PipeNames_automation_portal_uses_sid_without_root_suffix()
    {
        Assert.Equal("AutomationPortal-S-1-5-21-42", PipeNames.AutomationPortal("S-1-5-21-42"));
    }

    private sealed class ChunkedReadStream(byte[] data, int chunkSize) : Stream
    {
        private int _offset;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _offset; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_offset >= data.Length) return ValueTask.FromResult(0);
            var take = Math.Min(chunkSize, Math.Min(buffer.Length, data.Length - _offset));
            data.AsSpan(_offset, take).CopyTo(buffer.Span);
            _offset += take;
            return ValueTask.FromResult(take);
        }
    }

    private sealed class BlockingReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }

    private sealed class TrackingMemoryStream : MemoryStream
    {
        public int FlushCount { get; private set; }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            FlushCount++;
            return base.FlushAsync(cancellationToken);
        }
    }
}
