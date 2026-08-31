// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The meter is advanced by the compositor's frame clock, whose interval is the display refresh rate and
// varies — 60 Hz, 120 Hz, and irregularly under load. Anything that decays by a fixed step *per call*
// therefore runs at the wrong speed on any panel it wasn't calibrated for, and — perversely — decays
// slowest exactly when the machine is struggling and dropping frames. Decay must be a function of elapsed
// time, so the same wall-clock span produces the same fall however many frames it is split across.
public sealed class VuMeterDecayRateTests
{
    private readonly SyncBus _bus = new();

    [Fact]
    public void BarDecay_OverTheSameElapsedTime_IsIndependentOfHowManyFramesItTook()
    {
        // 30 Hz vs 120 Hz over the same half second — the spread a real display and a loaded machine
        // produce. Both must land in the same place.
        var coarse = DecayAfter(TimeSpan.FromSeconds(0.5), frames: 15);
        var fine = DecayAfter(TimeSpan.FromSeconds(0.5), frames: 60);

        Assert.Equal(coarse, fine, 3);
    }

    [Fact]
    public void PeakFall_OverTheSameElapsedTime_IsIndependentOfHowManyFramesItTook()
    {
        var coarse = PeakAfter(TimeSpan.FromSeconds(1), frames: 30);
        var fine = PeakAfter(TimeSpan.FromSeconds(1), frames: 120);

        Assert.Equal(coarse, fine, 3);
    }

    [Fact]
    public void AStalledFrame_IsClampedRatherThanSnappingTheMeterForward()
    {
        // A frame gap of seconds means the window was occluded or the machine wedged — not that seconds of
        // animation are owed. Advancing the full gap would snap the bars to silence in one visible jump, so
        // the delta is clamped and the meter eases down from where it was instead.
        var stalled = DecayAfter(TimeSpan.FromSeconds(5), frames: 1);
        var smooth = DecayAfter(TimeSpan.FromSeconds(5), frames: 100);

        Assert.True(stalled > smooth,
            $"a single stalled frame should not decay as far as 5 s of real frames (stalled {stalled}, smooth {smooth})");
        Assert.Equal(0f, smooth, 3); // 5 s of real frames is well past silence
    }

    [Fact]
    public void BarDecay_RunsAtTheDocumentedRate()
    {
        // ~0.75/s: a full-scale bar takes ~1.33 s to reach silence, so after 0.5 s it should sit near 0.62.
        var level = DecayAfter(TimeSpan.FromSeconds(0.5), frames: 30);

        Assert.Equal(0.625f, level, 2);
    }

    // Drives a full-scale band down for the given span, split across `frames` equal advances.
    private float DecayAfter(TimeSpan span, int frames)
    {
        var clock = new TestClock();
        using var vm = CreateViewModel(clock);

        _bus.Publish(new SpectrumLevelChangedEvent(Levels(0, 1.0f)));

        // Past the silence timeout so the bar is falling, and past the first (zero-delta) advance.
        clock.Advance(TimeSpan.FromSeconds(1));
        vm.Advance(clock.Frame());

        AdvanceOver(vm, clock, span, frames);
        return vm.Bands[0].Level;
    }

    private float PeakAfter(TimeSpan span, int frames)
    {
        var clock = new TestClock();
        using var vm = CreateViewModel(clock);

        _bus.Publish(new SpectrumLevelChangedEvent(Levels(0, 1.0f)));

        // Past the 1.2 s peak hold so the marker is falling, and past the first (zero-delta) advance.
        clock.Advance(TimeSpan.FromSeconds(2));
        vm.Advance(clock.Frame());

        AdvanceOver(vm, clock, span, frames);
        return vm.Bands[0].PeakLevel;
    }

    private static void AdvanceOver(VuMeterViewModel vm, TestClock clock, TimeSpan span, int frames)
    {
        var step = span / frames;
        for (var i = 0; i < frames; i++)
        {
            clock.Advance(step);
            vm.Advance(clock.Frame());
        }
    }

    private VuMeterViewModel CreateViewModel(TestClock clock)
        => new(_bus, new ImmediateDispatcher(), new VuMeterSettings(), utcNow: clock.Now);

    private static ImmutableArray<float> Levels(int band, float level)
    {
        var levels = new float[10];
        levels[band] = level;
        return ImmutableCollectionsMarshal.AsImmutableArray(levels);
    }

    // A controllable clock that also mints monotonically increasing frame stamps, so each advance is a
    // distinct frame (Advance is deliberately idempotent for a repeated stamp).
    private sealed class TestClock
    {
        private DateTime _now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private TimeSpan _stamp = TimeSpan.Zero;

        public DateTime Now() => _now;

        public void Advance(TimeSpan by) => _now += by;

        public TimeSpan Frame() => _stamp += TimeSpan.FromMilliseconds(1);
    }
}
