// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;
using NSubstitute;

namespace Aurena.Tests.UI;

// A seek requested from anywhere (the desktop scrub, the Remote Web, …) is announced as a
// MediaEngineSeekRequestedEvent so the transport bar follows it the same way regardless of source —
// rather than only the client that asked for the seek moving its own bar.
public sealed class PlayerTransportSeekTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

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

    [Fact]
    public void SeekRequestedElsewhere_MovesThePositionBarToTheTarget()
    {
        // Arrange — a 200s track is playing, bar at the start.
        var track = TrackPlayingFor(TimeSpan.FromSeconds(200));
        _audio.GetTrackFromIndex(0).Returns(track);
        var vm = CreateViewModel();
        _bus.Publish(new TrackChangedEvent(0));

        // Act — a seek to 25% is requested on the service (e.g. from the Remote Web).
        _bus.Publish(new MediaEngineSeekRequestedEvent(25f));

        // Assert — the bar jumped to the target rather than staying at the old position.
        Assert.Equal(25d, vm.Position, 2);
    }

    private static ITrack TrackPlayingFor(TimeSpan duration)
    {
        var track = Substitute.For<ITrack>();
        track.Id.Returns(TrackId.Generate());
        track.Duration.Returns(duration);
        track.Name.Returns("Track");
        return track;
    }
}