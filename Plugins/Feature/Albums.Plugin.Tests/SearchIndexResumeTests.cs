// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Search;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;

namespace Albums.Plugin.Tests;

// GetIndexedAlbumIds(candidates) is the primitive the resumable index build relies on: given a chunk
// of album ids it must accurately report which are already (live) in the persisted index, so the
// build can skip them and index only what's missing. These run against a real Lucene FSDirectory in
// a temp folder.
public sealed class SearchIndexResumeTests : IDisposable
{
    private readonly string _indexRoot =
        Path.Combine(Path.GetTempPath(), "AurenaSearchTest_" + Guid.NewGuid().ToString("N"));

    private readonly SearchService _searchService;

    public SearchIndexResumeTests()
    {
        _searchService = new SearchService(_indexRoot);
    }

    public void Dispose()
    {
        _searchService.Dispose();
        if (Directory.Exists(_indexRoot))
        {
            Directory.Delete(_indexRoot, true);
        }
    }

    [Fact]
    public void GetIndexedAlbumIds_EmptyIndex_ReturnsNonePresent()
    {
        // Arrange / Act
        var candidates = new[]
        {
            MakeAlbum("A").Id,
            MakeAlbum("B").Id
        };

        Assert.Empty(_searchService.GetIndexedAlbumIds(candidates));
    }

    [Fact]
    public void GetIndexedAlbumIds_ReturnsOnlyTheIndexedCandidates()
    {
        // Arrange: index two albums; query for them plus an unindexed one.
        var indexed = new List<AlbumSnapshot>
        {
            MakeAlbum("A"),
            MakeAlbum("B")
        };
        var notIndexed = MakeAlbum("C");
        _searchService.AddAlbumsToSearchIndex([.. indexed]);

        // Act
        var present = _searchService.GetIndexedAlbumIds(
            [indexed[0].Id, indexed[1].Id, notIndexed.Id]);

        // Assert: the unindexed candidate is the one the build would index.
        Assert.Equal(indexed.Select(a => a.Id).ToHashSet(), present);
    }

    [Fact]
    public void GetIndexedAlbumIds_ReflectsIncrementalAdds_AsAResumeWould()
    {
        // Arrange: simulate a build that got partway, then a resume that indexes the rest.
        var first = new List<AlbumSnapshot>
        {
            MakeAlbum("A"),
            MakeAlbum("B")
        };
        var second = new List<AlbumSnapshot>
        {
            MakeAlbum("C"),
            MakeAlbum("D")
        };
        var all = first.Concat(second).Select(a => a.Id).ToList();

        // Act + Assert: after the first batch, only those two are seen as present...
        _searchService.AddAlbumsToSearchIndex([.. first]);
        Assert.Equal(first.Select(a => a.Id).ToHashSet(), _searchService.GetIndexedAlbumIds(all));

        // ...and after the resume indexes the rest, all four are present.
        _searchService.AddAlbumsToSearchIndex([.. second]);
        Assert.Equal(all.ToHashSet(), _searchService.GetIndexedAlbumIds(all));
    }

    [Fact]
    public void GetIndexedAlbumIds_ExcludesRemovedAlbums()
    {
        // Arrange
        var albums = new List<AlbumSnapshot>
        {
            MakeAlbum("A"),
            MakeAlbum("B"),
            MakeAlbum("C")
        };
        _searchService.AddAlbumsToSearchIndex([.. albums]);

        // Act
        _searchService.RemoveAlbumsFromSearchIndex(albums[1].Id);

        // Assert: the removed album is no longer reported, so the build would re-index it.
        Assert.Equal(
            new[]
            {
                albums[0].Id,
                albums[2].Id
            }.ToHashSet(),
            _searchService.GetIndexedAlbumIds(albums.Select(a => a.Id).ToList()));
    }

    [Fact]
    public void GetIndexedAlbumIds_IsReReadableFromDiskAfterReopen()
    {
        // Arrange: index, then dispose so everything is flushed/committed to disk.
        var albums = new List<AlbumSnapshot>
        {
            MakeAlbum("A"),
            MakeAlbum("B")
        };
        _searchService.AddAlbumsToSearchIndex([.. albums]);
        _searchService.Dispose();

        // Act: a fresh service over the same folder is what the next launch sees.
        using var reopened = new SearchService(_indexRoot);

        // Assert: the persisted ids survive the restart (the basis for skip/resume on relaunch).
        Assert.Equal(
            albums.Select(a => a.Id).ToHashSet(),
            reopened.GetIndexedAlbumIds(albums.Select(a => a.Id).ToList()));
    }

    private static AlbumSnapshot MakeAlbum(string name)
        => AlbumSnapshot.From(new AlbumEntity(name, "Artist", 2020));
}