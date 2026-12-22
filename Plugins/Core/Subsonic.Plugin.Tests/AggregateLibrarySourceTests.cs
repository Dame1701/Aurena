// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace Subsonic.Plugin.Tests;

// AggregateLibrarySource presents the loaded ILibrarySource plugins to the Subsonic endpoints as one
// library. These tests pin the two behaviours the endpoints rely on: a single source is a pass-through
// (native paging preserved), and several sources are laid end to end as ordered segments, sliced to the
// requested window (stable paging, no dupes/gaps), with single-item lookups resolving to the first source
// that owns the id.
public sealed class AggregateLibrarySourceTests
{
    private static readonly SourceId SourceA = (SourceId)new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly SourceId SourceB = (SourceId)new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    // ── Single source: pass-through ────────────────────────────────────────────────

    [Fact]
    public async Task SingleSource_PagesNatively()
    {
        var only = new FakeLibrarySource(SourceA)
        {
            Albums = Albums("A1", "A2", "A3")
        };
        var aggregate = new AggregateLibrarySource([only]);

        var page = await aggregate.GetAlbumListAsync(AlbumSortMode.Album, false, 1, 1);

        Assert.Equal(["A2"], page.Select(a => a.Name));
        Assert.Equal((1, 1), only.LastAlbumPage); // native size/offset, not over-fetched
    }

    // ── Multiple sources: segment paging ───────────────────────────────────────────

    [Fact]
    public async Task MultipleSources_ConcatenatesAsOrderedSegments()
    {
        var aggregate = TwoSources(Albums("A1", "A2"), Albums("B1", "B2"));

        var page = await aggregate.GetAlbumListAsync(AlbumSortMode.Album, false, 3, 0);

        Assert.Equal(["A1", "A2", "B1"], page.Select(a => a.Name));
    }

    [Fact]
    public async Task MultipleSources_PagesAcrossTheBoundary_NoGapsOrDupes()
    {
        var aggregate = TwoSources(Albums("A1", "A2"), Albums("B1", "B2"));

        var walked = new List<string>();
        for (var offset = 0;; offset += 2)
        {
            var page = await aggregate.GetAlbumListAsync(AlbumSortMode.Album, false, 2, offset);
            if (page.Count == 0)
            {
                break;
            }

            walked.AddRange(page.Select(a => a.Name));
        }

        Assert.Equal(["A1", "A2", "B1", "B2"], walked);
    }

    [Fact]
    public async Task MultipleSources_FirstSourceFillsPage_SecondNotQueried()
    {
        var first = new FakeLibrarySource(SourceA)
        {
            Albums = Albums("A1", "A2", "A3")
        };
        var second = new FakeLibrarySource(SourceB)
        {
            Albums = Albums("B1")
        };
        var aggregate = new AggregateLibrarySource([first, second]);

        var page = await aggregate.GetAlbumListAsync(AlbumSortMode.Album, false, 2, 0);

        Assert.Equal(["A1", "A2"], page.Select(a => a.Name));
        Assert.Null(second.LastAlbumPage); // the page was covered before reaching the second source
    }

    // ── Single-item lookups: first non-null ────────────────────────────────────────

    [Fact]
    public async Task GetSong_ResolvesFromWhicheverSourceOwnsIt()
    {
        var a = new FakeLibrarySource(SourceA)
        {
            Songs =
            {
                ["tr-1"] = Song("tr-1", "InA")
            }
        };
        var b = new FakeLibrarySource(SourceB)
        {
            Songs =
            {
                ["tr-2"] = Song("tr-2", "InB")
            }
        };
        var aggregate = new AggregateLibrarySource([a, b]);

        Assert.Equal("InA", (await aggregate.GetSongAsync("tr-1"))?.Title);
        Assert.Equal("InB", (await aggregate.GetSongAsync("tr-2"))?.Title);
        Assert.Null(await aggregate.GetSongAsync("tr-missing"));
    }

    [Fact]
    public async Task FindOwningSource_ReturnsTheSourceThatOwnsTheTrack()
    {
        var a = new FakeLibrarySource(SourceA)
        {
            Songs =
            {
                ["tr-1"] = Song("tr-1", "InA")
            }
        };
        var b = new FakeLibrarySource(SourceB)
        {
            Songs =
            {
                ["tr-2"] = Song("tr-2", "InB")
            }
        };
        var aggregate = new AggregateLibrarySource([a, b]);

        Assert.Equal(SourceA, await aggregate.FindOwningSourceAsync("tr-1"));
        Assert.Equal(SourceB, await aggregate.FindOwningSourceAsync("tr-2"));
        Assert.Null(await aggregate.FindOwningSourceAsync("tr-missing"));
    }

    // ── Full enumeration: merge ────────────────────────────────────────────────────

    [Fact]
    public async Task GetGenres_MergesSameNameAcrossSources_SummingCounts()
    {
        var a = new FakeLibrarySource(SourceA)
        {
            Genres =
            {
                new LibraryGenre("Pop", 3, 1),
                new LibraryGenre("Rock", 2, 1)
            }
        };
        var b = new FakeLibrarySource(SourceB)
        {
            Genres =
            {
                new LibraryGenre("Pop", 5, 2)
            }
        };
        var aggregate = new AggregateLibrarySource([a, b]);

        var genres = await aggregate.GetGenresAsync();

        var pop = Assert.Single(genres, g => g.Name == "Pop");
        Assert.Equal(8, pop.SongCount);
        Assert.Equal(3, pop.AlbumCount);
        Assert.Equal(["Pop", "Rock"], genres.Select(g => g.Name)); // sorted
    }

    [Fact]
    public void SourceId_ThrowsWhenSpanningMultipleSources()
    {
        var aggregate = TwoSources(Albums("A1"), Albums("B1"));
        Assert.Throws<NotSupportedException>(() => aggregate.SourceId);
    }

    // ── Music folders ───────────────────────────────────────────────────────────────

    [Fact]
    public void Folders_OnePerSource_NamedByDisplayName_WithStableDistinctIds()
    {
        var aggregate = new AggregateLibrarySource([
            new FakeLibrarySource(SourceA, "Albums"),
            new FakeLibrarySource(SourceB, "Retro")
        ]);

        Assert.Equal(["Albums", "Retro"], aggregate.Folders.Select(f => f.Name));
        Assert.Equal(2, aggregate.Folders.Select(f => f.Id).Distinct().Count());
        // Stable: the same source always maps to the same folder id (survives reload / other plugins).
        var again = new AggregateLibrarySource([new FakeLibrarySource(SourceA, "Albums")]);
        Assert.Equal(aggregate.Folders[0].Id, again.Folders[0].Id);
    }

    [Fact]
    public async Task ForFolder_RoutesToTheNamedSource_ElseMergesAll()
    {
        var albums = new FakeLibrarySource(SourceA, "Albums")
        {
            Albums = Albums("A1", "A2")
        };
        var retro = new FakeLibrarySource(SourceB, "Retro")
        {
            Albums = Albums("B1")
        };
        var aggregate = new AggregateLibrarySource([albums, retro]);
        var retroFolderId = aggregate.Folders.Single(f => f.Name == "Retro").Id;

        // Scoped to the retro folder → only that source's albums.
        var scoped = await aggregate.ForFolder(retroFolderId.ToString())
            .GetAlbumListAsync(AlbumSortMode.Album, false, 50, 0);
        Assert.Equal(["B1"], scoped.Select(a => a.Name));

        // No / unknown folder → the merged aggregate (both sources).
        var merged = await aggregate.ForFolder(null)
            .GetAlbumListAsync(AlbumSortMode.Album, false, 50, 0);
        Assert.Equal(["A1", "A2", "B1"], merged.Select(a => a.Name));
        Assert.Same(aggregate, aggregate.ForFolder("999999"));
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────

    private AggregateLibrarySource TwoSources(List<LibraryAlbum> a, List<LibraryAlbum> b)
        => new([
            new FakeLibrarySource(SourceA)
            {
                Albums = a
            },
            new FakeLibrarySource(SourceB)
            {
                Albums = b
            }
        ]);

    private static List<LibraryAlbum> Albums(params string[] names)
        => names.Select(n => new LibraryAlbum(
            $"al-{n}", n, "Artist", "ar-1", 1, 100, 2000, DateTime.UnixEpoch, [], null)).ToList();

    private static LibrarySong Song(string id, string title)
        => new(id, title, "Artist", "ar-1", "Artist", "Album", "al-1", "/f.flac", 2000, 100, 1, 1,
            DateTime.UnixEpoch, [], null, 0);

    // A minimal in-memory ILibrarySource: pages the lists it is handed and records the size/offset it was
    // asked for so a test can assert whether the aggregate over-fetched or skipped it.
    private sealed class FakeLibrarySource(SourceId sourceId, string displayName = "Fake") : ILibrarySource
    {
        public List<LibraryAlbum> Albums { get; set; } = [];
        public Dictionary<string, LibrarySong> Songs { get; } = [];
        public List<LibraryGenre> Genres { get; } = [];
        public (int Size, int Offset)? LastAlbumPage { get; private set; }

        public SourceId SourceId => sourceId;

        public string DisplayName => displayName;

        public Task<IReadOnlyList<LibraryAlbum>> GetAlbumListAsync(
            AlbumSortMode sort, bool descending, int size, int offset, int? fromYear = null,
            int? toYear = null)
        {
            LastAlbumPage = (size, offset);
            return Page(Albums, size, offset);
        }

        public Task<IReadOnlyList<LibraryAlbum>> GetAlbumsByGenreAsync(string genre, int size, int offset)
            => Page(Albums, size, offset);

        public Task<IReadOnlyList<LibraryAlbum>> GetRandomAlbumsAsync(int size)
            => Page(Albums, size, 0);

        public Task<(LibraryAlbum Album, IReadOnlyList<LibrarySong> Songs)?> GetAlbumAsync(string albumId)
            => Task.FromResult<(LibraryAlbum, IReadOnlyList<LibrarySong>)?>(null);

        public Task<IReadOnlyList<LibrarySong>> SearchSongsAsync(string query, int count, int offset)
            => Task.FromResult<IReadOnlyList<LibrarySong>>([]);

        public Task<IReadOnlyList<LibraryAlbum>> SearchAlbumsAsync(string query, int count, int offset)
            => Page(Albums, count, offset);

        public Task<IReadOnlyList<LibraryArtist>> SearchArtistsAsync(string query, int count, int offset)
            => Task.FromResult<IReadOnlyList<LibraryArtist>>([]);

        public Task<LibrarySong?> GetSongAsync(string songId)
            => Task.FromResult(Songs.GetValueOrDefault(songId));

        public Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync()
            => Task.FromResult<IReadOnlyList<LibraryArtist>>([]);

        public Task<(LibraryArtist Artist, IReadOnlyList<LibraryAlbum> Albums)?> GetArtistAsync(
            string artistId)
            => Task.FromResult<(LibraryArtist, IReadOnlyList<LibraryAlbum>)?>(null);

        public Task<IReadOnlyList<LibraryGenre>> GetGenresAsync()
            => Task.FromResult<IReadOnlyList<LibraryGenre>>(Genres);

        public Task<IReadOnlyList<LibrarySong>> GetSongsByGenreAsync(string genre, int count, int offset)
            => Task.FromResult<IReadOnlyList<LibrarySong>>([]);

        public Task<string?> GetCoverArtPathAsync(string id) => Task.FromResult<string?>(null);

        private static Task<IReadOnlyList<T>> Page<T>(List<T> items, int size, int offset)
            => Task.FromResult<IReadOnlyList<T>>(items.Skip(offset).Take(size).ToList());
    }
}