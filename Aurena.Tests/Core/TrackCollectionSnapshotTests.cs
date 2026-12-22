// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Tests.Core;

// TrackCollectionSnapshot freezes a live collection for the play boundary. These tests pin the two things
// that matter: it faithfully copies the base members and whichever capabilities the source advertised, and
// it is genuinely frozen — later mutations of the source don't leak into the snapshot.
public class TrackCollectionSnapshotTests
{
    [Fact]
    public void From_CopiesBaseMembersAndTracks()
    {
        var source = new FullCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Greatest Hits",
            OrderedTracks =
            [
                new FakeTrack
                {
                    Name = "One"
                },
                new FakeTrack
                {
                    Name = "Two"
                }
            ]
        };

        var snapshot = TrackCollectionSnapshot.From(source);

        Assert.Equal(source.CollectionId, snapshot.CollectionId);
        Assert.Equal("Greatest Hits", snapshot.Name);
        Assert.Equal("Albums", snapshot.SourcePluginName);
        Assert.Equal(["One", "Two"], snapshot.OrderedTracks.Select(t => t.Name));
    }

    [Fact]
    public void From_CopiesEveryCapabilityTheSourceAdvertises()
    {
        var source = new FullCollection
        {
            Genres = ["Rock", "Blues"],
            Artist = "The Band",
            Year = 1971,
            ArtworkPath = "/covers/art.jpg"
        };

        var snapshot = TrackCollectionSnapshot.From(source);

        Assert.Equal(["Rock", "Blues"], snapshot.Genres);
        Assert.Equal("The Band", snapshot.Artist);
        Assert.Equal(1971u, snapshot.Year);
        Assert.Equal("/covers/art.jpg", snapshot.ArtworkPath);
    }

    [Fact]
    public void From_DefaultsCapabilities_WhenSourceLacksThem()
    {
        // A base-only collection (a tracker module, say) advertises no capabilities.
        var snapshot = TrackCollectionSnapshot.From(new PlainCollection());

        Assert.Empty(snapshot.Genres);
        Assert.Equal(string.Empty, snapshot.Artist);
        Assert.Equal(0u, snapshot.Year);
        Assert.Null(snapshot.ArtworkPath);
    }

    [Fact]
    public void From_FreezesAgainstLaterSourceMutation()
    {
        var source = new FullCollection
        {
            Genres = ["Rock"],
            OrderedTracks =
            [
                new FakeTrack
                {
                    Name = "One"
                }
            ]
        };
        var snapshot = TrackCollectionSnapshot.From(source);

        // Mutate the source after the snapshot was taken.
        source.Genres = ["Jazz"];
        source.OrderedTracks.Add(new FakeTrack
        {
            Name = "Two"
        });

        Assert.Equal(["Rock"], snapshot.Genres);
        Assert.Single(snapshot.OrderedTracks);
    }

    [Fact]
    public void From_IsIdempotent()
    {
        var snapshot = TrackCollectionSnapshot.From(new FullCollection());

        Assert.Same(snapshot, TrackCollectionSnapshot.From(snapshot));
    }

    // The freeze is element-deep, not just aggregate-deep: each track is copied by value, so mutating a live
    // track in place after the snapshot was taken cannot betray the frozen copy. This is the property that
    // stops a cached-then-trimmed track leaking through every snapshot that shares its reference.
    [Fact]
    public void From_DeepCopiesTrackElements_SoLaterInPlaceMutationDoesNotLeak()
    {
        var mediaPoolId = MediaPoolId.Generate();
        var track = new MutableTrack
        {
            Name = "Original",
            Rating = 3,
            AlbumName = "First Album",
            ArtistName = "First Artist",
            MediaPoolId = mediaPoolId
        };
        var source = new FullCollection
        {
            OrderedTracks = [track]
        };

        var snapshot = TrackCollectionSnapshot.From(source);
        var frozen = snapshot.OrderedTracks[0];

        // Mutate every capability field on the live track after the freeze.
        track.Name = "Trimmed";
        track.Rating = 5;
        track.AlbumName = "Renamed Album";
        track.ArtistName = "Renamed Artist";

        Assert.NotSame(track, frozen);
        Assert.Equal("Original", frozen.Name);
        Assert.Equal(3, ((IRatableTrack)frozen).Rating);
        Assert.Equal("First Album", ((IDescribedTrack)frozen).AlbumName);
        Assert.Equal("First Artist", ((IDescribedTrack)frozen).ArtistName);
        Assert.Equal(mediaPoolId, ((IFileTrack)frozen).MediaPoolId);
    }

    // The frozen element rejects a rating write — the setter exists only so the rating service can write
    // back onto a LIVE track; a snapshot is immutable.
    [Fact]
    public void FrozenTrack_RejectsRatingWrite()
    {
        var snapshot = TrackCollectionSnapshot.From(new FullCollection
        {
            OrderedTracks = [new MutableTrack()]
        });

        var frozen = (IRatableTrack)snapshot.OrderedTracks[0];

        Assert.Throws<NotSupportedException>(() => frozen.Rating = 4);
    }

    private sealed class FakeTrack : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId { get; } = SharedTestData.Source;
        public string Name { get; init; } = "track";
        public int Index { get; init; }
        public int DiscNumber { get; init; }
        public TimeSpan Duration { get; init; }
        public string FilePath { get; } = string.Empty;
        public int SubsongIndex { get; init; }
    }

    // A mutable, capability-rich live track (like AlbumTrack): everything is settable so a test can mutate it
    // in place after a snapshot was taken and prove the frozen copy is independent.
    private sealed class MutableTrack : IFileTrack, IRatableTrack, IDescribedTrack
    {
        public string AlbumName { get; set; } = string.Empty;
        public string ArtistName { get; set; } = string.Empty;
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId { get; } = SharedTestData.Source;
        public string Name { get; set; } = "track";
        public int Index { get; set; }
        public int DiscNumber { get; set; }
        public TimeSpan Duration { get; set; }
        public string FilePath { get; } = string.Empty;
        public int SubsongIndex { get; set; }
        public MediaPoolId MediaPoolId { get; set; }
        public int Rating { get; set; }
    }

    // Album-like: advertises every capability.
    private sealed class FullCollection : TrackCollection, IGenredCollection, IArtworkCollection, IReleasedCollection
    {
        public override string SourcePluginName => "Albums";
        public string? ArtworkPath { get; set; }
        public IReadOnlyList<string> Genres { get; set; } = [];
        public string Artist { get; set; } = string.Empty;
        public uint Year { get; set; }
    }

    // Base only — no descriptive capabilities (e.g. a tracker module).
    private sealed class PlainCollection : TrackCollection;
}