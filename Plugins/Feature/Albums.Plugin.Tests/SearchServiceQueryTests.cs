// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Search;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Behavioural coverage of SearchService's query side: index real albums/tracks into a Lucene
// FSDirectory (temp folder) and assert what searching returns — prefix, fuzzy (typo-tolerant) and
// multi-field matching, the empty/no-match guards, and that removals drop results.
public sealed class SearchServiceQueryTests : IDisposable
{
    private readonly string _indexRoot =
        Path.Combine(Path.GetTempPath(), $"AurenaSearchQuery_{Guid.NewGuid():N}");

    private readonly SearchService _search;

    public SearchServiceQueryTests()
    {
        _search = new SearchService(_indexRoot);
    }

    public void Dispose()
    {
        _search.Dispose();
        if (Directory.Exists(_indexRoot))
        {
            Directory.Delete(_indexRoot, true);
        }
    }

    private static AlbumSnapshot Album(string name, string artist = "Artist")
        => AlbumSnapshot.From(new AlbumEntity(name, artist, 2020));

    private static TrackEntity Track(string name)
        => new($"{name}.flac")
        {
            Name = name,
            Index = 1
        };

    // ── SearchAlbums ─────────────────────────────────────────────────────────────

    [Fact]
    public void SearchAlbums_FindsByExactName()
    {
        // Arrange
        var album = Album("Rumours");
        _search.AddAlbumsToSearchIndex(album);

        // Act
        var results = _search.SearchAlbums("Rumours");

        // Assert
        Assert.Contains(album.Id, results);
    }

    [Fact]
    public void SearchAlbums_FindsByPrefix()
    {
        // Arrange
        var album = Album("Nevermind");
        _search.AddAlbumsToSearchIndex(album);

        // Act — a leading fragment matches via the prefix query.
        var results = _search.SearchAlbums("Never");

        // Assert
        Assert.Contains(album.Id, results);
    }

    [Fact]
    public void SearchAlbums_ToleratesSingleCharacterTypo()
    {
        // Arrange
        var album = Album("Thriller");
        _search.AddAlbumsToSearchIndex(album);

        // Act — "Thrillar" is edit-distance 1, within the fuzzy query's tolerance.
        var results = _search.SearchAlbums("Thrillar");

        // Assert
        Assert.Contains(album.Id, results);
    }

    [Fact]
    public void SearchAlbums_MatchesOnArtistField()
    {
        // Arrange
        var album = Album("Some Record", "Fleetwood Mac");
        _search.AddAlbumsToSearchIndex(album);

        // Act
        var results = _search.SearchAlbums("Fleetwood");

        // Assert
        Assert.Contains(album.Id, results);
    }

    [Fact]
    public void SearchAlbums_IsCaseInsensitive()
    {
        // Arrange
        var album = Album("Rumours");
        _search.AddAlbumsToSearchIndex(album);

        // Act — an all-caps query must still match a normally-cased album (the index is lowercased,
        // so the query is lowercased to match).
        var results = _search.SearchAlbums("RUMOURS");

        // Assert
        Assert.Contains(album.Id, results);
    }

    [Fact]
    public void SearchAlbums_NoMatch_ReturnsEmpty()
    {
        // Arrange
        _search.AddAlbumsToSearchIndex(Album("Rumours"));

        // Act / Assert
        Assert.Empty(_search.SearchAlbums("Zzzqqq"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SearchAlbums_BlankQuery_ReturnsEmpty(string query)
    {
        // Arrange
        _search.AddAlbumsToSearchIndex(Album("Rumours"));

        // Act / Assert
        Assert.Empty(_search.SearchAlbums(query));
    }

    [Fact]
    public void SearchAlbums_DoesNotReturnRemovedAlbums()
    {
        // Arrange
        var album = Album("Removable");
        _search.AddAlbumsToSearchIndex(album);

        // Act
        _search.RemoveAlbumsFromSearchIndex(album.Id);

        // Assert
        Assert.DoesNotContain(album.Id, _search.SearchAlbums("Removable"));
    }

    // ── SearchTracks ─────────────────────────────────────────────────────────────

    [Fact]
    public void SearchTracks_FindsByTrackName_AndReturnsTrackAndAlbumIds()
    {
        // Arrange
        var album = Album("Album");
        var track = Track("The Chain");
        _search.AddTracksToSearchIndex([(track, album)]);

        // Act
        var results = _search.SearchTracks("Chain");

        // Assert
        Assert.Contains((track.Id, album.Id), results);
    }

    [Fact]
    public void SearchTracks_MatchesOnAlbumAndArtistFields()
    {
        // Arrange
        var album = Album("Greatest Hits", "Queen");
        var track = Track("Bohemian Rhapsody");
        _search.AddTracksToSearchIndex([(track, album)]);

        // Act — a query against the album name and the artist name both find the track.
        var byAlbum = _search.SearchTracks("Greatest");
        var byArtist = _search.SearchTracks("Queen");

        // Assert
        Assert.Contains((track.Id, album.Id), byAlbum);
        Assert.Contains((track.Id, album.Id), byArtist);
    }

    [Fact]
    public void SearchTracks_ToleratesSingleCharacterTypo()
    {
        // Arrange
        var album = Album("Album");
        var track = Track("Yesterday");
        _search.AddTracksToSearchIndex([(track, album)]);

        // Act — "Yesterdat" is edit-distance 1.
        var results = _search.SearchTracks("yesterdat");

        // Assert
        Assert.Contains((track.Id, album.Id), results);
    }

    [Fact]
    public void SearchTracks_SkipsTracksWithBlankName()
    {
        // Arrange — a track with no name is not indexed, so nothing about its album matches it.
        var album = Album("Findable Album");
        var blank = new TrackEntity("blank.flac")
        {
            Name = "",
            Index = 1
        };
        _search.AddTracksToSearchIndex([(blank, album)]);

        // Act / Assert — searching the album name yields no track (the blank track was skipped).
        Assert.Empty(_search.SearchTracks("Findable"));
    }

    [Fact]
    public void SearchTracks_DoesNotReturnRemovedTracks()
    {
        // Arrange
        var album = Album("Album");
        var track = Track("Disposable");
        _search.AddTracksToSearchIndex([(track, album)]);

        // Act
        _search.RemoveTracksFromSearchIndex([track.Id]);

        // Assert
        Assert.DoesNotContain((track.Id, album.Id), _search.SearchTracks("Disposable"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SearchTracks_BlankQuery_ReturnsEmpty(string query)
    {
        // Arrange
        _search.AddTracksToSearchIndex([(Track("Something"), Album("Album"))]);

        // Act / Assert
        Assert.Empty(_search.SearchTracks(query));
    }

    // ── Update semantics ─────────────────────────────────────────────────────────

    [Fact]
    public void AddAlbums_ReindexingSameId_UpdatesInPlace()
    {
        // Arrange — index an album, then re-add the same id with a new name.
        var album = Album("Old Name");
        _search.AddAlbumsToSearchIndex(album);
        album.Name = "Brand New Name";

        // Act
        _search.AddAlbumsToSearchIndex(album);

        // Assert — the new name is found and the old one no longer matches (update, not duplicate).
        Assert.Contains(album.Id, _search.SearchAlbums("Brand"));
        Assert.Empty(_search.SearchAlbums("Old"));
    }
}