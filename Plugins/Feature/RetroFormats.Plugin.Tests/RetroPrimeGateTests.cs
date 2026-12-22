// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroFormats.Plugin.Engine;

namespace RetroFormats.Plugin.Tests;

// The retro engine hand-feeds the shared sink from a background render thread that starts empty. The sink
// clock begins pulling the instant playback starts, so Load waits until the thread has built a lead before
// reporting ready — otherwise a render thread not yet scheduled (CPU contended during a busy track load)
// hands the bridge an empty buffer, heard as a stuttery/near-silent opening fraction of a second. These pin
// the threshold decision that gate uses; the wait's timing loop itself is scheduler-dependent and validated
// by running the app.
public sealed class RetroPrimeGateTests
{
    private static readonly TimeSpan Target = TimeSpan.FromMilliseconds(200);

    [Theory]
    [InlineData(0, false)] // empty buffer — not primed, keep waiting
    [InlineData(199, false)] // just short of the target — not primed
    [InlineData(200, true)] // exactly the target — primed (inclusive boundary)
    [InlineData(400, true)] // well past the target — primed
    public void PrimedOnceBufferedAudioReachesTheTarget(int bufferedMs, bool expected)
    {
        Assert.Equal(expected, RetroPcmProvider.IsPrimed(TimeSpan.FromMilliseconds(bufferedMs), ended: false, Target));
    }

    [Fact]
    public void AnEndedStreamIsPrimedEvenWithAnEmptyBuffer()
    {
        // A tune that ends before it fills the target (ultra-short or silent) must not stall the load waiting
        // for audio that will never come — end-of-stream primes regardless of how little was buffered.
        Assert.True(RetroPcmProvider.IsPrimed(TimeSpan.Zero, ended: true, Target));
    }
}
