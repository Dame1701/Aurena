// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Services;

// A rescan that finds a new file grows the album the user is already playing from — same collection id,
// one more track. The service kept its existing snapshot for a known id and dropped the incoming one, so
// the track set it navigated stayed the pre-rescan one: the new track played when clicked (the event's own
// payload supplies it), but Next from the track before it, the transport's listing, and anything else
// reading the playing collection all behaved as though the album still ended one track early.
public class AudioPlayServiceCollectionGrowthTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPlayerEngine _engine = Substitute.For<IMediaPlayerEngine>();

    [Fact]
    public void ACollectionThatGainedATrack_ReplacesTheOneBeingPlayedFrom()
    {
        // Arrange
        var service = CreateService();
        var collectionId = Guid.NewGuid();
        _bus.PublishTrackChange(TestData.Collection(collectionId, 1), 0);

        // Act — the same album, rescanned, now carrying the track the rescan found
        _bus.PublishTrackChange(TestData.Collection(collectionId, 2), 1);

        // Assert
        Assert.NotNull(service.PlayingTrackCollection);
        Assert.Equal(2, service.PlayingTrackCollection.OrderedTracks.Count);
    }

    [Fact]
    public void AnUnchangedCollection_KeepsTheSnapshotAlreadyBeingPlayedFrom()
    {
        // Arrange — a plain track-to-track move inside one album must not churn the snapshot
        var service = CreateService();
        var collectionId = Guid.NewGuid();
        _bus.PublishTrackChange(TestData.Collection(collectionId, 3), 0);
        var playingFrom = service.PlayingTrackCollection;

        // Act
        _bus.PublishTrackChange(TestData.Collection(collectionId, 3), 1);

        // Assert
        Assert.Same(playingFrom, service.PlayingTrackCollection);
    }

    private AudioPlayService CreateService()
        => new(_bus, _engine, [], new CrossfadeSettings(),
            new PlaybackModeSettings
            {
                Loop = LoopMode.All
            },
            new PlayQueueService(_bus),
            new OutputVolumeController(_engine, new NullOutputDeviceVolume(), new AudioOutputSettings()),
            NullLogger<AudioPlayService>.Instance);

    private static class TestData
    {
        // Fixed ids, so rebuilding the collection at the same count really is the same track set — the
        // distinction the service turns on, and one that new ids per call would quietly hide.
        public static readonly TrackId[] TrackIds =
        [
            TrackId.Generate(),
            TrackId.Generate(),
            TrackId.Generate()
        ];

        public static TrackCollection Collection(Guid collectionId, int trackCount)
            => new()
            {
                CollectionId = collectionId,
                Name = "Test Files",
                OrderedTracks = Enumerable.Range(0, trackCount)
                    .Select(i => SharedTestData.Track(index: i, name: $"t{i}", id: TrackIds[i]))
                    .ToList()
            };
    }
}
