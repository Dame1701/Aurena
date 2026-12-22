// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Subsonic.Plugin;

// A write-only stream that forwards every write to a primary and a secondary sink. The transcoder writes the
// encoded stream once; the primary is the HTTP response (the client) and the secondary is the cache temp
// file. The client is authoritative: a primary write that throws (the client disconnected) propagates, which
// aborts the transcode. The secondary is best-effort — a disk error there sets <see cref="SecondaryFaulted" />
// and stops writing to it rather than disrupting the client, and the caller then declines to cache the
// (now-incomplete) file.
internal sealed class TeeStream(Stream primary, Stream secondary) : Stream
{
    // True once a secondary write has failed: the cache temp is incomplete and must not be committed.
    public bool SecondaryFaulted { get; private set; }

    public override bool CanWrite => true;
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await primary.WriteAsync(buffer, cancellationToken);
        if (SecondaryFaulted)
        {
            return;
        }

        try
        {
            await secondary.WriteAsync(buffer, cancellationToken);
        }
        catch
        {
            SecondaryFaulted = true;
        }
    }

    // The only writer is the encoder, which pushes buffers with WriteAsync, and the endpoint flushes with
    // FlushAsync. Blocking on the async path here would sit a request thread on a client socket write, so the
    // sync surface is unsupported rather than sync-over-async: a future sync writer fails loudly instead of
    // silently stalling the transcode.
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        await primary.FlushAsync(cancellationToken);
        if (SecondaryFaulted)
        {
            return;
        }

        try
        {
            await secondary.FlushAsync(cancellationToken);
        }
        catch
        {
            SecondaryFaulted = true;
        }
    }

    public override void Flush() => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}