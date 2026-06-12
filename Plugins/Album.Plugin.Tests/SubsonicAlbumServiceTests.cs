using Album.Plugin.Integrations.Subsonic;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Album.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Album.Plugin.Data.Repository.IAlbumRepository;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

// SubsonicAlbumService is the protocol-compatibility surface the embedded Subsonic server exposes to
// clients like AudioMuse-AI. It maps the album library into Subsonic DTOs over the real (in-memory)
// AlbumContext/IAlbumRepository, so these tests pin the paging, ordering and field mapping that those
// clients depend on. The file path is supplied by IMediaPoolService.ResolvePath (substituted).
public sealed class SubsonicAlbumServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public SubsonicAlbumServiceTests()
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

    private SubsonicAlbumService CreateService()
    {
        return new SubsonicAlbumService(_provider.GetRequiredService<IServiceScopeFactory>(), _mediaPool);
    }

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
        var albums = await CreateService().GetAlbumListAsync(size: 50, offset: 0);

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
        var page = await CreateService().GetAlbumListAsync(size: 1, offset: 1);

        // Assert
        Assert.Single(page);
        Assert.Equal("A2", page[0].Name);
    }

    // ── GetAlbum ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAlbum_InvalidId_ReturnsNull()
    {
        Assert.Null(await CreateService().GetAlbumAsync("not-an-album-id"));
    }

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
        var results = await CreateService().SearchSongsAsync("YESTER", count: 50, offset: 0);

        // Assert — the artist must be hydrated (it lives on the [NotMapped] ArtistRef FK).
        Assert.Single(results);
        Assert.Equal("Yesterday", results[0].Title);
        Assert.Equal("Artist", results[0].Artist);
    }

    [Fact]
    public async Task SearchSongs_AppliesPaging()
    {
        // Arrange — three songs that all contain "song".
        await SeedAlbumAsync("Album", "Artist", 2000, ("Song A", 100), ("Song B", 100), ("Song C", 100));

        // Act
        var page = await CreateService().SearchSongsAsync("song", count: 1, offset: 1);

        // Assert
        Assert.Single(page);
    }

    // ── GetSong ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetSong_InvalidId_ReturnsNull()
    {
        Assert.Null(await CreateService().GetSongAsync("not-a-track-id"));
    }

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
