// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Streaming;

namespace RetroFormats.Plugin.Engine;

// A read-only stream of raw interleaved 16-bit PCM synthesised on demand from a RetroPcmProvider. Each Read
// pulls the next chunk (the provider synthesises on its own background thread into a bounded pre-buffer, so a
// drained buffer just means "not yet"), capped at the tune's duration — the same target-bytes / has-ended /
// stall logic the offline renderer uses, but delivered progressively so the encoder can stream a tune as it
// plays rather than after it is rendered whole. SampleRate/ChannelCount are fixed at construction, so the
// caller can describe the PCM to the encoder before the first byte is produced.
internal sealed class RetroPcmStream(IRetroPcmSource provider, TimeSpan duration) : Stream
{
    // Matches the offline renderer: a provider that stays silent this long while still claiming not to have
    // ended has wedged, so fail rather than spin forever.
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);

    private readonly long _targetBytes = PcmTiming.BytesForTime(duration, provider.SampleRate, provider.ChannelCount);

    private byte[] _pending = [];
    private int _pendingOffset;
    private long _emitted;
    private bool _started;
    private bool _ended;
    private DateTime _lastData = DateTime.UtcNow;

    public int SampleRate => provider.SampleRate;
    public int ChannelCount => provider.ChannelCount;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => _emitted;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
        => ReadCore(buffer.AsSpan(offset, count), CancellationToken.None);

    // The stream synthesises on demand, so a read blocks until the next chunk is ready. The base
    // Stream.ReadAsync would run this synchronous Read on an APM pool work item that ignores the token — a
    // read that then stalled ran on to its 10s throw on a thread nobody awaited, and the unobserved throw
    // fail-fasted the app. Overriding it puts the blocking work on an awaited task with the token threaded
    // through, so a teardown cancel unwinds the read promptly and its faults are observed by the awaiter.
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<int>(cancellationToken);
        }

        return new ValueTask<int>(Task.Run(() => ReadCore(buffer.Span, cancellationToken), cancellationToken));
    }

    private int ReadCore(Span<byte> buffer, CancellationToken cancellationToken)
    {
        if (!_started)
        {
            provider.StartRendering();
            _started = true;
        }

        if (!EnsurePending(cancellationToken))
        {
            return 0; // exhausted: the tune ended or its duration budget is spent.
        }

        var available = _pending.Length - _pendingOffset;
        var budget = (int)Math.Min(int.MaxValue, _targetBytes - _emitted);
        var take = Math.Min(Math.Min(buffer.Length, available), budget);

        _pending.AsSpan(_pendingOffset, take).CopyTo(buffer);
        _pendingOffset += take;
        _emitted += take;
        if (_pendingOffset >= _pending.Length)
        {
            _pending = [];
            _pendingOffset = 0;
        }

        return take;
    }

    // Fills _pending with the next synthesised chunk, or reports that there is nothing more to read. The last
    // chunk is never trimmed here — Read caps every copy to the remaining byte budget, so the stream stops at
    // exactly the tune's duration even when the provider overshoots on its final tick. The token unwinds a
    // wait-for-audio the moment the read is cancelled, rather than spinning on to the stall throw.
    private bool EnsurePending(CancellationToken cancellationToken)
    {
        while (_pendingOffset >= _pending.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_ended || _emitted >= _targetBytes)
            {
                return false;
            }

            var (data, hasEnded) = provider.FillBuffer();
            if (data.Length > 0)
            {
                _pending = data;
                _pendingOffset = 0;
                _lastData = DateTime.UtcNow;
            }
            else if (hasEnded)
            {
                // A tune that genuinely ends before its stated length (a module playing through once) is not
                // an error — the stream is simply as long as the music.
                _ended = true;
                return false;
            }
            else if (DateTime.UtcNow - _lastData > StallTimeout)
            {
                // Expected, per-track: the synthesiser wedged. A typed stall lets the consumer skip this one
                // track (record it Failed) with a concise warning, rather than treating it as a program fault.
                throw new PcmStreamStalledException(
                    $"Retro PCM stream stalled with no audio for {StallTimeout.TotalSeconds:0}s.");
            }
            else if (cancellationToken.WaitHandle.WaitOne(5))
            {
                // Woken by cancellation rather than the back-off elapsing — unwind now.
                cancellationToken.ThrowIfCancellationRequested();
            }

            // A chunk that arrives already flagged as the last one is emitted, then the stream ends.
            if (hasEnded)
            {
                _ended = data.Length == 0;
            }
        }

        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            provider.StopRendering();
            provider.Dispose();
        }

        base.Dispose(disposing);
    }

    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
