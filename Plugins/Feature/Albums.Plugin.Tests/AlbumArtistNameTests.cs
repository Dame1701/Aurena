// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using ArtistEntity = Albums.Plugin.Data.Models.Artist;

namespace Albums.Plugin.Tests;

// Album.Artist is [NotMapped]: the persisted truth is the Alb_Artist row behind ArtistRef, while the
// editor and the scanners assign a name before that row exists. These fix both directions of that seam,
// so no load path has to remember to copy the name across (and a forgotten copy can no longer resolve a
// re-save to the empty artist).
public sealed class AlbumArtistNameTests
{
    [Fact]
    public void Artist_ReadsThroughToTheArtistRow_WhenNoNameAssigned()
    {
        // Arrange
        var album = new AlbumEntity(AlbumId.Generate(), TestData.AlbumName)
        {
            ArtistRef = new ArtistEntity(TestData.ArtistName)
        };

        // Act
        var artist = album.Artist;

        // Assert
        Assert.Equal(TestData.ArtistName, artist);
    }

    [Fact]
    public void Artist_PrefersTheAssignedName_WhenTheArtistRowIsStillTheOldOne()
    {
        // Arrange
        var album = new AlbumEntity(AlbumId.Generate(), TestData.AlbumName)
        {
            ArtistRef = new ArtistEntity(TestData.ArtistName)
        };

        // Act
        album.Artist = TestData.RenamedArtistName;

        // Assert
        Assert.Equal(TestData.RenamedArtistName, album.Artist);
    }

    [Fact]
    public void Artist_IsEmpty_WhenNoNameAssignedAndNoArtistRowLoaded()
    {
        // Arrange
        var album = new AlbumEntity(AlbumId.Generate(), TestData.AlbumName);

        // Act
        var artist = album.Artist;

        // Assert
        Assert.Equal(string.Empty, artist);
    }

    private static class TestData
    {
        public const string AlbumName = "Paranoid";
        public const string ArtistName = "Black Sabbath";
        public const string RenamedArtistName = "Black Sabbath (remastered credit)";
    }
}
