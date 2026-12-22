// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;
using ArtistEntity = Albums.Plugin.Data.Models.Artist;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Characterization of the freeze seam AlbumSnapshot.From: the snapshot must carry every album fact the
// bus consumers read off the live Album today (grid item + sorts, facet mapper, hydration), so that
// converting the album domain events onto the snapshot cannot silently drop a field. If a consumer
// starts reading a new Album member, the corresponding assertion here is what should force it onto the
// snapshot. Capability completeness is structural, not a per-call-site checklist.
public sealed class AlbumSnapshotTests
{
    private static readonly ArtistId SabbathId = ArtistId.Generate();

    private static AlbumEntity SampleAlbum(out TrackEntity track)
    {
        var album = new AlbumEntity("Paranoid", "Black Sabbath", 1970)
        {
            SortName = "Paranoid",
            ArtistId = SabbathId,
            ArtistRef = new ArtistEntity("Black Sabbath")
            {
                SortName = "Black Sabbath"
            },
            DateAdded = new DateTime(1970, 9, 18, 0, 0, 0, DateTimeKind.Utc),
            Version = Guid.NewGuid(),
            MediaPoolId = MediaPoolId.Generate(),
            DirectoryPath = "Black Sabbath/Paranoid"
        };
        album.Genres.Add("Metal");
        track = new TrackEntity("war-pigs.flac")
        {
            AlbumId = album.Id,
            Name = "War Pigs",
            Index = 1,
            DiscNumber = 1,
            Duration = TimeSpan.FromMinutes(7)
        };
        album.Tracks.Add(track);
        return album;
    }

    [Fact]
    public void From_CopiesAlbumSpecificFacts()
    {
        var album = SampleAlbum(out _);

        var snapshot = AlbumSnapshot.From(album);

        Assert.Equal(album.Id, snapshot.Id);
        Assert.Equal(SabbathId, snapshot.ArtistId);
        Assert.Equal(album.DateAdded, snapshot.DateAdded);
        Assert.Equal("Paranoid", snapshot.SortName);
        Assert.Equal("Black Sabbath", snapshot.ArtistSortName);
        Assert.Equal(album.Version, snapshot.Version);
        Assert.Equal(album.MediaPoolId, snapshot.MediaPoolId);
        Assert.Equal("Black Sabbath/Paranoid", snapshot.DirectoryPath);
    }

    [Fact]
    public void From_CopiesBaseCollectionFacts()
    {
        var album = SampleAlbum(out _);

        var snapshot = AlbumSnapshot.From(album);

        Assert.Equal(album.CollectionId, snapshot.CollectionId);
        Assert.Equal("Paranoid", snapshot.Name);
        Assert.Equal("Black Sabbath", snapshot.Artist);
        Assert.Equal(1970u, snapshot.Year);
        Assert.Equal(["Metal"], snapshot.Genres);
        Assert.Equal("Albums", snapshot.SourcePluginName);
    }

    [Fact]
    public void From_CopiesOrderedTracks_AsReadOnlyItems()
    {
        var album = SampleAlbum(out var track);

        var snapshot = AlbumSnapshot.From(album);

        var snapTrack = Assert.Single(snapshot.OrderedTracks);
        Assert.Equal(track.Id, snapTrack.Id);
        Assert.Equal("War Pigs", snapTrack.Name);
        Assert.Equal(TimeSpan.FromMinutes(7), snapTrack.Duration);
    }

    [Fact]
    public void ArtistSortName_FallsBackToEmpty_WhenNoArtistRef()
    {
        // The grid's artist sort reads ArtistRef?.SortName ?? string.Empty; a summary cached before its
        // artist navigation is loaded has no ArtistRef, and the snapshot must mirror that fallback.
        var album = new AlbumEntity("Untitled", "Unknown", 0);

        var snapshot = AlbumSnapshot.From(album);

        Assert.Equal(string.Empty, snapshot.ArtistSortName);
    }

    [Fact]
    public void Snapshot_IsA_TrackCollection_ForConsumersThatKeepTheBaseType()
    {
        // AlbumSnapshot travels as its TrackCollectionSnapshot base on the events; consumers that only need
        // the collection surface (the store's GetItem, the open-collection seam) keep working via the base.
        var album = SampleAlbum(out _);

        TrackCollection asCollection = AlbumSnapshot.From(album);

        Assert.Equal(album.CollectionId, asCollection.CollectionId);
    }
}