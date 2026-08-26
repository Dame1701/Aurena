// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Reactive.Concurrency;
using System.Runtime.InteropServices;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// VuMeterViewModel reacts to spectrum-level events, marshalling band updates onto the UI thread via the
// injected IDispatcher (it already takes one — its parameterless designer ctor just defaults to the
// static). Driven with an ImmediateDispatcher the band levels update synchronously, so the spectrum →
// band mapping, the pink-noise boost, and the "peaks only rise" rule are all assertable inline.
public sealed class VuMeterViewModelTests
{
    private readonly SyncBus _bus = new();

    private VuMeterViewModel CreateViewModel(bool pinkNoise = false)
        => new(_bus, new ImmediateDispatcher(),
            new VuMeterSettings
            {
                PinkNoiseCorrection = pinkNoise
            });

    // A 10-band level array (matches the view model's band count) with one band raised.
    private static ImmutableArray<float> Levels(int band, float level)
    {
        var levels = new float[10];
        levels[band] = level;
        return ImmutableCollectionsMarshal.AsImmutableArray(levels);
    }

    [Fact]
    public void SpectrumEvent_SetsBandLevels()
    {
        // Arrange
        using var vm = CreateViewModel();

        // Act
        _bus.Publish(new SpectrumLevelChangedEvent(Levels(0, 0.5f)));

        // Assert
        Assert.Equal(0.5f, vm.Bands[0].Level);
    }

    [Fact]
    public void SpectrumEvent_WithPinkNoiseCorrection_BoostsHigherBands()
    {
        // Arrange — pink-noise boost for band i is (i × 3 dB)/80; band 4 → +0.15.
        using var vm = CreateViewModel(true);

        // Act
        _bus.Publish(new SpectrumLevelChangedEvent(Levels(4, 0.5f)));

        // Assert
        Assert.Equal(0.65f, vm.Bands[4].Level, 3);
    }

    [Fact]
    public void SpectrumEvent_NoCorrection_LeavesLevelsUnboosted()
    {
        // Arrange
        using var vm = CreateViewModel();

        // Act
        _bus.Publish(new SpectrumLevelChangedEvent(Levels(4, 0.5f)));

        // Assert
        Assert.Equal(0.5f, vm.Bands[4].Level, 3);
    }

    [Fact]
    public void PeakLevel_RisesWithSignal_ButIsNotLoweredByAQuieterFrame()
    {
        // Arrange
        using var vm = CreateViewModel();

        // Act — a loud frame raises the peak, then a quieter frame lowers the level but not the peak.
        _bus.Publish(new SpectrumLevelChangedEvent(Levels(0, 0.9f)));
        _bus.Publish(new SpectrumLevelChangedEvent(Levels(0, 0.2f)));

        // Assert
        Assert.Equal(0.2f, vm.Bands[0].Level);
        Assert.Equal(0.9f, vm.Bands[0].PeakLevel); // peak held; lowering is the decay tick's job
    }

    [Fact]
    public void Opacity_FadesOutWhenStopped_ThenBackInWhenPlaying_DrivenByTheTick()
    {
        // Arrange — a virtual clock drives the decay/opacity tick deterministically.
        var scheduler = new HistoricalScheduler();
        using var vm = new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings(), scheduler);

        // Act/Assert — a non-playing state fades the meter fully out.
        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Paused));
        scheduler.AdvanceBy(TimeSpan.FromSeconds(2));
        Assert.Equal(0.0, vm.Opacity, 3);

        // Playing again must fade it back in — the failure report was that this never recovered.
        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Playing));
        scheduler.AdvanceBy(TimeSpan.FromSeconds(2));
        Assert.True(vm.Opacity > 0.9, $"opacity should climb back while playing, was {vm.Opacity}");
    }

    [Fact]
    public void Opacity_RecoversWhenPlaying_EvenIfTheDecayTickHasStopped()
    {
        // The reported failure: the meter faded out and then NEVER came back — not even on a new track or a
        // play/pause — because Opacity was advanced ONLY by the decay tick. Once that tick died (its Rx
        // sequence torn down by a scheduler-level fault, which no state change could revive), a later Playing
        // state set the fade target but nothing moved Opacity off zero. Model a dead tick by never advancing
        // the clock again after the fade-out: a Playing state must restore visibility on its own.
        var scheduler = new HistoricalScheduler();
        using var vm = new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings(), scheduler);

        // Fade the meter fully out while the tick is still alive.
        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Paused));
        scheduler.AdvanceBy(TimeSpan.FromSeconds(2));
        Assert.Equal(0.0, vm.Opacity, 3);

        // The tick now stops for good — the clock is never advanced again.
        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Playing));

        // Visibility must not depend on a live tick: playing means the meter is shown.
        Assert.True(vm.Opacity > 0.9,
            $"a Playing state must make the meter visible without relying on the tick, was {vm.Opacity}");
    }

    [Fact]
    public void SettingsChangedEvent_TogglesPinkNoiseCorrection_ForSubsequentFrames()
    {
        // Arrange — correction starts off.
        using var vm = CreateViewModel();

        // Act — turn correction on, then send a frame.
        _bus.Publish(new VuMeterSettingsChangedEvent(true, false));
        _bus.Publish(new SpectrumLevelChangedEvent(Levels(4, 0.5f)));

        // Assert — the boost now applies.
        Assert.Equal(0.65f, vm.Bands[4].Level, 3);
    }
}