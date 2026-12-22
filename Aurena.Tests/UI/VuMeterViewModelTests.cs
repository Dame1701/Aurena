// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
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
    public void IsActive_FollowsPlaybackState()
    {
        // The fade itself is now a compositor transition on the control, driven by this flag — the view
        // model no longer steps an opacity value frame by frame.
        using var vm = CreateViewModel();

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Playing));
        Assert.True(vm.IsActive);

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Paused));
        Assert.False(vm.IsActive);
    }

    [Fact]
    public void IsActive_ReflectsPlaying_WithoutDependingOnAnyTick()
    {
        // The reported failure this guards: the meter faded out and then NEVER came back — not even on a
        // new track — because visibility was advanced ONLY by the decay tick, so a dead tick pinned it at
        // zero forever. Visibility must be a pure function of the play state, decided without the
        // simulation being advanced at all. Note this test never calls Advance.
        using var vm = CreateViewModel();

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Paused));
        Assert.False(vm.IsActive);

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Playing));
        Assert.True(vm.IsActive);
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