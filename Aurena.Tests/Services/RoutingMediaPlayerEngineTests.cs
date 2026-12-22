// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Engines;
using Aurena.Audio.Events;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Services;

// Pins the routing engine's track-advance decisions without a live GStreamer pipeline
// (IPcmBridge substituted). Focus: a PlaybackFinished that is really a side effect of a
// just-issued seek must NOT advance the track — the Pi seek-to-end → silent-till-reboot bug,
// where a seek overshot to EOS, spuriously advanced, and wedged the pipeline.
public class RoutingMediaPlayerEngineTests
{
    private readonly IPcmBridge _bridge = Substitute.For<IPcmBridge>();
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly IMediaPlayerEngine _engine = Substitute.For<IMediaPlayerEngine>();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private DateTime _now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private RoutingMediaPlayerEngine CreateRouting()
    {
        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns(ci => ((ITrack)ci[0]).FilePath);
        var orchestrator = new CrossfadeOrchestrator(_bus, _bridge);
        return new RoutingMediaPlayerEngine(
            [TestData.Contributor("mp3", () => _engine)],
            orchestrator,
            new CrossfadeSettings(),
            new VolumeSettings(),
            _bus,
            _bridge,
            _mediaPool,
            NullLogger<RoutingMediaPlayerEngine>.Instance,
            () => _now);
    }

    private static ITrack CreateTrack()
    {
        var track = Substitute.For<ITrack>();
        track.Id.Returns(TrackId.Generate());
        track.FilePath.Returns("song.mp3");
        track.Duration.Returns(TimeSpan.FromMinutes(3));
        return track;
    }

    [Fact]
    public void PlaybackFinished_WithNoRecentSeek_Advances()
    {
        // Arrange
        var routing = CreateRouting();
        var track = CreateTrack();
        routing.Load(track);

        // Act
        _engine.PlaybackFinished += Raise.Event<EventHandler<TrackId>>(_engine, track.Id);

        // Assert
        _bus.Received().Publish(Arg.Any<PlaybackEndedEvent>());
    }

    [Fact]
    public void PlaybackFinished_WithinSeekSettleWindow_DoesNotAdvance()
    {
        // Arrange
        var routing = CreateRouting();
        var track = CreateTrack();
        routing.Load(track);
        routing.Position = 50f;

        // Act — the seek overshot to EOS and the engine reports finished immediately
        _engine.PlaybackFinished += Raise.Event<EventHandler<TrackId>>(_engine, track.Id);

        // Assert — a seek-induced finish must be ignored, not advanced
        _bus.DidNotReceive().Publish(Arg.Any<PlaybackEndedEvent>());
    }

    [Fact]
    public void PlaybackFinished_AfterSeekSettleWindowElapses_Advances()
    {
        // Arrange
        var routing = CreateRouting();
        var track = CreateTrack();
        routing.Load(track);
        routing.Position = 50f;

        // Act — the settle window passes, then the track genuinely ends
        _now = _now.AddSeconds(2);
        _engine.PlaybackFinished += Raise.Event<EventHandler<TrackId>>(_engine, track.Id);

        // Assert
        _bus.Received().Publish(Arg.Any<PlaybackEndedEvent>());
    }

    [Fact]
    public void PreloadNextTrack_ReplacingThePrerolledNext_TearsDownTheDisplacedEngine()
    {
        // Switching play mode mid-track re-preloads the next slot. The engine it displaces must be
        // torn down — left subscribed, a stray PlaybackFinished from it reaches the unfiltered handler
        // and triggers a spurious swap/stop that silences the live track until the next manual change.
        var activeEngine = Substitute.For<IMediaPlayerEngine>();
        var displacedNext = Substitute.For<IMediaPlayerEngine>();
        var newNext = Substitute.For<IMediaPlayerEngine>();
        var engines = new Queue<IMediaPlayerEngine>([activeEngine, displacedNext, newNext]);
        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns(ci => ((ITrack)ci[0]).FilePath);
        var routing = new RoutingMediaPlayerEngine(
            [TestData.Contributor("mp3", () => engines.Dequeue())],
            new CrossfadeOrchestrator(_bus, _bridge),
            new CrossfadeSettings(),
            new VolumeSettings(),
            _bus,
            _bridge,
            _mediaPool,
            NullLogger<RoutingMediaPlayerEngine>.Instance,
            () => _now);

        routing.Load(CreateTrack()); // activeEngine
        routing.PreloadNextTrack(CreateTrack()); // prerolls displacedNext
        routing.PreloadNextTrack(CreateTrack()); // re-preroll under a new play mode → newNext

        displacedNext.Received().Stop();
    }

    [Fact]
    public void TwoContributorsClaimingOneExtension_Construct_AndTheFirstClaimWins()
    {
        // Arrange — a second plugin lays claim to an extension another already handles (`.dsf` is both DSD
        // Stream File and Dreamcast Sound Format, so this is one retro agent away). Building the routing map
        // must not throw: an unhandled ArgumentException here happens during DI construction, so the app
        // fails to start with nothing in the UI to say why.
        var firstClaim = Substitute.For<IMediaPlayerEngine>();
        var losingClaim = Substitute.For<IMediaPlayerEngine>();
        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns(ci => ((ITrack)ci[0]).FilePath);

        // Act
        using var routing = new RoutingMediaPlayerEngine(
            [TestData.Contributor("mp3", () => firstClaim), TestData.Contributor("mp3", () => losingClaim)],
            new CrossfadeOrchestrator(_bus, _bridge),
            new CrossfadeSettings(),
            new VolumeSettings(),
            _bus,
            _bridge,
            _mediaPool,
            NullLogger<RoutingMediaPlayerEngine>.Instance,
            () => _now);
        routing.Load(CreateTrack());

        // Assert
        firstClaim.Received().Load(Arg.Any<ITrack>());
        losingClaim.DidNotReceive().Load(Arg.Any<ITrack>());
    }

    [Fact]
    public void Duration_WithNoActiveEngine_IsZero()
    {
        // Arrange
        var routing = CreateRouting();

        // Act & Assert
        Assert.Equal(TimeSpan.Zero, routing.Duration);
    }

    [Fact]
    public void Duration_ReflectsActiveEngineDuration()
    {
        // Arrange
        var routing = CreateRouting();
        var track = CreateTrack();
        _engine.Duration.Returns(TimeSpan.FromMinutes(4));

        // Act
        routing.Load(track);

        // Assert — the routing engine reports the active engine's real duration, not the scan estimate
        Assert.Equal(TimeSpan.FromMinutes(4), routing.Duration);
    }

    [Fact]
    public void AudioOutputDeviceChangedEvent_RoutesBridgeToTheSelectedSink()
    {
        // Arrange
        var bus = new SyncBus();
        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns(ci => ((ITrack)ci[0]).FilePath);
        using var routing = new RoutingMediaPlayerEngine(
            [TestData.Contributor("mp3", () => _engine)],
            new CrossfadeOrchestrator(bus, _bridge),
            new CrossfadeSettings(),
            new VolumeSettings(),
            bus,
            _bridge,
            _mediaPool,
            NullLogger<RoutingMediaPlayerEngine>.Instance,
            () => _now);

        // Act
        bus.Publish(new AudioOutputDeviceChangedEvent("alsa_output.platform-hdmi"));

        // Assert
        _bridge.Received(1).SetOutputDevice("alsa_output.platform-hdmi");
    }

    [Fact]
    public void Muting_DrivesBridgeGainToSilence()
    {
        // Arrange
        var routing = CreateRouting();
        routing.Volume = 0.8f;

        // Act
        routing.IsMuted = true;

        // Assert — mute is the master gain on the bridge, not a per-engine flag.
        Assert.True(routing.IsMuted);
        _bridge.Received().Volume = 0f;
    }

    [Fact]
    public void Unmuting_RestoresTheUserVolumeOnTheBridge()
    {
        // Arrange
        var routing = CreateRouting();
        routing.Volume = 0.8f;
        routing.IsMuted = true;

        // Act
        routing.IsMuted = false;

        // Assert
        Assert.False(routing.IsMuted);
        _bridge.Received().Volume = 0.8f;
    }

    [Fact]
    public void ChangingVolumeWhileMuted_KeepsTheBridgeSilent()
    {
        // Arrange
        var routing = CreateRouting();
        routing.IsMuted = true;

        // Act — the user drags the slider while muted
        routing.Volume = 0.5f;

        // Assert — the level is remembered but no audible gain reaches the bridge
        Assert.Equal(0.5f, routing.Volume);
        _bridge.DidNotReceive().Volume = 0.5f;
    }

    private static class TestData
    {
        // An engine contributor that claims one extension and hands out the engine the factory yields.
        public static IEngineContributor Contributor(string extension, Func<IMediaPlayerEngine> factory)
        {
            var contributor = Substitute.For<IEngineContributor>();
            contributor.Extensions.Returns(new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                extension
            });
            contributor.CreateEngine().Returns(_ => factory());
            return contributor;
        }
    }
}