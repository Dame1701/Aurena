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

        cts.CancelAfter(TimeSpan.FromMilliseconds(50));

        // The read must observe the cancel and unwind with OperationCanceledException — well inside the
        // stream's 10s stall window — rather than spin on to the stall throw on an orphaned pool thread.
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(2)));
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
        public (byte[] Data, bool HasEnded) FillBuffer() => ([], false);
        public void Dispose() { }
    }
}