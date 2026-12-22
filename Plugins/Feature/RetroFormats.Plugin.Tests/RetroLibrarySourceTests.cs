// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Integrations.Library;

namespace RetroFormats.Plugin.Tests;

// RetroLibrarySource is the retro plugin's ILibrarySource — the read seam the embedded Subsonic server
// browses. It maps a RetroCollection to the neutral LibraryAlbum, its RetroTracks to LibrarySongs, and the
// per-track Platform to the genre; artists are synthesised from CustomArtist. These tests pin that mapping,
// the DB paging/ordering, the platform<->genre round-trip and the synthesised-artist round-trip, over a real
// (in-memory) RetroContext. FilePath resolution is delegated to IMediaPoolService.ResolvePath (substituted).
public sealed class RetroLibrarySourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public RetroLibrarySourceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<RetroContext>(o => o.UseSqlite(_connection));
        services.AddUnitOfWork<RetroContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<RetroContext>().Database.EnsureCreated();

        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns("/resolved/tune.sid");
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private RetroLibrarySource CreateService()
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), _mediaPool);

    private async Task<RetroCollection> SeedAsync(
        string name, ComputerPlatform platform, string? customArtist, string? customYear,
        params (string Name, int Seconds)[] tracks)
    {
        var collection = new RetroCollection
        {
            Name = name,
            CustomArtist = customArtist,
            CustomYear = customYear,
            DirectoryPath = $"/music/{name}"
        };

        var index = 1;
        foreach (var (trackName, seconds) in tracks)
        {
            collection.Tracks.Add(new RetroTrack($"{name}/{index}.sid")
            {
                Name = trackName,
                Index = index++,
                Platform = platform,
                Duration = TimeSpan.FromSeconds(seconds),
                DateAdded = new DateTime(2020, 1, 1)
            });
        }

        return await PersistAsync(collection);
    }

    private static RetroTrack NewTrack(string fileName, int subsong, string name)
        => new(fileName)
        {
            Name = name,
            Index = 0,
            SubsongIndex = subsong,
            Platform = ComputerPlatform.C64,
            Duration = TimeSpan.FromSeconds(10),
            DateAdded = new DateTime(2020, 1, 1)
        };

    private async Task<RetroCollection> PersistAsync(RetroCollection collection)
    {
        using var scope = _provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
        context.Collections.Add(collection);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<RetroContext>>().SaveChangesAsync();
        return collection;
    }

    // ── Album mapping / paging ─────────────────────────────────────────────────────

    [Fact]
    public async Task GetAlbumList_MapsCollectionToAlbum_WithSummedTracks()
    {
        await SeedAsync("Commando", ComputerPlatform.C64, "Rob Hubbard", "1985",
            ("Loader", 30), ("Main", 90));

        var albums = await CreateService().GetAlbumListAsync(AlbumSortMode.Album, false, 50, 0);

        var album = Assert.Single(albums);
        Assert.Equal("Commando", album.Name);
        Assert.Equal("Rob Hubbard", album.Artist);
        Assert.Equal(2, album.SongCount);
        Assert.Equal(120, album.DurationSeconds);
        Assert.Equal(1985u, album.Year);
        Assert.Contains("Commodore 64", album.Genres);
    }

    [Theory]
    [InlineData(AlbumSortMode.Album, false)]
    [InlineData(AlbumSortMode.Artist, false)]
    [InlineData(AlbumSortMode.Year, true)]
    [InlineData(AlbumSortMode.DateAdded, true)]
    public async Task GetAlbumList_AnySort_ReportsTrackCounts(AlbumSortMode sort, bool descending)
    {
        await SeedAsync("Alpha", ComputerPlatform.C64, "Artist A", "1985", ("a1", 10), ("a2", 10));
        await SeedAsync("Bravo", ComputerPlatform.C64, "Artist B", "1986", ("b1", 10));

        var albums = await CreateService().GetAlbumListAsync(sort, descending, 50, 0);

        Assert.Equal(2, albums.Single(a => a.Name == "Alpha").SongCount);
        Assert.Equal(1, albums.Single(a => a.Name == "Bravo").SongCount);
    }

    [Fact]
    public async Task GetAlbumList_OrdersByNameAndAppliesPaging()
    {
        await SeedAsync("Bravo", ComputerPlatform.C64, null, null, ("t", 10));
        await SeedAsync("Alpha", ComputerPlatform.C64, null, null, ("t", 10));
        await SeedAsync("Charlie", ComputerPlatform.C64, null, null, ("t", 10));

        var page = await CreateService().GetAlbumListAsync(AlbumSortMode.Album, false, 1, 1);

        Assert.Single(page);
        Assert.Equal("Bravo", page[0].Name); // Alpha, [Bravo], Charlie
    }

    [Fact]
    public async Task GetAlbum_ReturnsCollectionWithOrderedSongs()
    {
        var collection = await SeedAsync("HydroFool", ComputerPlatform.C64, "Sid Fool", "1988",
            ("One", 10), ("Two", 20));

        var result = await CreateService().GetAlbumAsync(collection.Id.ToString());

        Assert.NotNull(result);
        var (album, songs) = result.Value;
        Assert.Equal("HydroFool", album.Name);
        Assert.Equal(["One", "Two"], songs.Select(s => s.Title).ToList());
        Assert.Equal("/resolved/tune.sid", songs[0].FilePath);
        Assert.Equal("Sid Fool", songs[0].Artist);
        Assert.Equal(collection.Id.ToString(), songs[0].AlbumId);
    }

    [Fact]
    public async Task GetAlbum_OrdersSubsongsCanonically_WithoutComparingTrackIds()
    {
        // Real retro shape the earlier test missed: several files in one collection, each starting at
        // subsong 0, so ordering ties on any numeric key and a naive in-memory `ThenBy(t => t.Id)` throws
        // (TrackId isn't IComparable). The canonical order groups by file name (alphabetical), then subsong.
        var collection = new RetroCollection
        {
            Name = "Mixed",
            DirectoryPath = "/music/Mixed"
        };
        collection.Tracks.Add(NewTrack("beta.sid", 0, "Beta 0"));
        collection.Tracks.Add(NewTrack("beta.sid", 1, "Beta 1"));
        collection.Tracks.Add(NewTrack("alpha.sid", 0, "Alpha 0"));
        await PersistAsync(collection);

        var result = await CreateService().GetAlbumAsync(collection.Id.ToString());

        Assert.NotNull(result);
        // alpha before beta (file name), then subsong index within a file.
        Assert.Equal(["Alpha 0", "Beta 0", "Beta 1"], result.Value.Songs.Select(s => s.Title).ToList());
    }

    [Fact]
    public async Task GetAlbum_InvalidId_ReturnsNull()
        => Assert.Null(await CreateService().GetAlbumAsync("not-a-collection-id"));

    // ── Song lookup ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetSong_ResolvesTrackWithinCollection()
    {
        var collection = await SeedAsync("Zoids", ComputerPlatform.ZxSpectrum, "Tune Smith", null,
            ("Theme", 42));
        var trackId = collection.Tracks[0].Id.ToString();

        var song = await CreateService().GetSongAsync(trackId);

        Assert.NotNull(song);
        Assert.Equal("Theme", song.Title);
        Assert.Equal("Zoids", song.Album);
        Assert.Equal("Tune Smith", song.Artist);
        Assert.Equal(42, song.DurationSeconds);
        Assert.Contains("ZX Spectrum", song.Genres);
    }

    [Fact]
    public async Task GetSong_NoCustomArtist_UsesCollectionNameAsArtist()
    {
        // The desktop labels a retro collection by its (underscore-cleaned) name, not "Unknown Artist";
        // the Subsonic mapping mirrors that so clients group the tune under its collection.
        var collection = await SeedAsync("Turrican_2", ComputerPlatform.Amiga, null, null, ("Theme", 60));

        var song = await CreateService().GetSongAsync(collection.Tracks[0].Id.ToString());

        Assert.NotNull(song);
        Assert.Equal("Turrican 2", song.Artist);
        Assert.Equal("Turrican 2", song.Album);
        Assert.NotEqual("Unknown Artist", song.Artist);
    }

    [Fact]
    public async Task GetSong_UnknownId_ReturnsNull()
        => Assert.Null(await CreateService().GetSongAsync(TrackId.Generate().ToString()));

    // ── Genres (platform) ────────────────────────────────────────────────────────

    [Fact]
    public async Task GetGenres_CountsSongsAndAlbumsPerPlatform()
    {
        await SeedAsync("A", ComputerPlatform.C64, null, null, ("t1", 10), ("t2", 10));
        await SeedAsync("B", ComputerPlatform.C64, null, null, ("t", 10));
        await SeedAsync("C", ComputerPlatform.AmstradCpc, null, null, ("t", 10));

        var genres = await CreateService().GetGenresAsync();

        var c64 = Assert.Single(genres, g => g.Name == "Commodore 64");
        Assert.Equal(3, c64.SongCount);
        Assert.Equal(2, c64.AlbumCount);
        Assert.Single(genres, g => g.Name == "Amstrad CPC");
    }

    [Fact]
    public async Task GetSongsByGenre_FiltersByPlatformDisplayName()
    {
        await SeedAsync("C64 tune", ComputerPlatform.C64, null, null, ("keeper", 10));
        await SeedAsync("CPC tune", ComputerPlatform.AmstradCpc, null, null, ("skip", 10));

        var songs = await CreateService().GetSongsByGenreAsync("Commodore 64", 10, 0);

        var song = Assert.Single(songs);
        Assert.Equal("keeper", song.Title);
    }

    [Fact]
    public async Task GetAlbumsByGenre_FiltersByPlatform()
    {
        await SeedAsync("C64 album", ComputerPlatform.C64, null, null, ("t", 10));
        await SeedAsync("Spectrum album", ComputerPlatform.ZxSpectrum, null, null, ("t", 10));

        var albums = await CreateService().GetAlbumsByGenreAsync("ZX Spectrum", 10, 0);

        Assert.Equal("Spectrum album", Assert.Single(albums).Name);
    }

    // ── Artists (synthesised) ─────────────────────────────────────────────────────

    [Fact]
    public async Task GetArtists_GroupsByCustomArtist_FallsBackToCollectionName()
    {
        await SeedAsync("A", ComputerPlatform.C64, "Rob Hubbard", null, ("t", 10));
        await SeedAsync("B", ComputerPlatform.C64, "Rob Hubbard", null, ("t", 10));
        // No CustomArtist → the collection is its own artist, named after itself (underscores cleaned),
        // rather than collapsing into an "Unknown Artist" bucket.
        await SeedAsync("Maniac_Mansion", ComputerPlatform.C64, null, null, ("t", 10));

        var artists = await CreateService().GetArtistsAsync();

        var hubbard = Assert.Single(artists, a => a.Name == "Rob Hubbard");
        Assert.Equal(2, hubbard.AlbumCount);
        Assert.Single(artists, a => a.Name == "Maniac Mansion");
        Assert.DoesNotContain(artists, a => a.Name == "Unknown Artist");
    }

    [Fact]
    public async Task GetArtist_RoundTripsSynthesisedId_ToItsAlbums()
    {
        await SeedAsync("Warhawk", ComputerPlatform.C64, "Rob Hubbard", null, ("t", 10));
        await SeedAsync("Delta", ComputerPlatform.C64, "Rob Hubbard", null, ("t", 10));
        var service = CreateService();

        // Take the id the artist index produced, then resolve it back to the artist's albums.
        var artists = await service.GetArtistsAsync();
        var hubbardId = artists.Single(a => a.Name == "Rob Hubbard").Id;

        var result = await service.GetArtistAsync(hubbardId);

        Assert.NotNull(result);
        Assert.Equal("Rob Hubbard", result.Value.Artist.Name);
        Assert.Equal(["Delta", "Warhawk"], result.Value.Albums.Select(a => a.Name).OrderBy(n => n).ToList());
    }

    // ── Search ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SearchSongs_MatchesTrackName()
    {
        await SeedAsync("Album", ComputerPlatform.C64, null, null,
            ("Monty on the Run", 10), ("Something Else", 10));

        var songs = await CreateService().SearchSongsAsync("monty", 10, 0);

        Assert.Equal("Monty on the Run", Assert.Single(songs).Title);
    }

    [Fact]
    public async Task SearchSongs_EmptyQuery_MatchesAll()
    {
        await SeedAsync("Album", ComputerPlatform.C64, null, null, ("One", 10), ("Two", 10));

        var songs = await CreateService().SearchSongsAsync("", 10, 0);

        Assert.Equal(2, songs.Count);
    }

    // ── Cover art ────────────────────────────────────────────────────────────────

    // Retro serves a generic placeholder icon (rendered UI-side, so exercised in the live app) only for its
    // own rc- collection ids. Anything else isn't retro's to claim, so the aggregate can fall through to
    // another source — that routing is the deterministic part pinned here.
    [Fact]
    public async Task GetCoverArtPath_NonCollectionId_ReturnsNull()
    {
        Assert.Null(await CreateService().GetCoverArtPathAsync(TrackId.Generate().ToString()));
        Assert.Null(await CreateService().GetCoverArtPathAsync("not-an-id"));
    }
}