// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;

namespace AudioTransformation.Plugin.Tests;

// The one rule worth guarding here is that progress restarts the patience. Get it wrong the other way —
// restart on every poll rather than on every piece of progress — and the guard reads as present while never
// firing, which is the wedged-pipeline hang back again with a class named after preventing it.
public sealed class PipelineStallGuardTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly AdvanceableClock _clock = new(new DateTimeOffset(2026, 9, 29, 8, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_pipeline_that_has_gone_quiet_for_the_whole_patience_has_stalled()
    {
        var guard = new PipelineStallGuard(Patience, _clock);

        _clock.Advance(Patience);

        Assert.True(guard.HasStalled);
    }

    [Fact]
    public void A_pipeline_still_short_of_the_patience_has_not_stalled()
    {
        var guard = new PipelineStallGuard(Patience, _clock);

        _clock.Advance(Patience - TimeSpan.FromSeconds(1));

        Assert.False(guard.HasStalled);
    }

    // A long encode is quiet between one buffer and the next, over and over, and must never be given up on.
    [Fact]
    public void Progress_restarts_the_patience()
    {
        var guard = new PipelineStallGuard(Patience, _clock);

        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(Patience - TimeSpan.FromSeconds(1));
            guard.Progressed();
        }

        Assert.False(guard.HasStalled);

        // ...and once the progress stops, it still stalls.
        _clock.Advance(Patience);

        Assert.True(guard.HasStalled);
    }
}

/// <summary>A <see cref="TimeProvider" /> whose clock the test moves by hand.</summary>
internal sealed class AdvanceableClock(DateTimeOffset utcNow) : TimeProvider
{
    private DateTimeOffset _utcNow = utcNow;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan by) => _utcNow += by;
}
