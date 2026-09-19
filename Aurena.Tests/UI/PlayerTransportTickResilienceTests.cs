// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Common;
using NSubstitute;

namespace Aurena.Tests.UI;

// The smooth position bar is advanced by the compositor's frame clock, owned by the view. The view model's
// remaining contract is to say *when* frames are wanted: requesting animation frames keeps the compositor
// rendering, so a paused or idle player must stop asking or the window never settles.
//
// The fault-guard that used to live here (an unguarded tick dying on its first throw and freezing the bar
// for the session) now belongs to the frame ticker itself — see FrameTickerTests.
public sealed class PlayerTransportTickResilienceTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

    [Fact]
    public void SmoothUpdates_AreRequestedWhilePlaying_AndStoppedWhenNot()
    {
        using var vm = CreateViewModel();

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Playing));
        Assert.True(vm.SmoothUpdatesActive);

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Paused));
        Assert.False(vm.SmoothUpdatesActive,
            "a paused player must stop requesting frames, or the compositor keeps rendering forever");

        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.NoMedia));
        Assert.False(vm.SmoothUpdatesActive);
    }

    [Fact]
    public void Tick_IsSafeToCallWhenNothingIsPlaying()
    {
        // The frame loop can outlive a state change by a frame or two; a tick arriving then must be inert
        // rather than advancing the bar off a stale anchor.
        using var vm = CreateViewModel();

        vm.Tick();

        Assert.Equal(0d, vm.PositionFraction, 5);
    }

    private PlayerTransportViewModel CreateViewModel()
        => new(
            _bus, _audio, new ImmediateDispatcher(),
            new CrossfadeSettings(),
            new ThemeSettings(),
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()),
            new PlayQueueViewModel(_bus, new PlayQueueService(_bus), new ImmediateDispatcher()),
            new SignalChainViewModel(_bus, new ImmediateDispatcher(), new AudioOutputSettings(),
                new FakeOutputDeviceRate(), new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings())),
            new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings()));
}