using Album.Plugin.Events;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Album.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using AlbumSidecar = Album.Plugin.Data.Models.AlbumSidecar;
using ISidecarService = Album.Plugin.Metadata.ISidecarService;
using TrackScanService = Album.Plugin.MediaScan.TrackScanService;

namespace Audora.Tests.MediaScan;

// Integration harness for the directory-walking scan pipeline (TrackScanService): real WAV files
// on disk + a real TagLib reader + a real SQLite AlbumRepository. ISidecarService is substituted so
// each test controls whether a sidecar exists (sidecar is authoritative; tags are the fallback).
public sealed class TrackScanServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AlbumContext> _options;
    private readonly string _root;
    private readonly ISidecarService _sidecars = Substitute.For<ISidecarService>();
    private readonly SyncBus _bus = new();
    private readonly MediaPool _pool;
    private readonly List<AlbumEntity> _newAlbums = [];
    private readonly List<AlbumEntity> _cached = [];
    private readonly List<string> _errors = [];

    public TrackScanServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AlbumContext>().UseSqlite(_connection).Options;
        using var ctx = new AlbumContext(_options);
        ctx.Database.EnsureCreated();

        _root = Path.Combine(Path.GetTempPath(), $"audora_scan_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool { Id = MediaPoolId.Generate(), Name = "Test", RootPath = _root };
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private TrackScanService NewService() =>
        new(_sidecars, _bus, NullLogger<TrackScanService>.Instance);

    private string TrackPath(string relativeDir, string fileName)
    {
        var dir = Path.Combine(_root, relativeDir);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }

    private async Task ScanAsync()
    {
        var repo = new AlbumRepository(new AlbumContext(_options));
        await NewService().ScanDirectoryAsync(repo, _pool, _root, _newAlbums, _errors, _cached.Add);
    }

    private async Task<List<AlbumEntity>> AlbumsInDbAsync()
    {
        await using var ctx = new AlbumContext(_options);
        return await new AlbumRepository(ctx).GetAllAlbumsAsync();
    }

    [Fact]
    public async Task Scan_TagDrivenAlbum_CreatesOneAlbumWithAllTracks()
    {
        // Arrange
        WavFixture.Write(TrackPath("Floyd/DSOTM", "01.wav"),
            title: "Speak to Me", album: "The Dark Side of the Moon", artist: "Pink Floyd", track: 1, year: 1973);
        WavFixture.Write(TrackPath("Floyd/DSOTM", "02.wav"),
            title: "Breathe", album: "The Dark Side of the Moon", artist: "Pink Floyd", track: 2, year: 1973);

        // Act
        await ScanAsync();

        // Assert
        var albums = await AlbumsInDbAsync();
        var album = Assert.Single(albums);
        Assert.Equal("The Dark Side of the Moon", album.Name);
        Assert.Equal("Pink Floyd", album.Artist);
        Assert.Equal(1973u, album.Year);
        Assert.Equal(2, album.Tracks.Count);
        Assert.Equal(["Speak to Me", "Breathe"],
            album.Tracks.OrderBy(t => t.Index).Select(t => t.Name).ToList());
        Assert.Empty(_errors);
        // The scan publishes per file: track 1 creates the album (Added), track 2 updates it.
        Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
        Assert.Single(_bus.Published.OfType<AlbumUpdatedEvent>());
        Assert.Equal(2, _bus.Published.OfType<MediaEngineFileScannedEvent>().Count());
    }

    [Fact]
    public async Task Scan_AlbumSidecarPresent_TakesPrecedenceOverTags()
    {
        // Arrange — tags say one thing; the album sidecar (authoritative) says another.
        _sidecars.ReadAlbumAsync(Arg.Any<string>()).Returns(new AlbumSidecar
        {
            ReleaseName = "Sidecar Name",
            ArtistName = "Sidecar Artist",
            ReleaseDate = "1990",
            MbReleaseGroupId = "rg-123",
            Genres = ["Jazz"]
        });
        WavFixture.Write(TrackPath("Tagged/Folder", "01.wav"),
            title: "Track One", album: "Tag Album", artist: "Tag Artist", track: 1, year: 2001);

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("Sidecar Name", album.Name);
        Assert.Equal("Sidecar Artist", album.Artist);
        Assert.Equal(1990u, album.Year);
        Assert.Equal("rg-123", album.MbReleaseGroupId);
        Assert.Contains("Jazz", album.Genres);
    }

    [Fact]
    public async Task Scan_NoTagsNoSidecar_FallsBackToFolderAndFileNames()
    {
        // Arrange — a valid but untagged file; only the folder layout carries identity.
        WavFixture.Write(TrackPath("The Beatles/Abbey Road", "untitled.wav"));

        // Act
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal("Abbey Road", album.Name);
        Assert.Equal("The Beatles", album.Artist);
        var track = Assert.Single(album.Tracks);
        Assert.Equal("untitled", track.Name);
        Assert.True(track.Duration > TimeSpan.Zero);
    }

    [Fact]
    public async Task Scan_NestedArtists_CreatesSeparateAlbums()
    {
        // Arrange
        WavFixture.Write(TrackPath("ArtistA/Album1", "01.wav"),
            title: "A1", album: "Album One", artist: "Artist A", track: 1);
        WavFixture.Write(TrackPath("ArtistA/Album1", "02.wav"),
            title: "A2", album: "Album One", artist: "Artist A", track: 2);
        WavFixture.Write(TrackPath("ArtistB/Album2", "01.wav"),
            title: "B1", album: "Album Two", artist: "Artist B", track: 1);

        // Act
        await ScanAsync();

        // Assert
        var albums = await AlbumsInDbAsync();
        Assert.Equal(2, albums.Count);
        Assert.Equal(2, albums.Single(a => a.Name == "Album One").Tracks.Count);
        Assert.Single(albums.Single(a => a.Name == "Album Two").Tracks);
        Assert.Equal(2, _bus.Published.OfType<AlbumAddedEvent>().Count());
    }

    [Fact]
    public async Task Rescan_SameFiles_UpdatesInPlaceWithoutDuplicatingTracks()
    {
        // Arrange
        WavFixture.Write(TrackPath("Artist/Album", "01.wav"),
            title: "One", album: "An Album", artist: "An Artist", track: 1);
        WavFixture.Write(TrackPath("Artist/Album", "02.wav"),
            title: "Two", album: "An Album", artist: "An Artist", track: 2);

        // Act — two full scan passes (each a fresh repo/context, as in production).
        await ScanAsync();
        await ScanAsync();

        // Assert
        var album = Assert.Single(await AlbumsInDbAsync());
        Assert.Equal(2, album.Tracks.Count);
        Assert.Single(_bus.Published.OfType<AlbumAddedEvent>());
        Assert.NotEmpty(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task Scan_NoAlbumSidecar_WritesOneWithMajorityVotedMetadata()
    {
        // Arrange — ReadAlbumAsync returns null (NSubstitute default), so EnsureAlbumSidecar writes.
        WavFixture.Write(TrackPath("Band/Record", "01.wav"),
            title: "One", album: "Greatest Hits", artist: "The Band", track: 1, year: 1985, genres: ["Rock"]);
        WavFixture.Write(TrackPath("Band/Record", "02.wav"),
            title: "Two", album: "Greatest Hits", artist: "The Band", track: 2, year: 1985, genres: ["Rock"]);

        // Act
        await ScanAsync();

        // Assert
        await _sidecars.Received().WriteAlbumAsync(
            Arg.Is<string>(p => p.EndsWith(Path.Combine("Band", "Record"))),
            Arg.Is<AlbumSidecar>(s =>
                s.ReleaseName == "Greatest Hits" &&
                s.ArtistName == "The Band" &&
                s.ReleaseDate == "1985"));
    }
}
