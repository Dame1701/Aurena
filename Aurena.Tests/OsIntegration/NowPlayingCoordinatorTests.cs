// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.OsIntegration;
using Aurena.Testing;
using NSubstitute;

namespace Aurena.Tests.OsIntegration;

// Every rule the coordinator owns, asserted against a recording bridge: the position anchor is pushed at the
// four moments that move it and never per tick, percentages are converted out once here, a device-owned volume
// is not advertised at all, and "off" means the surface is actually handed back rather than merely gone quiet.
// None of it needs an operating system.
public sealed class NowPlayingCoordinatorTests
{
    private static readonly TimeSpan FourMinutes = TimeSpan.FromMinutes(4);

    private readonly FakeNowPlayingBridge _bridge = new();
    private readonly SyncBus _bus = new();
    private readonly IAudioPlayService _playService = Substitute.For<IAudioPlayService>();

    private NowPlayingCoordinator Enabled(bool respondToMediaKeys = true)
        => Create(new OsIntegrationSettings
        {
            ShowNowPlaying = true,
            RespondToMediaKeys = respondToMediaKeys
        });

    private NowPlayingCoordinator Create(OsIntegrationSettings? settings = null)
        => new(_bus, _bridge, _playService, settings ?? new OsIntegrationSettings());

    private static TrackCollectionSnapshot Album(params ITrack[] tracks)
        => TrackCollectionSnapshot.From(SharedTestData.Album(
            "Ill Communication", "Beastie Boys", 1994, "/art/ill.jpg",
            tracks.Length > 0 ? tracks : [SharedTestData.Track(duration: FourMinutes)]));

    private void PlayAlbum() => _bus.Publish(new TrackChangedEvent(0, Album()));

    private void Tick(float percent, TimeSpan? duration = null)
        => _bus.Publish(new MediaEngineTrackPositionChangedEvent(
            default, percent, duration ?? FourMinutes));

    // ── The anchor ───────────────────────────────────────────────────────────────

    [Fact]
    public void PositionTick_PushesNoAnchor()
    {
        _ = Enabled();
        PlayAlbum();
        _bridge.Forget();

        Tick(10f);
        Tick(20f);
        Tick(30f);

        // The surface interpolates the bar itself; a push per tick would be 4 Hz of native calls telling it
        // nothing it had not already worked out.
        Assert.Empty(_bridge.Anchors);
    }

    [Fact]
    public void TrackChange_PushesTheTrackAndExactlyOneAnchor()
    {
        _ = Enabled();
        _bridge.Forget();

        PlayAlbum();

        Assert.Single(_bridge.Tracks);
        var anchor = Assert.Single(_bridge.Anchors);
        Assert.Equal(TimeSpan.Zero, anchor.Elapsed);
        Assert.Equal(FourMinutes, anchor.Duration);
    }

    [Fact]
    public void PlayAndPause_EachPushTheStateAndExactlyOneAnchor()
    {
        _ = Enabled();
        PlayAlbum();
        _bridge.Forget();

        _bus.PublishSync(new MediaPlayerStateChangedEvent(PlayerState.Playing));

        Assert.Equal([PlayerState.Playing], _bridge.States);
        Assert.True(Assert.Single(_bridge.Anchors).IsPlaying);

        _bridge.Forget();
        _bus.PublishSync(new MediaPlayerStateChangedEvent(PlayerState.Paused));

        Assert.Equal([PlayerState.Paused], _bridge.States);
        Assert.False(Assert.Single(_bridge.Anchors).IsPlaying);
    }

    [Fact]
    public void Seek_PushesOneAnchorAtTheTargetInRealTime()
    {
        _ = Enabled();
        PlayAlbum();
        _bridge.Forget();

        _bus.Publish(new MediaEngineSeekRequestedEvent(50f));

        // Aurena seeks in percentages of real duration; the conversion out of that space happens once, here.
        Assert.Equal(TimeSpan.FromMinutes(2), Assert.Single(_bridge.Anchors).Elapsed);
    }

    [Fact]
    public void StateChangeAfterATick_AnchorsAtWhereTheTickLeftIt()
    {
        _ = Enabled();
        PlayAlbum();
        Tick(25f);
        _bridge.Forget();

        _bus.PublishSync(new MediaPlayerStateChangedEvent(PlayerState.Paused));

        // The ticks are recorded even though they are not pushed — that is what makes a pause anchor land at
        // the position the user actually paused at rather than back at zero.
        Assert.Equal(TimeSpan.FromMinutes(1), Assert.Single(_bridge.Anchors).Elapsed);
    }

    // ── The card ─────────────────────────────────────────────────────────────────

    [Fact]
    public void TrackCard_CarriesTitleCollectionArtistNumberAndArtwork()
    {
        _ = Enabled();
        var track = new DescribedTrack("Beastie Boys", "Ill Communication", 7, FourMinutes);
        _bridge.Forget();

        _bus.Publish(new TrackChangedEvent(0, Album(track)));

        var card = Assert.Single(_bridge.Tracks);
        Assert.NotNull(card);
        Assert.Equal("Sabotage", card.Title);
        Assert.Equal("Ill Communication", card.CollectionName);
        Assert.Equal("Beastie Boys", card.Artist);
        Assert.Equal(7, card.TrackNumber);
        Assert.Equal(FourMinutes, card.Duration);
        Assert.Equal("/art/ill.jpg", card.ArtworkPath);
    }

    [Fact]
    public void TrackWithNoArtistOfItsOwn_FallsBackToTheCollections()
    {
        _ = Enabled();
        _bridge.Forget();

        // SharedTestData.Track is a bare ITrack — no IDescribedTrack, so no per-track artist exists. The
        // album artist is what the OS widget shows; a known gap the in-app UI does not expose.
        PlayAlbum();

        Assert.Equal("Beastie Boys", Assert.Single(_bridge.Tracks)!.Artist);
    }

    [Fact]
    public void StoppedSignal_ClearsTheCardRatherThanThrowing()
    {
        _ = Enabled();
        PlayAlbum();
        _bridge.Forget();

        _bus.Publish(new TrackChangedEvent(-1));

        Assert.Null(Assert.Single(_bridge.Tracks));
    }

    [Fact]
    public void OutOfRangeIndex_ClearsTheCardRatherThanThrowing()
    {
        _ = Enabled();
        _bridge.Forget();

        _bus.Publish(new TrackChangedEvent(9, Album()));

        Assert.Null(Assert.Single(_bridge.Tracks));
    }

    // ── The volume ───────────────────────────────────────────────────────────────

    [Fact]
    public void AppVolume_IsAdvertised()
    {
        _ = Enabled();
        _bridge.Forget();

        _bus.Publish(new VolumeChangedEvent(0.4f, false));

        Assert.Equal(((float?)0.4f, false), Assert.Single(_bridge.Volumes));
    }

    [Theory]
    [InlineData(AudioVolumeSource.Device)]
    [InlineData(AudioVolumeSource.None)]
    public void VolumeThatIsNotAurenas_AdvertisesNoControlAtAll(AudioVolumeSource source)
    {
        _ = Enabled();
        _bridge.Forget();

        _bus.Publish(new VolumeChangedEvent(0.4f, true, source));

        // Under bit-perfect output the fader drives the DAC's own volume; an OS slider would be fighting the
        // hardware over a level Aurena does not own.
        Assert.Equal(((float?)null, true), Assert.Single(_bridge.Volumes));
    }

    // ── Claiming and releasing ───────────────────────────────────────────────────

    [Fact]
    public void OffByDefault_NeverClaimsTheSurface()
    {
        _ = Create();

        PlayAlbum();
        _bus.PublishSync(new MediaPlayerStateChangedEvent(PlayerState.Playing));

        Assert.Empty(_bridge.Enables);
        Assert.Empty(_bridge.Tracks);
        Assert.Empty(_bridge.Anchors);
        Assert.Empty(_bridge.States);
    }

    [Fact]
    public void TurningItOffMidPlay_ReleasesOnceAndDropsEveryLaterPush()
    {
        _ = Enabled();
        PlayAlbum();
        _bridge.Forget();

        _bus.Publish(new OsIntegrationSettingsChangedEvent(false, true, false));

        Assert.Equal(1, _bridge.Disables);

        // Not "stops updating": a bridge still holding its command handlers would go on swallowing the media
        // keys while showing nothing.
        PlayAlbum();
        _bus.PublishSync(new MediaPlayerStateChangedEvent(PlayerState.Playing));
        _bus.Publish(new VolumeChangedEvent(0.9f, false));

        Assert.Equal(1, _bridge.Disables);
        Assert.Empty(_bridge.Tracks);
        Assert.Empty(_bridge.States);
        Assert.Empty(_bridge.Volumes);
        Assert.Empty(_bridge.Anchors);
    }

    [Fact]
    public void TurningItOffTwice_ReleasesOnce()
    {
        _ = Enabled();
        _bus.Publish(new OsIntegrationSettingsChangedEvent(false, true, false));
        _bus.Publish(new OsIntegrationSettingsChangedEvent(false, true, false));

        Assert.Equal(1, _bridge.Disables);
    }

    [Fact]
    public void TurningItBackOn_ClaimsAndRePushesWhatIsPlayingNow()
    {
        _ = Create();

        PlayAlbum();
        _bus.PublishSync(new MediaPlayerStateChangedEvent(PlayerState.Playing));
        Tick(25f);
        _bus.Publish(new VolumeChangedEvent(0.4f, false));
        _bridge.Forget();

        _bus.Publish(new OsIntegrationSettingsChangedEvent(true, true, false));

        // Populated immediately rather than blank until the next track — which, mid-album, could be minutes.
        Assert.Equal([true], _bridge.Enables);
        Assert.Equal("Track", Assert.Single(_bridge.Tracks)!.Title);
        Assert.Equal([PlayerState.Playing], _bridge.States);
        var anchor = Assert.Single(_bridge.Anchors);
        Assert.Equal(TimeSpan.FromMinutes(1), anchor.Elapsed);
        Assert.True(anchor.IsPlaying);
        Assert.Equal(((float?)0.4f, false), Assert.Single(_bridge.Volumes));
    }

    [Fact]
    public void MediaKeysOff_ClaimsTheSurfaceWithoutTakingTheButtons()
    {
        _ = Enabled(respondToMediaKeys: false);

        Assert.Equal([false], _bridge.Enables);
    }

    [Fact]
    public void MediaKeysToggled_ReClaimsWithTheNewAnswerWithoutReleasing()
    {
        _ = Enabled(respondToMediaKeys: false);
        _bridge.Forget();

        _bus.Publish(new OsIntegrationSettingsChangedEvent(true, true, false));

        Assert.Equal([true], _bridge.Enables);
        Assert.Equal(0, _bridge.Disables);
    }

    [Fact]
    public void PlatformWithNoSurface_IsNeverClaimedHoweverTheSettingReads()
    {
        _bridge.Capabilities = NowPlayingCapabilities.None;

        _ = Enabled();
        PlayAlbum();

        Assert.Empty(_bridge.Enables);
        Assert.Empty(_bridge.Tracks);
    }

    [Fact]
    public void ShutDown_HandsTheSurfaceBackAndStopsListening()
    {
        var coordinator = Enabled();
        PlayAlbum();
        _bridge.Forget();

        coordinator.ShutDown();

        Assert.Equal(1, _bridge.Disables);

        PlayAlbum();
        Assert.Empty(_bridge.Tracks);
    }

    // ── The buttons coming back ──────────────────────────────────────────────────

    [Fact]
    public void PlayPauseStopAndSkips_ReachThePlayService()
    {
        _ = Enabled();

        _bridge.Press(NowPlayingCommand.Play);
        _playService.Received(1).Play();

        _bridge.Press(NowPlayingCommand.Pause);
        _playService.Received(1).Pause();

        _bridge.Press(NowPlayingCommand.Stop);
        _playService.Received(1).Stop();

        _bridge.Press(NowPlayingCommand.Next);
        _playService.Received(1).SkipNextTrack();

        _bridge.Press(NowPlayingCommand.Previous);
        _playService.Received(1).SkipPreviousTrack();
    }

    [Fact]
    public void Toggle_IsResolvedAgainstTheStateAtTheMomentItArrives()
    {
        _ = Enabled();

        _playService.State.Returns(PlayerState.Playing);
        _bridge.Press(NowPlayingCommand.Toggle);
        _playService.Received(1).Pause();

        _playService.State.Returns(PlayerState.Paused);
        _bridge.Press(NowPlayingCommand.Toggle);
        _playService.Received(1).Play();
    }

    [Fact]
    public void SeekCommand_ArrivesAtThePlayServiceAsAPercentage()
    {
        _ = Enabled();
        PlayAlbum();

        _bridge.Press(NowPlayingCommand.Seek(TimeSpan.FromMinutes(1)));

        Assert.Equal(25f, _playService.Position);
    }

    [Fact]
    public void SeekCommand_WithNothingPlaying_IsIgnoredRatherThanRestartingFromZero()
    {
        _ = Enabled();

        _bridge.Press(NowPlayingCommand.Seek(TimeSpan.FromMinutes(1)));

        _playService.DidNotReceive().Position = Arg.Any<float>();
    }

    [Fact]
    public void VolumeCommand_SetsTheLevelAndAnnouncesIt()
    {
        _ = Enabled();
        _playService.VolumeSource.Returns(AudioVolumeSource.App);

        _bridge.Press(NowPlayingCommand.SetVolume(0.75f));

        Assert.Equal(0.75f, _playService.Volume);
        // Announced for the same reason the remote API announces it: the write goes straight to the service,
        // so nothing else — the desktop fader included — would learn the level moved.
        Assert.Contains(_bus.Published, e => e is VolumeChangedEvent);
    }
}
