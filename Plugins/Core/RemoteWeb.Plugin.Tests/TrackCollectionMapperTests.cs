// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Testing;
using RemoteWeb.Plugin.Dtos;

namespace RemoteWeb.Plugin.Tests;

// TrackCollectionMapper is the shape contract for the web/remote API. These pin the field mapping and
// the artwork URL convention that the Angular client depends on.
public class TrackCollectionMapperTests
{
    [Fact]
    public void ToDto_MapsHeaderFieldsAndArtworkUrl()
    {
        // Arrange
        var collection = SharedTestData.Album("Rumours", "Fleetwood Mac", 1977);

        // Act
        var dto = TrackCollectionMapper.ToDto(collection);

        // Assert
        Assert.Equal(collection.CollectionId.ToString(), dto.Id);
        Assert.Equal("Rumours", dto.Name);
        Assert.Equal("Fleetwood Mac", dto.Artist);
        Assert.Equal(1977u, dto.Year);
        Assert.Equal($"/api/artwork/{collection.CollectionId}", dto.ArtworkUrl);
    }

    [Fact]
    public void ToDto_MapsTracksInCollectionOrderWithAllFields()
    {
        // Arrange
        var t1 = SharedTestData.Track("The Chain", index: 0, discNumber: 1, duration: TimeSpan.FromSeconds(270));
        var t2 = SharedTestData.Track("Dreams", index: 1, discNumber: 1, duration: TimeSpan.FromSeconds(257));
        var collection = SharedTestData.Album(tracks: [t1, t2]);

        // Act
        var dto = TrackCollectionMapper.ToDto(collection);

        // Assert
        Assert.Equal(2, dto.Tracks.Length);
        Assert.Equal("The Chain", dto.Tracks[0].Name);
        Assert.Equal(t1.Id.ToString(), dto.Tracks[0].Id);
        Assert.Equal(0, dto.Tracks[0].Index);
        Assert.Equal(270, dto.Tracks[0].DurationSeconds);
        Assert.Equal("Dreams", dto.Tracks[1].Name);
    }

    [Fact]
    public void ToTrackChangedDto_WrapsCollectionWithIndex()
    {
        // Arrange
        var collection = SharedTestData.Album(tracks: [SharedTestData.Track(), SharedTestData.Track()]);

        // Act
        var dto = TrackCollectionMapper.ToTrackChangedDto(collection, 1);

        // Assert
        Assert.Equal(1, dto.TrackIndex);
        Assert.Equal(collection.CollectionId.ToString(), dto.Collection.Id);
    }
}