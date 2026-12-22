// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Audio;

// The coordinator turns a track change (and a live settings edit) into the PCM bridge's pre-EQ loudness
// gain. Tests drive it through the synchronous bus and assert it reads the now-playing track's stored
// loudness, applies the settings, and re-applies to the current track when the settings change.
public sealed class LoudnessGainCoordinatorTests
{
    private readonly IPcmBridge _bridge = Substitute.For<IPcmBridge>();
    private readonly SyncBus _bus = new();
    private readonly ILoudnessService _loudness = Substitute.For<ILoudnessService>();
    private readonly IAudioPlayService _playService = Substitute.For<IAudioPlayService>();

    private LoudnessGainCoordinator CreateCoordinator(LoudnessSettings? settings = null)
        => new(_bus, _bridge, _loudness, _playService, settings ?? new LoudnessSettings(),
            NullLogger<LoudnessGainCoordinator>.Instance);

    private static Loudness Sample(double trackGain, double albumGain)
        => new(trackGain, albumGain, 1.0, 1.0, -18, -18,
            LoudnessOrigin.DeepAnalysis);

    private void PlayTrack(ITrack track, bool shuffle = false, LoopMode loop = LoopMode.All)
    {
        _playService.Shuffle.Returns(shuffle);
        _playService.Loop.Returns(loop);
        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = [track]
        }, 0);
    }

    [Fact]
    public void Enabled_Normal_AppliesAlbumGain()
    {
        // Arrange
        _ = CreateCoordinator();
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns(Sample(-6.0, -3.0));

        // Act — sequential playback keeps album context.
        PlayTrack(track);

        // Assert
        Assert.Equal(LoudnessGainMath.ToLinear(-3.0), _bridge.LoudnessGain, 5);
    }

    [Fact]
    public void Enabled_Shuffle_AppliesTrackGain()
    {
        // Arrange
        _ = CreateCoordinator();
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns(Sample(-6.0, -3.0));

        // Act — shuffle breaks album context, so each track is levelled by its own gain.
        PlayTrack(track, true);

        // Assert
        Assert.Equal(LoudnessGainMath.ToLinear(-6.0), _bridge.LoudnessGain, 5);
    }

    [Fact]
    public void Disabled_AppliesUnityGain_EvenWhenAnalysed()
    {
        // Arrange — the master switch is off.
        _ = CreateCoordinator(new LoudnessSettings
        {
            Enabled = false
        });
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns(Sample(-6.0, -3.0));

        // Act
        PlayTrack(track);

        // Assert — no normalisation applied.
        Assert.Equal(1f, _bridge.LoudnessGain);
    }

    [Fact]
    public void Unanalysed_AppliesFallbackGain()
    {
        // Arrange — no stored loudness; a fallback is configured.
        _ = CreateCoordinator(new LoudnessSettings
        {
            FallbackGainDb = -4
        });
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns((Loudness?)null);

        // Act
        PlayTrack(track);

        // Assert
        Assert.Equal(LoudnessGainMath.ToLinear(-4.0), _bridge.LoudnessGain, 5);
    }

    [Fact]
    public void SettingsChange_ReAppliesToCurrentTrack()
    {
        // Arrange — a track is playing, normalised by album gain.
        _ = CreateCoordinator();
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns(Sample(-6.0, -3.0));
        PlayTrack(track);
        Assert.Equal(LoudnessGainMath.ToLinear(-3.0), _bridge.LoudnessGain, 5);

        // Act — the user disables loudness mid-track, no track change.
        _bus.Publish(new LoudnessSettingsChangedEvent(
            false, LoudnessGainMode.Auto, 0, false, 0));

        // Assert — the current track drops to unity right away.
        Assert.Equal(1f, _bridge.LoudnessGain);
    }

    [Fact]
    public void SettingsChange_WithNothingPlaying_AppliesUnity()
    {
        // Arrange — nothing has played.
        _ = CreateCoordinator();

        // Act
        _bus.Publish(new LoudnessSettingsChangedEvent(
            true, LoudnessGainMode.Track, 6, false, 0));

        // Assert — no current track to normalise.
        Assert.Equal(1f, _bridge.LoudnessGain);
    }

    [Fact]
    public void MalformedIndex_AppliesUnityGain()
    {
        // Arrange
        _ = CreateCoordinator();

        // Act — an out-of-range index (empty collection); the coordinator must not throw.
        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = []
        }, 3);

        // Assert
        Assert.Equal(1f, _bridge.LoudnessGain);
    }

    [Fact]
    public void Applying_ReportsTheGainAndItsProvenance()
    {
        // Arrange — a measured track, so the origin travels with the figure.
        _ = CreateCoordinator();
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns(Sample(-6.0, -3.0));
        LoudnessGainAppliedEvent? applied = null;
        _bus.Subscribe<LoudnessGainAppliedEvent>(e => applied = e);

        // Act
        PlayTrack(track);

        // Assert — the figure actually applied, attributed to the track it was computed for.
        Assert.NotNull(applied);
        Assert.Equal(track.Id, applied.TrackId);
        Assert.True(applied.IsNormalising);
        Assert.Equal(-3.0, applied.GainDb, 5);
        Assert.Equal(LoudnessOrigin.DeepAnalysis, applied.Origin);
    }

    [Fact]
    public void ApplyingToAnUnanalysedTrack_ReportsNoProvenance()
    {
        // Arrange — nothing measured, so the gain is the configured fallback rather than a reading.
        _ = CreateCoordinator(new LoudnessSettings
        {
            FallbackGainDb = -4
        });
        var track = new FakeTrack();
        _loudness.GetLoudness(track.SourceId, track.Id).Returns((Loudness?)null);
        LoudnessGainAppliedEvent? applied = null;
        _bus.Subscribe<LoudnessGainAppliedEvent>(e => applied = e);

        // Act
        PlayTrack(track);

        // Assert
        Assert.NotNull(applied);
        Assert.Null(applied.Origin);
        Assert.Equal(-4.0, applied.GainDb, 5);
    }

    private sealed class FakeTrack : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId { get; } = SharedTestData.Source;
        public string Name => "track";
        public int Index => 0;
        public int DiscNumber => 0;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public string FilePath => string.Empty;
        public int SubsongIndex => 0;
    }
}