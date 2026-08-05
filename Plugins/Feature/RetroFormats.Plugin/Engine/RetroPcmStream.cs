// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;

namespace RetroFormats.Plugin.Engine;

// A read-only stream of raw interleaved 16-bit PCM synthesised on demand from a RetroPcmProvider. Each Read
// pulls the next chunk (the provider synthesises on its own background thread into a bounded pre-buffer, so a
// drained buffer just means "not yet"), capped at the tune's duration — the same target-bytes / has-ended /
// stall logic the offline renderer uses, but delivered progressively so the encoder can stream a tune as it
// plays rather than after it is rendered whole. SampleRate/ChannelCount are fixed at construction, so the
// caller can describe the PCM to the encoder before the first byte is produced.
internal sealed class RetroPcmStream : Stream
{
    // Matches the offline renderer: a provider that stays silent this long while still claiming not to have
    // ended has wedged, so fail rather than spin forever.
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);

    private readonly RetroPcmProvider _provider;
    private readonly long _targetBytes;

    private byte[] _pending = [];
    private int _pendingOffset;
    private long _emitted;
    private bool _started;
    private bool _ended;
    private DateTime _lastData = DateTime.UtcNow;

    public RetroPcmStream(RetroPcmProvider provider, TimeSpan duration)
    {
        _provider = provider;
        _targetBytes = PcmTiming.BytesForTime(duration, provider.SampleRate, provider.ChannelCount);
    }

    public int SampleRate => _provider.SampleRate;
    public int ChannelCount => _provider.ChannelCount;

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
    {
        if (!_started)
        {
            _provider.StartRendering();
            _started = true;
        }

        if (!EnsurePending())
        {
            return 0; // exhausted: the tune ended or its duration budget is spent.
        }

        var available = _pending.Length - _pendingOffset;
        var budget = (int)Math.Min(int.MaxValue, _targetBytes - _emitted);
        var take = Math.Min(Math.Min(count, available), budget);

        Array.Copy(_pending, _pendingOffset, buffer, offset, take);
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
    // exactly the tune's duration even when the provider overshoots on its final tick.
    private bool EnsurePending()
    {
        while (_pendingOffset >= _pending.Length)
        {
            if (_ended || _emitted >= _targetBytes)
            {
                return false;
            }

            var (data, hasEnded) = _provider.FillBuffer();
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
                throw new InvalidOperationException(
                    $"Retro PCM stream stalled with no audio for {StallTimeout.TotalSeconds:0}s.");
            }
            else
            {
                Thread.Sleep(5);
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
            _provider.StopRendering();
            _provider.Dispose();
        }

        base.Dispose(disposing);
    }

    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
