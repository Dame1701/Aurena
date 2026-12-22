// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using RetroFormats.Plugin.Engine;

namespace RetroFormats.Plugin.Tests;

// RetroPcmStream renders a tune to PCM on demand by pulling an IRetroPcmSource. A synthesiser that stalls
// (yields no audio while claiming not to have ended) must not wedge the pull uninterruptibly: a teardown
// cancel has to unwind it promptly. The loudness pass pushes this stream into an appsrc on a pool thread;
// when that read could not be cancelled it ran on to the 10s stall throw on a thread nobody awaited, and the
// unobserved throw fail-fasted the whole app (see the 2026-08-06 crash).
public sealed class RetroPcmStreamTests
{
    [Fact]
    public async Task ReadAsync_unwinds_promptly_when_cancelled_while_the_synthesiser_yields_no_audio()
    {
        using var source = new StalledPcmSource();
        await using var stream = new RetroPcmStream(source, TimeSpan.FromMinutes(5));
        using var cts = new CancellationTokenSource();

        var buffer = new byte[4096];
        var read = stream.ReadAsync(buffer, cts.Token).AsTask();

        // Cancel once the read is genuinely waiting on the silent synthesiser, and from here rather than from a
        // CancelAfter timer: a timer callback needs a pool thread, so on a loaded runner it fired late and the
        // wall-clock wait below lost to the read it was meant to time.
        Assert.True(source.Polled.Wait(TimeSpan.FromSeconds(30)), "the read never reached the synthesiser");
        cts.Cancel();

        // The read must observe the cancel and unwind with OperationCanceledException — inside the stream's
        // 10s stall window, so a read that ignored the token would still be spinning here — rather than spin
        // on to the stall throw on an orphaned pool thread.
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(8)));
        Assert.Same(read, finished);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
    }

    // A source that has started but never produces a chunk and never reports end — the stalled synthesiser.
    private sealed class StalledPcmSource : IRetroPcmSource
    {
        public int SampleRate => 44100;

        public PcmFormat Format => PcmFormat.StereoFloat(SampleRate);
        public int ChannelCount => 2;
        public void StartRendering() { }
        public void StopRendering() { }
        public ManualResetEventSlim Polled { get; } = new();

        public (byte[] Data, bool HasEnded) FillBuffer()
        {
            Polled.Set();
            return ([], false);
        }

        public void Dispose() => Polled.Dispose();
    }
}