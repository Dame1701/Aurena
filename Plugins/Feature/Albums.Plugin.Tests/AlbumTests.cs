// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Aurena.Core.TypedIds;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// The behaviour the live album has for taking an edit, or another writer's committed values, in place.
public class AlbumTests
{
    [Fact]
    public void Retitle_SetsNameArtistAndYear()
    {
        // Arrange
        var album = new AlbumEntity("Old", "Old Artist", 1990);

        // Act
        album.Retitle("New Album", "New Artist", 2020);

        // Assert
        Assert.Equal("New Album", album.Name);
        Assert.Equal("New Artist", album.Artist);
        Assert.Equal(2020u, album.Year);
    }

    [Fact]
    public void AdoptFrom_TakesNameArtistYearVersionAndGenres_OnTheSameInstance()
    {
        // Arrange
        var live = new AlbumEntity("Old", "Old Artist", 1990);
        var updated = new AlbumEntity(live.Id, "New")
        {
            Artist = "New Artist",
            Year = 2001,
            Version = Guid.NewGuid(),
            Genres = ["Rock", "Pop"]
        };

        // Act
        live.AdoptFrom(AlbumSnapshot.From(updated));

        // Assert
        Assert.Equal("New", live.Name);
        Assert.Equal("New Artist", live.Artist);
        Assert.Equal(2001u, live.Year);
        Assert.Equal(updated.Version, live.Version);
        Assert.Equal(["Rock", "Pop"], live.Genres);
    }

    [Fact]
    public void GenresDifferFrom_IgnoresCaseAndOnlyReportsARealChange()
    {
        // Arrange
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            Genres = ["Rock"]
        };
        var sameGenres = new AlbumEntity(live.Id, "Album")
        {
            Genres = ["rock"]
        };
        var moreGenres = new AlbumEntity(live.Id, "Album")
        {
            Genres = ["Rock", "Pop"]
        };

        // Act / Assert
        Assert.False(live.GenresDifferFrom(AlbumSnapshot.From(sameGenres)));
        Assert.True(live.GenresDifferFrom(AlbumSnapshot.From(moreGenres)));
    }

    [Fact]
    public void IsRelocatedBy_AFolderAndTrackPathThatMoved_IsTrue()
    {
        // Arrange
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old",
            Tracks =
            {
                new TrackEntity("Old/1.flac")
            }
        };
        var moved = RelocatedSnapshot(live, "New", [(live.Tracks[0].Id, "New/1.flac")]);

        // Act / Assert
        Assert.True(live.IsRelocatedBy(moved));
    }

    [Fact]
    public void IsRelocatedBy_AMetadataOnlyUpdate_IsFalse()
    {
        // Arrange
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album",
            Tracks =
            {
                new TrackEntity("Artist/Album/1.flac")
            }
        };
        var same = RelocatedSnapshot(live, "Artist/Album", [(live.Tracks[0].Id, "Artist/Album/1.flac")]);

        // Act / Assert
        Assert.False(live.IsRelocatedBy(same));
    }

    [Fact]
    public void AdoptLocationsFrom_MovesFolderAndTrackPaths_InPlace()
    {
        // Arrange — a live album at its old folder, and a snapshot of the same album after a relocation
        // moved its folder and every track file to a new folder.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old Artist/Old Album",
            Tracks =
            {
                new TrackEntity("Old Artist/Old Album/1.flac"),
                new TrackEntity("Old Artist/Old Album/2.flac")
            }
        };
        var snapshot = RelocatedSnapshot(
            live, "New Artist/New Album",
            [
                (live.Tracks[0].Id, "New Artist/New Album/1.flac"),
                (live.Tracks[1].Id, "New Artist/New Album/2.flac")
            ]);

        var trackInstances = live.Tracks.ToList();

        // Act
        live.AdoptLocationsFrom(snapshot);

        // Assert — the folder and each track path now point at the new location …
        Assert.Equal("New Artist/New Album", live.DirectoryPath);
        Assert.Equal("New Artist/New Album/1.flac", live.Tracks[0].FilePath);
        Assert.Equal("New Artist/New Album/2.flac", live.Tracks[1].FilePath);

        // … updated on the same instances, so the open view's track view models and playback keep working.
        Assert.Same(trackInstances[0], live.Tracks[0]);
        Assert.Same(trackInstances[1], live.Tracks[1]);
    }

    [Fact]
    public void AdoptLocationsFrom_MetadataOnlyUpdate_LeavesPathsUnchanged()
    {
        // Arrange — a snapshot carrying identical paths (a rename that didn't move the folder, or a
        // genre-only rescan): the mirror must not disturb the live paths.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album",
            Tracks =
            {
                new TrackEntity("Artist/Album/1.flac")
            }
        };
        var snapshot = RelocatedSnapshot(
            live, "Artist/Album", [(live.Tracks[0].Id, "Artist/Album/1.flac")]);

        // Act
        live.AdoptLocationsFrom(snapshot);

        // Assert
        Assert.Equal("Artist/Album", live.DirectoryPath);
        Assert.Equal("Artist/Album/1.flac", live.Tracks[0].FilePath);
    }

    [Fact]
    public void AdoptLocationsFrom_SnapshotTrackNotInLiveAlbum_IsIgnored()
    {
        // Arrange — a snapshot track whose id the live album doesn't carry is skipped rather than added
        // (the live graph owns membership).
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old",
            Tracks =
            {
                new TrackEntity("Old/1.flac")
            }
        };
        var snapshot = RelocatedSnapshot(
            live, "New",
            [(live.Tracks[0].Id, "New/1.flac"), (TrackId.Generate(), "New/ghost.flac")]);

        // Act
        live.AdoptLocationsFrom(snapshot);

        // Assert
        Assert.Single(live.Tracks);
        Assert.Equal("New/1.flac", live.Tracks[0].FilePath);
    }

    // Freezes a snapshot of album as it would look after a relocation: a fresh album carrying the same
    // track ids at their new folder/paths, then AlbumSnapshot.From (the same seam the pointer-flip uses).
    private static AlbumSnapshot RelocatedSnapshot(
        AlbumEntity album, string newDirectory, IReadOnlyList<(TrackId Id, string Path)> newTrackPaths)
    {
        var relocated = new AlbumEntity(album.Id, album.Name)
        {
            DirectoryPath = newDirectory
        };
        foreach (var (id, path) in newTrackPaths)
        {
            relocated.Tracks.Add(new TrackEntity(path)
            {
                Id = id
            });
        }

        return AlbumSnapshot.From(relocated);
    }
}
