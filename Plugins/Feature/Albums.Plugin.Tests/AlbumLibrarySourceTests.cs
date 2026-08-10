// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Integrations.Library;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.MediaLibrary;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Albums.Plugin.Data.Repository.IAlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// AlbumLibrarySource is the album plugin's ILibrarySource — the read seam over the album library
// (consumed today by the embedded Subsonic server for clients like AudioMuse-AI). It maps the library
// into the neutral Library* DTOs over the real (in-memory) AlbumContext/IAlbumRepository, so these tests
// pin the paging, ordering and field mapping consumers depend on. The file path is supplied by
// IMediaPoolService.ResolvePath (substituted).
public sealed class AlbumLibrarySourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public AlbumLibrarySourceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAlbumRepository, AlbumRepository>();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();

        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns("/resolved/path.flac");
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private AlbumLibrarySource CreateService()
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), _mediaPool);

    private async Task<AlbumEntity> SeedAlbumAsync(string name, string artist, uint year = 2000,
        params (string Name, int Seconds)[] tracks)
    {
        var album = new AlbumEntity(name, artist, year);
        var index = 1;
        foreach (var (trackName, seconds) in tracks)
        {
            album.Tracks.Add(new TrackEntity($"{artist}/{name}/{index:D2}.flac")
            {
                Name = trackName,
                Index = index++,
                DiscNumber = 1,
                Duration = TimeSpan.FromSeconds(seconds)
            });
        }

        return await PersistAsync(album);
    }

    private async Task<AlbumEntity> SeedAlbumWithGenresAsync(string name, string artist, string[] genres,
        params (string Name, int Seconds)[] tracks)
    {
        var album = new AlbumEntity(name, artist, 2000)
        {
            Genres = [.. genres]
        };
        var index = 1;
        foreach (var (trackName, seconds) in tracks)
        {
            album.Tracks.Add(new TrackEntity($"{artist}/{name}/{index:D2}.flac")
            {
                Name = trackName,
                Index = index++,
                DiscNumber = 1,
                Duration = TimeSpan.FromSeconds(seconds)
            });
        }

        return await PersistAsync(album);
    }

    private async Task<AlbumEntity> SeedAlbumWithDateAsync(string name, string artist, DateTime dateAdded)
    {
        var album = new AlbumEntity(name, artist, 2000)
        {
            DateAdded = dateAdded
        };
        album.Tracks.Add(new TrackEntity($"{artist}/{name}/01.flac")
        {
            Name = "t",
            Index = 1,
            DiscNumber = 1,
            Duration = TimeSpan.FromSeconds(60)
        });
        return await PersistAsync(album);
    }

    private async Task<AlbumEntity> PersistAsync(AlbumEntity album)
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return album;
    }

    // ── GetAlbumList ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAlbumList_OrdersByArtistThenName_AndMapsSummaryFields()
    {
        // Arrange
        await SeedAlbumAsync("Bravo", "Zed Artist", 2010, ("t1", 100));
        await SeedAlbumAsync("Alpha", "Anna Artist", 1999, ("t1", 60), ("t2", 90));

        // Act
        var albums = await CreateService().GetAlbumListAsync(AlbumSortMode.Artist, false, 50, 0);

        // Assert — ordered by artist (Anna before Zed); fields mapped from the album + its tracks.
        Assert.Equal(["Alpha", "Bravo"], albums.Select(a => a.Name).ToList());
        var alpha = albums[0];
        Assert.Equal("Anna Artist", alpha.Artist);
        Assert.Equal(2, alpha.SongCount);
        Assert.Equal(150, alpha.DurationSeconds); // 60 + 90
        Assert.Equal(1999u, alpha.Year);
    }

    [Fact]
    public async Task GetAlbumList_AppliesOffsetAndSize()
    {
        // Arrange — three albums by one artist, ordered by name: A1, A2, A3.
        await SeedAlbumAsync("A1", "Artist");
        await SeedAlbumAsync("A2", "Artist");
        await SeedAlbumAsync("A3", "Artist");

        // Act — skip the first, take one.
        var page = await CreateService().GetAlbumListAsync(AlbumSortMode.Album, false, 1, 1);

        // Assert
        Assert.Single(page);
        Assert.Equal("A2", page[0].Name);
    }

    // ── GetAlbum ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAlbum_InvalidId_ReturnsNull()
        => Assert.Null(await CreateService().GetAlbumAsync("not-an-album-id"));

    [Fact]
    public async Task GetAlbum_UnknownId_ReturnsNull()
    {
        // Arrange — a valid-format id that no album uses.
        var orphan = new AlbumEntity("Ghost", "Nobody", 2000);

        // Act / Assert
        Assert.Null(await CreateService().GetAlbumAsync(orphan.Id.ToString()));
    }

    [Fact]
    public async Task GetAlbum_ReturnsSummaryAndOrderedSongs()
    {
        // Arrange
        var album = await SeedAlbumAsync("Rumours", "Fleetwood Mac", 1977, ("The Chain", 270), ("Dreams", 257));

        // Act
        var result = await CreateService().GetAlbumAsync(album.Id.ToString());

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Rumours", result!.Value.Album.Name);
        Assert.Equal(2, result.Value.Songs.Count);
        var first = result.Value.Songs[0];
        Assert.Equal("The Chain", first.Title);
        Assert.Equal("Fleetwood Mac", first.AlbumArtist);
        Assert.Equal("Rumours", first.Album);
        Assert.Equal(270, first.DurationSeconds);
        Assert.Equal("/resolved/path.flac", first.FilePath); // supplied by IMediaPoolService
    }

    // ── SearchSongs ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task SearchSongs_MatchesByNameCaseInsensitive()
    {
        // Arrange
        await SeedAlbumAsync("Album", "Artist", 2000, ("Yesterday", 120), ("Tomorrow", 130));

        // Act
        var results = await CreateService().SearchSongsAsync("YESTER", 50, 0);

        // Assert — the artist must be hydrated (it lives on the [NotMapped] ArtistRef FK).
        Assert.Single(results);
        Assert.Equal("Yesterday", results[0].Title);
        Assert.Equal("Artist", results[0].Artist);
    }

    [Theory]
    [InlineData("\"\"")] // Symfonium sends query="" (two literal quote chars) to mean "everything"
    [InlineData("")]
    [InlineData("*")]
    [InlineData("   ")]
    public async Task SearchSongs_MatchAllQuery_ReturnsEveryTrack(string query)
    {
        // Arrange
        await SeedAlbumAsync("Album", "Artist", 2000, ("One", 100), ("Two", 110), ("Three", 120));

        // Act — the library-enumeration idiom must return all tracks, not filter on the literal text.
        var results = await CreateService().SearchSongsAsync(query, 500, 0);

        // Assert
        Assert.Equal(3, results.Count);
    }

    [Fact]
    public async Task SearchSongs_ZeroCount_ReturnsEmptyWithoutQuerying()
    {
        // Arrange — Symfonium pages each result type separately, sending count=0 for the others.
        await SeedAlbumAsync("Album", "Artist", 2000, ("One", 100));

        // Act / Assert
        Assert.Empty(await CreateService().SearchSongsAsync("\"\"", 0, 0));
    }

    [Fact]
    public async Task SearchAlbums_MatchAllQuery_ReturnsEveryAlbum()
    {
        // Arrange
        await SeedAlbumAsync("A", "Artist", 2000, ("t", 60));
        await SeedAlbumAsync("B", "Artist", 2000, ("t", 60));

        // Act
        var results = await CreateService().SearchAlbumsAsync("\"\"", 500, 0);

        // Assert
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task SearchArtists_MatchAllQuery_ReturnsEveryArtist()
    {
        // Arrange
        await SeedAlbumAsync("A", "First", 2000, ("t", 60));
        await SeedAlbumAsync("B", "Second", 2000, ("t", 60));

        // Act
        var results = await CreateService().SearchArtistsAsync("\"\"", 500, 0);

        // Assert
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task SearchSongs_AppliesPaging()
    {
        // Arrange — three songs that all contain "song".
        await SeedAlbumAsync("Album", "Artist", 2000, ("Song A", 100), ("Song B", 100), ("Song C", 100));

        // Act
        var page = await CreateService().SearchSongsAsync("song", 1, 1);

        // Assert
        Assert.Single(page);
    }

    // ── Artists (ID3 browsing) ────────────────────────────────────────────────────

    [Fact]
    public async Task GetArtists_GroupsAlbumsByArtistWithCounts()
    {
        // Arrange — two albums by one artist, one by another.
        await SeedAlbumAsync("A", "Pink Floyd", 1973, ("t", 60));
        await SeedAlbumAsync("B", "Pink Floyd", 1979, ("t", 60));
        await SeedAlbumAsync("C", "Queen", 1975, ("t", 60));

        // Act
        var artists = await CreateService().GetArtistsAsync();

        // Assert — one entry per artist, album counts aggregated, alphabetical.
        Assert.Equal(["Pink Floyd", "Queen"], artists.Select(a => a.Name).ToList());
        Assert.Equal(2, artists[0].AlbumCount);
        Assert.Equal(1, artists[1].AlbumCount);
        Assert.StartsWith("ar-", artists[0].Id); // real artist id, not the album id
    }

    [Fact]
    public async Task GetArtist_ReturnsArtistWithAlbums()
    {
        // Arrange
        await SeedAlbumAsync("Animals", "Pink Floyd", 1977, ("Pigs", 700));
        var artistId = (await CreateService().GetArtistsAsync()).Single(a => a.Name == "Pink Floyd").Id;

        // Act
        var result = await CreateService().GetArtistAsync(artistId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Pink Floyd", result!.Value.Artist.Name);
        Assert.Single(result.Value.Albums);
        Assert.Equal("Animals", result.Value.Albums[0].Name);
        Assert.Equal(artistId, result.Value.Albums[0].ArtistId);
    }

    [Fact]
    public async Task GetArtist_InvalidId_ReturnsNull()
        => Assert.Null(await CreateService().GetArtistAsync("not-an-artist-id"));

    // ── Genres ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetGenres_AggregatesSongAndAlbumCounts()
    {
        // Arrange — two rock albums (3 songs total), one jazz album (1 song).
        await SeedAlbumWithGenresAsync("R1", "A", ["Rock"], ("t1", 60), ("t2", 60));
        await SeedAlbumWithGenresAsync("R2", "B", ["Rock"], ("t1", 60));
        await SeedAlbumWithGenresAsync("J1", "C", ["Jazz"], ("t1", 60));

        // Act
        var genres = await CreateService().GetGenresAsync();

        // Assert
        var rock = genres.Single(g => g.Name == "Rock");
        Assert.Equal(2, rock.AlbumCount);
        Assert.Equal(3, rock.SongCount);
        Assert.Equal(1, genres.Single(g => g.Name == "Jazz").AlbumCount);
    }

    [Fact]
    public async Task GetAlbumList_ByGenre_ReturnsOnlyMatchingAlbums()
    {
        // Arrange
        await SeedAlbumWithGenresAsync("R1", "A", ["Rock"], ("t", 60));
        await SeedAlbumWithGenresAsync("J1", "B", ["Jazz"], ("t", 60));

        // Act
        var albums = await CreateService().GetAlbumsByGenreAsync("Rock", 50, 0);

        // Assert
        Assert.Single(albums);
        Assert.Equal("R1", albums[0].Name);
    }

    [Fact]
    public async Task GetGenres_CollapsesCaseVariants()
    {
        // Arrange — same genre, different casing across two albums.
        await SeedAlbumWithGenresAsync("A", "X", ["Rock"], ("t", 60));
        await SeedAlbumWithGenresAsync("B", "Y", ["rock"], ("t", 60));

        // Act
        var genres = await CreateService().GetGenresAsync();

        // Assert — one genre, both albums counted.
        Assert.Single(genres);
        Assert.Equal(2, genres[0].AlbumCount);
    }

    [Fact]
    public async Task GetSongsByGenre_IsCaseInsensitive()
    {
        // Arrange
        await SeedAlbumWithGenresAsync("R1", "A", ["Rock"], ("Rock Song", 60));

        // Act — query with different casing than stored.
        var songs = await CreateService().GetSongsByGenreAsync("ROCK", 50, 0);

        // Assert
        Assert.Single(songs);
        Assert.Equal("Rock Song", songs[0].Title);
    }

    [Fact]
    public async Task GetSongsByGenre_ReturnsTaggedSongs()
    {
        // Arrange
        await SeedAlbumWithGenresAsync("R1", "A", ["Rock"], ("Rock Song", 60));
        await SeedAlbumWithGenresAsync("J1", "B", ["Jazz"], ("Jazz Song", 60));

        // Act
        var songs = await CreateService().GetSongsByGenreAsync("Rock", 50, 0);

        // Assert
        Assert.Single(songs);
        Assert.Equal("Rock Song", songs[0].Title);
    }

    // ── Search (albums / artists) ────────────────────────────────────────────────

    [Fact]
    public async Task SearchAlbums_MatchesNameOrArtist()
    {
        // Arrange
        await SeedAlbumAsync("Thriller", "Michael Jackson", 1982, ("t", 60));
        await SeedAlbumAsync("Bad", "Michael Jackson", 1987, ("t", 60));
        await SeedAlbumAsync("Nevermind", "Nirvana", 1991, ("t", 60));

        // Act — by artist name.
        var byArtist = await CreateService().SearchAlbumsAsync("jackson", 50, 0);

        // Assert
        Assert.Equal(2, byArtist.Count);
        Assert.All(byArtist, a => Assert.Equal("Michael Jackson", a.Artist));
    }

    [Fact]
    public async Task SearchArtists_MatchesByName()
    {
        // Arrange
        await SeedAlbumAsync("A", "Radiohead", 1997, ("t", 60));
        await SeedAlbumAsync("B", "Portishead", 1994, ("t", 60));

        // Act
        var matches = await CreateService().SearchArtistsAsync("portis", 50, 0);

        // Assert
        Assert.Single(matches);
        Assert.Equal("Portishead", matches[0].Name);
    }

    // ── Ordering ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAlbumList_Newest_OrdersByDateAddedDescending()
    {
        // Arrange — seed with explicit DateAdded out of insertion order.
        await SeedAlbumWithDateAsync("Older", "A", new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await SeedAlbumWithDateAsync("Newer", "B", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        // Act
        var albums = await CreateService().GetAlbumListAsync(AlbumSortMode.DateAdded, true, 50, 0);

        // Assert — most recently added first.
        Assert.Equal(["Newer", "Older"], albums.Select(a => a.Name).ToList());
    }

    // ── Stable paging (large-collection sync) ─────────────────────────────────────

    [Fact]
    public async Task GetAlbumList_PagesCoverEveryAlbumOnceAcrossOffsets()
    {
        // Arrange — more albums than one page; a client walks them with offset += size.
        foreach (var name in new[]
                 {
                     "Echo",
                     "Alpha",
                     "Delta",
                     "Bravo",
                     "Foxtrot",
                     "Charlie",
                     "Golf"
                 })
        {
            await SeedAlbumAsync(name, "Artist", 2000, ("t", 60));
        }

        // Act — page in 2s, like a syncing client, until a short/empty page ends it.
        var seen = new List<string>();
        var svc = CreateService();
        for (var offset = 0;; offset += 2)
        {
            var page = await svc.GetAlbumListAsync(AlbumSortMode.Album, false, 2, offset);
            if (page.Count == 0)
            {
                break;
            }

            seen.AddRange(page.Select(a => a.Id));
        }

        // Assert — every album exactly once, no overlap or gaps between pages.
        Assert.Equal(7, seen.Count);
        Assert.Equal(7, seen.Distinct().Count());
    }

    [Fact]
    public async Task SearchSongs_PagesCoverEveryTrackOnceAcrossOffsets()
    {
        // Arrange — 6 tracks across 2 albums.
        await SeedAlbumAsync("A1", "Artist", 2000, ("a", 60), ("b", 60), ("c", 60));
        await SeedAlbumAsync("A2", "Artist", 2000, ("d", 60), ("e", 60), ("f", 60));

        // Act — match-all paged in 2s.
        var seen = new List<string>();
        var svc = CreateService();
        for (var offset = 0;; offset += 2)
        {
            var page = await svc.SearchSongsAsync("\"\"", 2, offset);
            if (page.Count == 0)
            {
                break;
            }

            seen.AddRange(page.Select(s => s.Id));
        }

        // Assert
        Assert.Equal(6, seen.Count);
        Assert.Equal(6, seen.Distinct().Count());
    }

    // ── GetSong ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetSong_InvalidId_ReturnsNull()
        => Assert.Null(await CreateService().GetSongAsync("not-a-track-id"));

    [Fact]
    public async Task GetSong_ReturnsMappedSong()
    {
        // Arrange
        var album = await SeedAlbumAsync("Album", "Artist", 2005, ("Only Track", 200));
        var trackId = album.Tracks.Single().Id;

        // Act
        var song = await CreateService().GetSongAsync(trackId.ToString());

        // Assert
        Assert.NotNull(song);
        Assert.Equal("Only Track", song!.Title);
        Assert.Equal("Album", song.Album);
        Assert.Equal("Artist", song.Artist);
        Assert.Equal(2005u, song.Year);
        Assert.Equal(200, song.DurationSeconds);
        Assert.Equal("/resolved/path.flac", song.FilePath);
    }
}