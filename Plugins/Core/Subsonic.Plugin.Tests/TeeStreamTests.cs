// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Subsonic.Plugin.Tests;

// TeeStream forwards the transcoded stream to the client (primary) and the cache temp (secondary) at once.
// These pin the two properties the stream endpoint depends on: both sinks receive every byte, and a failing
// secondary (a disk error) never disrupts the client — it just flags itself so the caller declines to cache
// the now-incomplete file.
public sealed class TeeStreamTests
{
    [Fact]
    public async Task ForwardsEveryWriteToBothSinks()
    {
        using var primary = new MemoryStream();
        using var secondary = new MemoryStream();
        var tee = new TeeStream(primary, secondary);

        await tee.WriteAsync(new byte[]
        {
            1,
            2,
            3
        });
        await tee.WriteAsync(new byte[]
        {
            4,
            5
        });

        Assert.Equal([1, 2, 3, 4, 5], primary.ToArray());
        Assert.Equal([1, 2, 3, 4, 5], secondary.ToArray());
        Assert.False(tee.SecondaryFaulted);
    }

    [Fact]
    public async Task ASecondaryFailure_FlagsFaulted_AndTheClientStreamContinues()
    {
        using var primary = new MemoryStream();
        var tee = new TeeStream(primary, new ThrowingStream());

        await tee.WriteAsync(new byte[]
        {
            1,
            2,
            3
        });
        Assert.True(tee.SecondaryFaulted);

        // Once the secondary is faulted it's skipped; the client still receives the rest of the stream.
        await tee.WriteAsync(new byte[]
        {
            4,
            5
        });
        Assert.Equal([1, 2, 3, 4, 5], primary.ToArray());
    }

    // The transcode path is async end to end: the encoder pushes buffers with WriteAsync and the endpoint
    // flushes with FlushAsync. The sync surface stays unsupported so nobody reintroduces a blocking
    // sync-over-async write that would sit a request thread on the client socket.
    [Fact]
    public void TheSyncWriteSurface_IsUnsupported()
    {
        using var primary = new MemoryStream();
        using var secondary = new MemoryStream();
        var tee = new TeeStream(primary, secondary);

        Assert.Throws<NotSupportedException>(() => tee.Write([1, 2, 3], 0, 3));
        Assert.Throws<NotSupportedException>(() => tee.Flush());
    }

    // A write-only sink that always fails — stands in for the cache temp hitting a disk error mid-stream.
    private sealed class ThrowingStream : Stream
    {
        public override bool CanWrite => true;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => throw new IOException("disk full");

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("disk full");
        public override void Flush() => throw new IOException("disk full");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}